using Lertaro.Core.Indexer.Usn;

using Lertaro.Core.DriveMonitoring;
namespace Lertaro.Core;

internal class SearchEngineInitializer
{
    private readonly UsnIndexer _indexer;
    private readonly string _indexCacheDir;
    private readonly Action<string>? _onRemovalRequested;

    // What this initialization hands every waiter, monitor and removal scope it starts. Each holds its request
    // until Run has called onComplete(false): the engine refuses every rebuild request while its full rebuild
    // runs (see SearchEngineDriveMaintenance.TryBeginRebuild), and that lasts until then. After that, each
    // passes its request straight through.
    internal Action<string> RequestRebuild { get; }
    // A removal recovery (query-remove-failed, or a re-attach after remove-complete) is a forced rebuild, so it
    // keeps that meaning when it is flushed.
    internal Action<string> RequestRebuildAfterRemoval { get; }
    // Marks initialization complete and flushes what was held.
    private readonly Action _completeInitialization;

    // The engine's own callbacks are captured by the deferral below and kept in no field. So nothing in this
    // class can hand a monitor or waiter a callback that skips the deferral: StartMonitor and
    // EnsureDriveStatuses can only reach the two Request* entry points.
    public SearchEngineInitializer(
        UsnIndexer indexer,
        string indexCacheDir,
        Action<string>? onReindexRequired = null,
        Action<string>? onRemovalRequested = null,
        Action<string>? onReindexAfterRemoval = null)
    {
        _indexer = indexer;
        _indexCacheDir = indexCacheDir;
        _onRemovalRequested = onRemovalRequested;
        // The same fallback DriveMonitorFactory.CreateRemovalMonitor applies.
        onReindexAfterRemoval ??= onReindexRequired;

        var gate = new object();
        var complete = false;
        var plain = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var forced = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Action<string> Defer(HashSet<string> deferred, Action<string>? request) => drive =>
        {
            lock (gate)
            {
                if (!complete)
                {
                    deferred.Add(drive);
                    return;
                }
            }
            request?.Invoke(drive);
        };
        RequestRebuild = Defer(plain, onReindexRequired);
        RequestRebuildAfterRemoval = Defer(forced, onReindexAfterRemoval);
        _completeInitialization = () =>
        {
            List<string> forcedDrives, plainDrives;
            lock (gate)
            {
                complete = true;
                forcedDrives = forced.ToList();
                // A forced rebuild also answers a plain request for the same drive. Sent as well, the plain
                // one would only become a follow-up walk of that rebuild.
                plainDrives = plain.Except(forced, StringComparer.OrdinalIgnoreCase).ToList();
                forced.Clear();
                plain.Clear();
            }
            foreach (var drive in forcedDrives)
                onReindexAfterRemoval?.Invoke(drive);
            foreach (var drive in plainDrives)
                onReindexRequired?.Invoke(drive);
        };
    }

    internal static bool CanUseCachedUsnCatchUp(bool isComplete, bool supportsUsnJournal) => isComplete && supportsUsnJournal;

    /// <summary>
    /// The overall status to settle on when initialization threw. A state that already describes a usable
    /// index must survive a late fault, but an in-flight one cannot: <c>Run</c>'s finally clears
    /// <c>_isRebuilding</c> without touching the state, so a left-behind pending/indexing/loading-cache
    /// value is progress that never advances for the life of the process -- and
    /// <see cref="SearchEngine.GetStatus"/> only re-detects drives while the state is settled, so drives
    /// attached afterwards would never appear either. "error" is the failure value the App already renders
    /// (it is also what the App synthesises when the service cannot be reached at all).
    /// </summary>
    internal static string ResolveStateAfterFailure(string stateAtFailure) =>
        stateAtFailure is "ready" or "cached" or "idle" ? stateAtFailure : "error";

    private void EnsureDriveStatuses(IReadOnlyList<string> detectedDrives, IReadOnlyList<string> enabledDrives, CancellationToken parentToken)
    {
        var enabled = new HashSet<string>(enabledDrives, StringComparer.OrdinalIgnoreCase);
        var statuses = detectedDrives.Select(d => new UsnIndexer.DriveIndexStatus
        {
            Drive = d,
            Enabled = enabled.Contains(d),
            Kind = VolumeHelper.GetDisplayFileSystemType(d),
            State = enabled.Contains(d) ? "pending" : "disabled",
            CachePath = LocalDriveCacheLocator.GetCachePath(_indexCacheDir, d)
        }).ToList();

        // A drive with a cached index that is not mounted has no detection row, so nothing would ever list
        // it again -- and its cache would then be restored only if some status poll happened to watch the
        // volume come back. Give it the row the Settings list needs and hand it the same re-insertion
        // recovery a drive loses mid-monitoring gets, so a disk that was still in a bag when the service
        // started is indexed once it is plugged in. GetCachePath cannot name its file: an unplugged volume
        // has no live identity to query, so the path comes from the cached header instead.
        foreach (var cached in LocalDriveCacheLocator.ListCachedDrives(_indexCacheDir))
        {
            if (detectedDrives.Contains(cached.Drive, StringComparer.OrdinalIgnoreCase))
                continue;
            statuses.Add(new UsnIndexer.DriveIndexStatus
            {
                Drive = cached.Drive,
                Enabled = false,
                Kind = "-",
                State = "unavailable",
                CachePath = cached.Path
            });
            DriveArrivalRecovery.ArmForReinsertion(_indexer, cached.Drive, parentToken, RequestRebuild);
        }

        _indexer.SetDriveStatuses(statuses);
    }

    // `machineSettings` is the engine's current selection, the same object SearchEngineDriveMaintenance reads,
    // so the drives built here are the drives its status refresh then keeps.
    public void Run(bool forceRebuild, CancellationTokenSource cts, Action<bool> onComplete, MachineSettings machineSettings)
    {
        DriveIndexRemovalScope CreateRemovalScope(string drive, CancellationToken parentToken) =>
            DriveIndexRemovalScope.Register(drive, parentToken,
                () => _indexer.SetDriveState(drive, "unavailable"), RequestRebuild);

        var supportedDrives = new List<string>();
        try
        {
            var detectedDrives = VolumeHelper.DetectIndexableLocalDrives();
            supportedDrives = detectedDrives
                .Where(d => machineSettings.IsLocalDriveEnabled(VolumeHelper.GetVolumeId(d)))
                .ToList();

            EnsureDriveStatuses(detectedDrives, supportedDrives, cts.Token);

            var loadedFromCache = false;
            List<(string Drive, ulong JournalId, long NextUsn)> cachedMetadata = new();

            if (!forceRebuild)
            {
                Logger.Log("[SearchEngineInitializer] Attempting to load per-drive index caches...");
                lock (_indexer.LockObj)
                {
                    _indexer.Status.State = "loading-cache";
                    _indexer.Status.Progress = 0;
                }

                cachedMetadata = _indexer.LoadDrivesFromCache(_indexCacheDir, supportedDrives);
                if (cachedMetadata.Count > 0)
                {
                    Logger.Log($"[SearchEngineInitializer] Loaded {cachedMetadata.Count}/{supportedDrives.Count} per-drive caches. Instantly unblocking UI for instant search.");

                    lock (_indexer.LockObj)
                    {
                        _indexer.Status.State = "ready";
                        _indexer.Status.Progress = 100;
                        _indexer.Status.ActiveDrives = cachedMetadata.Select(m => m.Drive).ToList();
                    }

                    loadedFromCache = true;
                }
                else
                {
                    Logger.Log("[SearchEngineInitializer] No per-drive caches loaded. Falling back to full scan.", LogLevel.Warn);
                }
            }

            var monitorsToStart = new List<(string Drive, ulong JournalId, long NextUsn)>();

            if (loadedFromCache)
            {
                // Catch up from the cached USN silently in background. Subscribers are released only
                // after every cached drive has caught up and any fallback rebuild has completed, so a
                // plugin cannot start scanning against an index that is still being replayed.
                using var deferredDirectoryNotifications = _indexer.SuspendDirectoryChangeNotifications();
                var updatedMetadata = new List<(string Drive, ulong JournalId, long NextUsn)>();

                for (var i = 0; i < cachedMetadata.Count; i++)
                {
                    var meta = cachedMetadata[i];
                    // An incomplete cache (a checkpoint from a scan interrupted by a crash/restart before
                    // it finished) must not be mistaken for "nothing more to do" -- leaving it OUT of
                    // updatedMetadata here means it falls into missingDrives below and gets a real rebuild,
                    // same as NetworkIndexer.Configure's own IsComplete-gated resume for network drives.
                    // Its LiveIndex stays in _recordIndexes (nothing here drops it), so that rebuild picks
                    // it up as a TreeDiffBaseline resume point instead of starting fully from scratch.
                    if (!CanUseCachedUsnCatchUp(_indexer.IsDriveIndexComplete(meta.Drive), VolumeHelper.SupportsUsnJournal(meta.Drive)))
                        continue;

                    try
                    {
                        using var removalScope = DriveIndexRemovalScope.Register(meta.Drive, cts.Token,
                            () => _indexer.SetDriveState(meta.Drive, "unavailable"), RequestRebuild);
                        var newUsn = _indexer.CatchUpDrive(meta.Drive, meta.JournalId, meta.NextUsn, removalScope.Token);
                        if (newUsn < 0)
                        {
                            // One drive's journal mismatch (journal recreated, drive letter reassigned, ...)
                            // must not discard every OTHER drive's freshly loaded index: keep this drive out
                            // of updatedMetadata so it lands in the per-drive rebuild set below, while the
                            // rest keep serving search from their loaded caches. CatchUpDrive applies nothing
                            // on failure (records only go in when the new USN is valid), so the stale index
                            // stays consistent until its rebuild replaces it.
                            Logger.Log($"[SearchEngineInitializer] Silent catch-up failed for drive {meta.Drive} (journal mismatch or error). Requiring a per-drive re-index.", LogLevel.Error);
                            continue;
                        }

                        updatedMetadata.Add((meta.Drive, meta.JournalId, newUsn));
                    }
                    catch (OperationCanceledException)
                    {
                        Logger.Log($"[SearchEngineInitializer] Silent catch-up cancelled for drive {meta.Drive}.", LogLevel.Warn);
                    }
                }

                Logger.Log("[SearchEngineInitializer] Silent background catch-up completed.");
                monitorsToStart.AddRange(updatedMetadata);
                TrySaveDriveCache(updatedMetadata, "catch-up");

                var loadedDrives = new HashSet<string>(updatedMetadata.Select(m => m.Drive), StringComparer.OrdinalIgnoreCase);
                var missingDrives = supportedDrives.Where(d => !loadedDrives.Contains(d)).ToList();
                if (missingDrives.Count > 0)
                {
                    Logger.Log($"[SearchEngineInitializer] Building missing/incomplete/failed per-drive indices: {string.Join(", ", missingDrives)}");
                    var missingMetadata = _indexer.BuildDrives(missingDrives, clearExisting: false, cacheDir: _indexCacheDir,
                        getToken: _ => cts.Token, createDriveRemovalScope: CreateRemovalScope, forceFullScan: true);
                    monitorsToStart.AddRange(missingMetadata);
                }
            }

            if (!loadedFromCache)
            {
                Logger.Log("[SearchEngineInitializer] Building new index from scratch...");
                var newMetadata = _indexer.BuildDrives(supportedDrives, clearExisting: true, cacheDir: _indexCacheDir,
                    getToken: _ => cts.Token, createDriveRemovalScope: CreateRemovalScope, forceFullScan: forceRebuild);
                monitorsToStart = newMetadata;
                lock (_indexer.LockObj)
                {
                    _indexer.Status.State = "ready";
                    _indexer.Status.Progress = 100;
                }
            }

            _indexer.CompactMemory();

            var monitorDrives = new HashSet<string>(monitorsToStart.Select(m => m.Drive), StringComparer.OrdinalIgnoreCase);
            foreach (var drive in supportedDrives)
            {
                if (monitorDrives.Contains(drive))
                    continue;
                // No monitor means nobody is reading this volume's journal: whatever index it still holds can
                // no longer be reconciled, and writing "failed" alone left those rows serving searches for the
                // rest of the session. Ask for the drive's own recovery instead -- that path ends in "failed"
                // too if the rebuild cannot work, and parks the drive if the volume has since left.
                Logger.Log($"[SearchEngineInitializer] Drive {drive} ended initialization with no monitor; requesting its own recovery.", LogLevel.Error);
                // A folder walk that built nothing leaves its recorder registered for its build to settle.
                // Whatever was left to it (a live monitor a cancelled per-drive rebuild started before this
                // startup's walk) is covered by the request below.
                FolderWalkRecorder.Discard(_indexer, drive, cts.Token);
                _indexer.ConsumeFailedHandIn(drive); // this request covers a failed hand-in too
                RequestRebuild(drive);
            }

            foreach (var (drive, journalId, nextUsn) in monitorsToStart)
            {
                StartMonitor(drive, journalId, nextUsn, cts.Token);
            }

            Logger.Log($"[SearchEngineInitializer] Started real-time USN monitors for {monitorsToStart.Count(m => VolumeHelper.SupportsUsnJournal(m.Drive))} drives.");
        }
        catch (Exception ex)
        {
            Logger.Log($"[SearchEngineInitializer] Index initialization failed: {ex}", LogLevel.Error);
            // A walk recorder kept for a drive whose monitor never started has nobody left to hand over to. A
            // re-walk a live monitor left to it is still owed, and so is the re-index of a failed hand-in.
            foreach (var drive in supportedDrives)
            {
                if (FolderWalkRecorder.Discard(_indexer, drive, cts.Token) | _indexer.ConsumeFailedHandIn(drive))
                    RequestRebuild(drive);
            }
            var settled = ResolveStateAfterFailure(_indexer.Status.State);
            lock (_indexer.LockObj)
            {
                _indexer.Status.State = settled;
            }
            _indexer.NotifyStatusChanged();
        }
        finally
        {
            onComplete(false);
            _completeInitialization();
        }
    }

    private void TrySaveDriveCache(List<(string Drive, ulong JournalId, long NextUsn)> metadata, string stage)
    {
        if (metadata.Count == 0)
            return;
        try
        {
            _indexer.SaveDrivesToCache(_indexCacheDir, metadata, RequestRebuild);
        }
        catch (Exception ex)
        {
            Logger.Log($"[SearchEngineInitializer] Failed to save drive cache after {stage}: {ex.Message}", LogLevel.Warn);
        }
    }

    private void StartMonitor(string drive, ulong journalId, long nextUsn, CancellationToken token) =>
        DriveMonitorFactory.EnsureMonitor(_indexer, drive, journalId, nextUsn, token, token, RequestRebuild,
            _onRemovalRequested, RequestRebuildAfterRemoval);
}
