using Lertaro.PluginSdk.Helpers;
using Lertaro.Core.Indexer.Usn;

using Lertaro.Core.Services.Network;

using Lertaro.Core.Wire;
using Lertaro.Core.SearchIndex;
using Lertaro.Core.SearchIndex.Query;
namespace Lertaro.Core.Services.Search;

public class SearchService : IDisposable
{
    private readonly LiveScanCache _liveScans = new();
    internal const long LiveDirectoryCacheLifetimeMs = LiveScanCache.LifetimeMs;
    internal void InvalidateLiveDirectory(string? directory) => _liveScans.Invalidate(directory);
    private readonly ScopeLiveSearchCache _scopeLiveSearchCache = new();
    private readonly SearchPipeClient _pipeClient = new();
    private int _disposed;

    public Task<UsnIndexer.IndexerStatus> GetStatusAsync(CancellationToken token = default) => _pipeClient.GetStatusAsync(token);

    public Task<bool> PingAsync(CancellationToken token = default) => _pipeClient.PingAsync(token);

    // Asks the running service to launch the hook process into this caller's session. See SearchPipeClient's
    // method of the same name for the elevation semantics.
    public Task<(bool Ok, int Pid, string? Error)> RequestHookLaunchAsync(bool requestElevation, CancellationToken token = default)
        => _pipeClient.RequestHookLaunchAsync(requestElevation, token);

    // Hands a staged update package to the service for installation. See SearchPipeClient's method of the
    // same name -- Ok means the updater is running, not that the files are in place yet.
    public Task<(bool Ok, string? Error)> RequestApplyUpdateAsync(string sourceDir, CancellationToken token = default)
        => _pipeClient.RequestApplyUpdateAsync(sourceDir, token);

    // Fire-and-forget cache clear, forwarded to the pipe client -- see SearchPipeClient's method of the same name.
    public Task ClearPathCachesAsync(CancellationToken token = default) => _pipeClient.ClearPathCachesAsync(token);

    // bypassExclusions: opts this one search out of ExcludedPaths/IgnoredPathGlobs/IgnoredPathRegexes
    // filtering. The caller is responsible for stripping whatever query-string marker triggers this
    // (see QueryTokenScanner.StripExclusionBypass) BEFORE calling here -- `query` itself is always
    // matched/highlighted verbatim, so a caller must never pass the marker through as part of it. Also
    // forced on automatically for a path-mode query (see effectiveBypassExclusions below) -- typing an
    // exact path is the same "I want to see what's actually here" intent regardless of the marker. Only
    // covers results that are already indexed -- content that was never indexed in the first place (an
    // excluded/unconfigured network or WSL root, or a local drive not enabled for indexing) has nothing
    // to unfilter here; recovering that is CheckNeedsLiveSearch's live-scan fallback's job instead.
    //
    // Category and filename scopes reach index sources before their result budget, and the live
    // fallback before matching. Its 10,000 enumerated-entry ceiling still applies to the raw cache.
    //
    // includeHidden: opts this one search out of the always-on Hidden/System result filter. Set only by
    // the "\hidden" query modifier (see QueryTokenScanner.StripHidden), which the caller strips from
    // `query` before calling here. It is independent of bypassExclusions: "*" never turns hidden entries on.
    public async Task<bool> SearchStreamingAsync(string query, int maxResults, int maxAppResults, string? directoryFilter, Action<SearchResult> onResult, CancellationToken token = default, Action? onLocalSearchFailed = null, bool bypassExclusions = false, bool includeHidden = false, string? fileNameFilter = null, SearchCategoryFilter category = SearchCategoryFilter.All)
    {
        using var queryAbort = CancellationTokenSource.CreateLinkedTokenSource(token);
        token = queryAbort.Token;
        var settings = UserSettings.Load();
        var exclusionRules = ExclusionRuleSet.From(settings);
        // No longer clamped to 2000. The service returns everything that matches and the caller decides
        // what to do with it; asking for a multiple of maxResults existed only to leave headroom for the
        // exclusion filtering below, which is pointless once maxResults is itself unbounded.
        var fileCandidateLimit = maxResults >= int.MaxValue / 4 ? int.MaxValue : Math.Max(maxResults * 4, maxResults);

        var isSearchDir = !string.IsNullOrEmpty(directoryFilter);
        var msg = new SearchRequestMessage
        {
            Id = isSearchDir ? SearchRequestId.SearchDir : SearchRequestId.Search,
            Limit = fileCandidateLimit,
            AppLimit = maxAppResults,
            DirectoryFilter = isSearchDir ? directoryFilter : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Query = query,
            ExactMatch = !settings.EnableFuzzyMatch,
            OrFirstPrecedence = settings.OrFirstPrecedence,
            DisabledAliasComponents = settings.DisabledPluginComponents
                .Where(c => c.Contains("::AliasProvider::", StringComparison.OrdinalIgnoreCase))
                .Concat(settings.DisabledPluginAssemblies.Select(dll => dll + "::AliasProvider::*"))
                .ToList(),
            FileNameFilter = fileNameFilter,
            Category = category,
        };

        var disabledIds = AliasProviderRegistry.ResolveDisabledProviders(msg.DisabledAliasComponents);
        SearchContext.DisabledAliasIds = disabledIds;
        // Applies to the sources this process searches itself (network drives, live directory scans);
        // the local-drive path carries the same flag over the pipe instead -- see SearchStreamPump.
        SearchContext.FuzzyMatchEnabled = !msg.ExactMatch;
        SearchContext.AndFirstPrecedence = !msg.OrFirstPrecedence;

        var parsed = SearchQueryParser.Parse(query);
        // A path-mode query ("C:\Windows\...") is the user typing an exact location they want to look at,
        // same as ExplorerSearchHelper's "current folder" search always passing bypassExclusions: true for
        // the directory the user is actually standing in -- global exclusion settings have no business
        // hiding results from a location the user explicitly pointed at either way.
        var effectiveBypassExclusions = bypassExclusions || parsed.IsPathMode;

        var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var uniqueOnResult = new Action<SearchResult>(result =>
        {
            // Unconditional unless the query carries the "\hidden" modifier: "*" only opts out of the
            // user's own ExcludedPaths/Globs/Regexes configuration, not hidden/system attributes.
            if (!AdmitsResult(result, includeHidden))
                return;

            lock (seenPaths)
            {
                if (!seenPaths.Add(result.Path))
                    return;
            }
            onResult(result);
        });

        var localTask = Task.Run(async () =>
        {
            try
            {
                var filterTicks = 0L;
                var kept = 0;
                await SearchPipeClient.SendSearchPipeCommandAsync(msg, result =>
                {
                    var filterStart = SearchPerf.Start();
                    try
                    {
                        if (effectiveBypassExclusions || !exclusionRules.IsExcluded(result, directoryFilter))
                        {
                            kept++;
                            uniqueOnResult(result);
                        }
                    }
                    finally
                    {
                        filterTicks += SearchPerf.ElapsedTicks(filterStart);
                    }
                }, token).ConfigureAwait(false);
                SearchPerf.Log($"[pipe.filter] kept={kept} filter={SearchPerf.MsFromTicks(filterTicks):F0}ms");
                return true;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                if (SearchRegexTimeoutException.IsTimeout(ex)) { queryAbort.Cancel(); throw; }
                Logger.Log($"[SearchService] Streaming local search failed: {ex.Message}", LogLevel.Error);
                onLocalSearchFailed?.Invoke();
                return false;
            }
        }, token);

        var networkTask = Task.Run(() =>
        {
            try
            {
                return SearchServiceHelper.SearchNetworkDrives(query, fileCandidateLimit, directoryFilter, exclusionRules, effectiveBypassExclusions, uniqueOnResult, token, fileNameFilter, category);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                if (SearchRegexTimeoutException.IsTimeout(ex)) { queryAbort.Cancel(); throw; }
                Logger.Log($"[SearchService] Network drive search failed: {ex.Message}", LogLevel.Error);
                return false;
            }
        }, token);

        var needsLiveSearch = false;
        var liveScanDir = string.Empty;
        var liveScanFilter = string.Empty;
        // The regex clauses the live scan has to apply too -- they are part of the query, not of the text
        // the live pattern is built from (see the two branches below).
        string[]? liveScanRegexes = null;

        if (parsed.IsPathMode && !string.IsNullOrEmpty(parsed.ExactPathLower))
        {
            var resolved = LiveDirectorySearcher.ResolvePathModeSearch(parsed.ExactPathLower);
            if (!string.IsNullOrEmpty(resolved.DirectoryToScan) && SearchServiceHelper.CheckNeedsLiveSearch(resolved.DirectoryToScan, exclusionRules))
            {
                needsLiveSearch = true;
                liveScanDir = resolved.DirectoryToScan;
                liveScanFilter = resolved.FilterQuery;
                // The path fragment is only the tail of the path, so it never carries the clauses itself;
                // without this the live scan matched on the fragment alone and streamed every child of a
                // directory the index does not cover, regex and all.
                liveScanRegexes = parsed.Regexes;
            }
        }
        else if (!string.IsNullOrEmpty(directoryFilter) && _scopeLiveSearchCache.GetOrAdd(directoryFilter,
            dir => SearchServiceHelper.CheckNeedsLiveSearch(dir, exclusionRules) && Directory.Exists(dir)))
        {
            needsLiveSearch = true;
            liveScanDir = directoryFilter;
            // Split off this query's own clauses: the live pattern is built through ParseText, which takes
            // the clauses as an argument instead of lifting them out of the text.
            liveScanFilter = RegexQueryParser.Split(query, out _);
            liveScanRegexes = parsed.Regexes;
        }

        Task<bool>? liveTask = null;
        if (needsLiveSearch && !string.IsNullOrEmpty(liveScanDir))
        {
            liveTask = Task.Run(async () =>
            {
                try
                {
                    var onlyDirectChildren = parsed.IsPathMode && string.IsNullOrEmpty(liveScanFilter);
                    return await SearchLiveDirectoryAsync(liveScanDir, liveScanFilter, uniqueOnResult, token,
                        onlyDirectChildren, fileNameFilter, category, liveScanRegexes, parsed.IsPathMode).ConfigureAwait(false);
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    if (SearchRegexTimeoutException.IsTimeout(ex)) { queryAbort.Cancel(); throw; }
                    Logger.Log($"[SearchService] Live directory search failed: {ex.Message}", LogLevel.Error);
                    return false;
                }
            }, token);
        }

        var tasks = new List<Task<bool>> { localTask, networkTask };
        if (liveTask != null) tasks.Add(liveTask);

        var results = await Task.WhenAll(tasks).ConfigureAwait(false);
        return results.Any(r => r);
    }

    // One lazy walk per directory. Query cancellation abandons its callbacks/wait, while the service
    // owns the scan lifetime so subsequent keystrokes can reuse all raw entries.
    internal async Task<bool> SearchLiveDirectoryAsync(string directory, string query, Action<SearchResult> onResult,
        CancellationToken token, bool onlyDirectChildren = false, string? fileNameFilter = null,
        SearchCategoryFilter category = SearchCategoryFilter.All, string[]? regexes = null, bool queryIsPathFragment = false)
    {
        token.ThrowIfCancellationRequested();
        var liveMatches = 0;
        var ownsScan = false;
        var failure = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var failed = failure.Task.KeepObserved();
        var scanTask = _liveScans.GetOrAdd(directory, (dir, scanToken) =>
        {
            ownsScan = true;
            return LiveDirectorySearcher.ScanDirectory(dir, 10000, scanToken,
                liveQuery: query, onLiveMatch: result =>
                {
                    token.ThrowIfCancellationRequested();
                    Interlocked.Increment(ref liveMatches);
                    onResult(result);
                }, onlyDirectChildren: onlyDirectChildren, parentPath: directory,
                liveMatchToken: token, regexes: regexes, fileNameFilter: fileNameFilter, category: category,
                queryIsPathFragment: queryIsPathFragment, onLiveFailure: error => failure.TrySetException(error));
        }, onlyDirectChildren);
        var completed = await Task.WhenAny(scanTask, failed).WaitAsync(token).ConfigureAwait(false);
        if (completed == failed || failed.IsFaulted)
            await failed.ConfigureAwait(false);
        var entries = await scanTask.WaitAsync(token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        // The cold caller already matched and delivered every eligible entry. Other callers match once
        // against the same raw list, with their own query/scope/category.
        return ownsScan ? Volatile.Read(ref liveMatches) > 0
            : LiveDirectorySearcher.MatchAndStream(entries, query, onResult, token,
                onlyDirectChildren, directory, regexes, fileNameFilter, category, queryIsPathFragment);
    }

    // In-memory index lookup only (no disk I/O) -- the most recently modified entries across all of the
    // given directories' subtrees, most recent first. The elevated service only tracks local drive
    // letters, so network/WSL directories are queried in-process here (same split as SearchStreamingAsync's
    // localTask/networkTask) and merged by actual modification time rather than just concatenated.
    public async Task<List<SearchResult>> GetRecentFilesAsync(IReadOnlyList<string> directories, int limit, int maxAgeMinutes, CancellationToken token = default)
    {
        var networkTask = Task.Run(() =>
        {
            try
            {
                return UserNetworkDriveSearch.GetRecentFiles(directories, limit, maxAgeMinutes);
            }
            catch (Exception ex)
            {
                Logger.Log($"[SearchService] Network drive GetRecentFiles failed: {ex.Message}", LogLevel.Error);
                return new List<SearchResult>();
            }
        }, token);

        var resp = await SendPipeCommandAsync(new SearchRequestMessage { Id = SearchRequestId.GetRecentFiles, Directories = directories.ToList(), Limit = limit, MaxAgeMinutes = maxAgeMinutes }, token).ConfigureAwait(false);
        if (resp.Kind == PipeResponseKind.Error) Logger.Log($"[SearchService] GetRecentFiles failed: {resp.Message}", LogLevel.Error);
        var localResults = resp.Kind == PipeResponseKind.RecentFiles && resp.RecentFiles != null ? resp.RecentFiles : new List<SearchResult>();

        var networkResults = await networkTask.ConfigureAwait(false);
        var merged = localResults.Concat(networkResults).OrderByDescending(r => r.Metadata.Modified);
        return (limit > 0 ? merged.Take(limit) : merged).ToList();
    }

    // Forwards to the pipe client -- kept on SearchService itself since SearchServiceManagementExtensions
    // and other callers already reach this as an instance method (`service.SendPipeCommandAsync(...)`).
    internal Task<PipeResponse> SendPipeCommandAsync(SearchRequestMessage msg, CancellationToken token)
        => _pipeClient.SendPipeCommandAsync(msg, token);

    // The hidden/system admission rule shared by every result source. Hidden and System are filtered
    // together (desktop.ini carries both), so the single "\hidden" modifier admits both.
    internal static bool AdmitsResult(SearchResult result, bool includeHidden)
        => includeHidden || !FileSystemItemFilter.IsHiddenOrSystem(result);

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;
        _liveScans.Dispose();
        GC.SuppressFinalize(this);
    }
}
