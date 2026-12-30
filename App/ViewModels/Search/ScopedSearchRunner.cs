using Lertaro.App.ViewModels.Search.Dispatch;
using Lertaro.Core;
using Lertaro.Core.Services.Search;
using Lertaro.Core.SearchIndex.Query;
using Lertaro.PluginSdk.Helpers;

namespace Lertaro.App.ViewModels.Search;

// Coordinates searches across scoped folders. SearchService owns index operations.
internal static class ScopedSearchRunner
{
    public const string ShortcutSupplementFilter = "*.lnk;*.url";

    internal static bool ShouldRunPriorityRoots(string query, string? searchScope,
        FileFilterScopeDirective? scopeDirective, bool bypassExclusions) =>
        !bypassExclusions && string.IsNullOrEmpty(searchScope)
        && scopeDirective is not { Folders.Count: > 0 } && !SearchQueryParser.Parse(query).IsPathMode;

    public static bool ShouldRunShortcutSupplement(
        int fileLimit,
        bool foldersOnly,
        string? searchScope,
        FileFilterScopeDirective? scopeDirective, string query = "") =>
        fileLimit < int.MaxValue
        && !foldersOnly
        && string.IsNullOrEmpty(searchScope)
        && scopeDirective is not { Folders.Count: > 0 }
        && !SearchQueryParser.Parse(query).IsPathMode;

    // The rows ShortcutSupplementFilter would contribute. The renderer asks whether the main query already
    // surfaced one before paying for the second pass, so these two extension lists have to stay in step.
    public static bool IsSupplementShortcutPath(string path) =>
        path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)
        || path.EndsWith(".url", StringComparison.OrdinalIgnoreCase);

    public static async Task RunAsync(
        SearchService searchService,
        FileFilterScopeDirective directive,
        string query,
        int fileLimit,
        int appLimit,
        Action<SearchResult> onResult,
        Action onLocalSearchFailed,
        bool bypassExclusions,
        bool includeHidden,
        CancellationToken token)
    {
        var failureReported = 0;
        void ReportLocalSearchFailedOnce()
        {
            if (Interlocked.Exchange(ref failureReported, 1) == 0)
                onLocalSearchFailed();
        }

        var tasks = directive.Folders.Select(folder => RunFolderAsync(
            searchService, folder, query, fileLimit, appLimit, onResult,
            ReportLocalSearchFailedOnce, bypassExclusions, includeHidden, directive.FilterPattern, token, SearchCategoryFilter.All)).ToArray();

        try
        {
            await Task.WhenAll(tasks).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Superseded or window-closed: scoped searches stop silently like unscoped searches.
        }
    }

    /// <summary>
    /// Searches each high-priority directory on its own and adds what it finds to the same result stream.
    /// </summary>
    /// <remarks>
    /// The engine truncates the shared candidate pool by name relevance before the App can apply priority,
    /// so a promoted folder with ordinary names ("Readme.txt") could never reach the ranking. These rows are
    /// additive and unordered; the App re-ranks the merged set, where the priority rules put them first.
    /// The category must match the main query, so other kinds cannot consume the per-root budget.
    /// Failures are swallowed per folder: a broken rule must not cost the query its normal results.
    /// </remarks>
    public static async Task RunPriorityRootsAsync(
        SearchService searchService,
        IReadOnlyList<string> roots,
        string query,
        int perRootLimit,
        int appLimit,
        Action<SearchResult> onResult,
        CancellationToken token,
        SearchCategoryFilter category,
        bool includeHidden = false)
    {
        var tasks = roots.Select(root => RunFolderAsync(
            searchService, root, query, perRootLimit, appLimit, onResult,
            onLocalSearchFailed: static () => { }, bypassExclusions: false, includeHidden, fileNameFilter: null, token, category)).ToArray();

        try
        {
            await Task.WhenAll(tasks).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Same rule as the folder fan-out above.
        }
    }

    /// <summary>
    /// Ensures top-ranked <c>.lnk</c>/<c>.url</c> shortcuts across every drive reach bounded quick/inline
    /// windows even when a short initials query matches hundreds of non-shortcut files first (#507).
    /// </summary>
    public static async Task RunShortcutSupplementAsync(
        SearchService searchService,
        string query,
        int shortcutLimit,
        int appLimit,
        Action<SearchResult> onResult,
        CancellationToken token,
        bool includeHidden = false)
    {
        try
        {
            await searchService.SearchStreamingAsync(
                query,
                shortcutLimit,
                appLimit,
                directoryFilter: null,
                onResult,
                token,
                onLocalSearchFailed: static () => { },
                bypassExclusions: false,
                includeHidden: includeHidden,
                fileNameFilter: ShortcutSupplementFilter).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Same cancellation contract as priority roots above.
        }
        catch (Exception ex) when (!Core.SearchIndex.SearchRegexTimeoutException.IsTimeout(ex))
        {
            Logger.Log($"[ScopedSearchRunner] Shortcut supplement search failed: {ex.Message}", LogLevel.Warn);
        }
    }

    private static async Task RunFolderAsync(
        SearchService searchService,
        string folder,
        string query,
        int fileLimit,
        int appLimit,
        Action<SearchResult> onResult,
        Action onLocalSearchFailed,
        bool bypassExclusions,
        bool includeHidden,
        string? fileNameFilter,
        CancellationToken token,
        SearchCategoryFilter category)
    {
        try
        {
            await searchService.SearchStreamingAsync(
                query, fileLimit, appLimit, folder, onResult, token,
                onLocalSearchFailed, bypassExclusions, includeHidden, fileNameFilter: fileNameFilter, category: category).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (!Core.SearchIndex.SearchRegexTimeoutException.IsTimeout(ex))
        {
            Logger.Log($"[ScopedSearchRunner] Search of '{folder}' failed: {ex.Message}", LogLevel.Warn);
        }
    }
}
