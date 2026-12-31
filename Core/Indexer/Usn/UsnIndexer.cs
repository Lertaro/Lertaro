using Lertaro.PluginSdk.Helpers;
using Lertaro.Core.IndexV2;
using Lertaro.Core.DriveMonitoring;

using Lertaro.Core.Indexer.Usn.Journal;
namespace Lertaro.Core.Indexer.Usn;

// Partial: the status types it publishes, and SnapshotStatus, live in UsnIndexerStatus.cs.
public partial class UsnIndexer : IDisposable
{
    public event Action<IndexerStatus>? StatusChanged;
    private long _lastProgressPublishTicks;

    internal readonly object _lockObj = new();
    internal readonly JournalReader _reader = new();
    internal readonly Dictionary<string, DriveRuntimeMetadata> _driveMetadata = new(StringComparer.OrdinalIgnoreCase);
    // Guarded by _lockObj for structural changes (add/remove a drive); each LiveIndex then guards its
    // own Snapshot/DeltaOverlay pair independently -- see SearchCoordinator's header comment.
    internal readonly Dictionary<string, LiveIndex> _recordIndexes = new(StringComparer.OrdinalIgnoreCase);
    // One live monitor per drive -- see DriveMonitorFactory, the sole place that populates this. Managed
    // via UsnIndexerMonitorExtensions (Register/Remove/DisposeAll), internal rather than private so those
    // extension methods can reach it.
    internal readonly Dictionary<string, IDisposable> _driveMonitors = new(StringComparer.OrdinalIgnoreCase);
    // Drives whose FolderDriveMonitor detected a change while a rebuild was in progress for that same
    // drive -- see UsnIndexerExtensions.ApplyFolderChange (sets it) and ConsumeMissedFolderChangeDuringRebuild
    // (consumes it to queue one follow-up refresh once the rebuild finishes).
    internal readonly HashSet<string> _missedFolderChangeDuringRebuild = new(StringComparer.OrdinalIgnoreCase);
    // A non-journal drive's changes seen while it was being walked, waiting for its live monitor to start --
    // see FolderWalkRecorder. Guarded by _lockObj.
    internal readonly Dictionary<string, FolderWalkRecorder> _walkRecorders = new(StringComparer.OrdinalIgnoreCase);
    // Drives whose rebuild could not write or open its new index (UsnIndexerBuildExtensions.OnDriveCompleted):
    // the drive serves the snapshot on disk again, without what the dropped index held, and owes a re-index.
    // Consumed by the build's settle (DriveArrivalRecovery.SettleFailedBuild, or the startup's). Guarded by _lockObj.
    internal readonly HashSet<string> _failedHandIns = new(StringComparer.OrdinalIgnoreCase);
    // Drives whose index the idle compactor (CompactIdleDeltas) or the catch-up save (SaveDrivesToCache) just
    // found unusable: dropped, or for a journal drive kept with its watermark pinned until its catch-up
    // replaces it. Either way they serve nothing, so their rebuild skips the retry backoff once. Only read by
    // the request; consumed by the rebuild of the drive that runs next (SearchEngineDriveMaintenance.RebuildDrive).
    // Guarded by _lockObj.
    internal readonly HashSet<string> _leftUnusable = new(StringComparer.OrdinalIgnoreCase);
    // Called when a folder change leaves a drive's delta big enough for CompactIdleDeltas to fold in --
    // SearchEngine arms its idle tick with it. See UsnIndexerExtensions.PublishFolderChange.
    internal Action? DeltaCompactionDue;
    // Drives currently replaying a journal catch-up -- see UsnIndexerCatchUpExtensions (sets/clears it)
    // and UsnIndexerDurabilityExtensions.CompactIdleDeltas (stays out of a replay's way).
    internal readonly HashSet<string> _replayingDrives = new(StringComparer.OrdinalIgnoreCase);
    private readonly DirectoryChangeNotificationGate _directoryChangeNotificationGate;

    public UsnIndexer() => _directoryChangeNotificationGate = new DirectoryChangeNotificationGate(RaiseDirectoriesChangedImmediately);

    public IndexerStatus Status { get; } = new();
    public object LockObj => _lockObj;

    internal IDisposable SuspendDirectoryChangeNotifications() => _directoryChangeNotificationGate.Begin();

    internal void PublishDirectoryChange(string drive, IReadOnlyCollection<string>? changedDirectories)
    {
        if (_directoryChangeNotificationGate.TryDefer(drive, changedDirectories))
            return;

        RaiseDirectoriesChangedImmediately(drive, changedDirectories);
    }

    private void RaiseDirectoriesChangedImmediately(string drive, IReadOnlyCollection<string>? changedDirectories)
    {
        try
        {
            DirectoriesChanged?.Invoke(drive, changedDirectories);
        }
        catch (Exception ex)
        {
            Logger.Log($"[UsnIndexer] A directory-change subscriber threw: {ex.Message}", LogLevel.Error);
        }
    }

    // JournalId/NextUsn here are the LIVE catch-up position: the monitor advances them through
    // UsnIndexerDurabilityExtensions.AdvanceJournalWatermark after every batch it actually applied, which
    // is what a persisted snapshot gets stamped with and therefore where the next cold start replays
    // FROM. A LiveIndex's own Snapshot.JournalId/NextUsn only reflect the position as of its last
    // compaction. The other fields are immutable identity, carried straight through from the store that
    // first built this drive.
    internal sealed class DriveRuntimeMetadata
    {
        public FileRecordSourceKind SourceKind { get; init; }
        public FileRecordIdKind IdKind { get; init; }
        public string FileSystemType { get; init; } = string.Empty;
        public uint VolumeSerialNumber { get; init; }
        public UInt128 RootId { get; init; }
        public ulong JournalId { get; set; }
        public long NextUsn { get; set; }
        // Set when a USN batch had nowhere to land, which stops NextUsn from moving again for the
        // lifetime of THIS instance: a stamp that walks past a batch nothing applied would turn one
        // dropped batch into a change nothing can ever replay. Deliberately per-instance rather than
        // keyed by drive letter, so the next rebuild or cold-start catch-up (which installs a fresh
        // metadata) starts unpinned again on its own consistent index/watermark pair.
        public bool JournalWatermarkPinned { get; set; }
        // Missing links hold the checkpoint independently of permanent pins for dropped batches.
        public ParsedUsnRecord[] UnresolvedLinks { get; set; } = [];
        public bool HasUnresolvedLinks => UnresolvedLinks.Length != 0;
        public bool CheckpointBlocked => JournalWatermarkPinned || HasUnresolvedLinks;
        public bool InitialReplayPending { get; set; }
        // False for a mid-walk checkpoint or a scan interrupted before finishing -- see
        // UsnIndexerCacheExtensions.IsDriveIndexComplete, the local-drive counterpart of
        // NetworkIndexer.Configure's own IsComplete-gated cold-start resume.
        public bool IsComplete { get; init; }
    }


    public void SearchStreaming(string query, int limit, Action<SearchResult> onResult, CancellationToken token = default, string? directoryFilter = null, string? fileNameFilter = null, SearchCategoryFilter category = SearchCategoryFilter.All) => SearchCoordinator.SearchStreaming(_recordIndexes, LockObj, query, limit, onResult, token, directoryFilter, fileNameFilter, category);

    public bool EnumerateDirectory(string path, bool recursive, string[]? patterns, int limit, Action<SearchResult> onResult, CancellationToken token = default)
        => SearchCoordinator.EnumerateDirectory(_recordIndexes, LockObj, path, recursive, patterns, limit, onResult, token);

    public void SetDriveStatuses(IEnumerable<DriveIndexStatus> drives)
    {
        lock (LockObj)
        {
            Status.Drives = drives.ToList();
        }
        PublishStatusChanged();
    }

    public void SetDriveState(string drive, string state) => SetDriveState(drive, state, false);

    public void SetDriveState(string drive, string state, bool resetCounts)
    {
        lock (LockObj)
        {
            var item = Status.Drives.FirstOrDefault(d => d.Drive.Equals(drive, StringComparison.OrdinalIgnoreCase));
            if (item == null)
                return;

            item.State = state;
            if (resetCounts)
            {
                item.Files = 0;
                item.Dirs = 0;
            }
        }
        PublishStatusChanged();
    }

    public void UpdateDriveProgress(string drive, int files, int dirs)
    {
        lock (LockObj)
        {
            var item = Status.Drives.FirstOrDefault(d => d.Drive.Equals(drive, StringComparison.OrdinalIgnoreCase));
            if (item == null)
                return;

            item.State = "indexing";
            item.Files = files;
            item.Dirs = dirs;
            if (Status.ActiveDrives.Count == 1 && Status.ActiveDrives.Contains(drive, StringComparer.OrdinalIgnoreCase))
                Status.Progress = Math.Min(95, Status.Progress + 1);
            else
                Status.Progress = Math.Min(99, Math.Max(Status.Progress, 1));
        }
        NotifyProgressChanged();
    }

    // Usn records and changes apply logic is extracted to UsnIndexerExtensions.cs


    public void CompactMemory()
    {
        try
        {
            System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
            GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
            Win32Api.TrimWorkingSet();
        }
        catch { }
    }

    public void ClearCaches() => SearchCoordinator.ClearCaches(_recordIndexes, LockObj);

    // IndexV2's Snapshot has no per-row path memo to clear -- GetFullPath rebuilds a path from cheap
    // mmap reads every call, so there's nothing to reclaim here. Kept as a no-op so callers (a search
    // window closing/hiding, mirroring ShellIconHelper.ClearCache()'s trigger points) don't need to
    // know that.
    public void ClearAllPathCaches()
    {
    }

    public void CompactStatusQueryMemory()
    {
        ClearCaches();
        CompactMemory();
    }

    public void UnloadRuntime()
    {
        lock (LockObj)
        {
            _driveMetadata.Clear();
            foreach (var live in _recordIndexes.Values)
                live.Dispose();
            _recordIndexes.Clear();
            Status.ActiveDrives.Clear();
            Status.TotalFiles = Status.Drives.Sum(d => d.Files);
            Status.TotalDirs = Status.Drives.Sum(d => d.Dirs);
            if (Status.State == "ready")
                Status.State = "idle";
        }
        PublishStatusChanged();
    }

    internal static DriveRuntimeMetadata CreateMetadata(FileRecordStore store) => new DriveRuntimeMetadata
    {
        SourceKind = store.SourceKind,
        IdKind = store.IdKind,
        FileSystemType = store.FileSystemType,
        VolumeSerialNumber = store.VolumeSerialNumber,
        RootId = store.RootId,
        JournalId = store.JournalId,
        NextUsn = store.NextUsn,
        IsComplete = store.IsComplete
    };

    private static UInt128 ToSourceLocalId(UInt128 value) => value;

    // Caller holds _lockObj.
    internal void UpdateTotalsFromRuntime()
    {
        var totals = _recordIndexes.Values.Select(CountsOf).ToList();
        Status.TotalFiles = totals.Sum(t => t.Files);
        Status.TotalDirs = totals.Sum(t => t.Dirs);
    }

    // An index a failed save left unusable (LiveIndex.Compact could not reopen any snapshot) counts as empty
    // until its drive is rebuilt (CompactIdleDeltas) -- a journal drive's stays registered until then. Every
    // totals recompute -- another drive's change, hand-in or USN batch -- used to throw on it.
    internal static (int Files, int Dirs) CountsOf(LiveIndex live)
    {
        try
        {
            return live.GetCounts();
        }
        catch (ObjectDisposedException)
        {
            return (0, 0);
        }
    }

    internal bool ConsumeFailedHandIn(string drive)
    {
        lock (_lockObj)
            return _failedHandIns.Remove(drive);
    }

    internal bool ConsumeLeftUnusable(string drive)
    {
        lock (_lockObj)
            return _leftUnusable.Remove(drive);
    }

    internal bool IsLeftUnusable(string drive)
    {
        lock (_lockObj)
            return _leftUnusable.Contains(drive);
    }

    // markReady:true is the authoritative "this drive is done" signal (OnDriveCompleted just swapped a
    // freshly-built LiveIndex into _recordIndexes[drive], or a cold-load just opened one) -- it always
    // applies. Everywhere else (ApplyUsnRecords/ApplyFolderChange, reacting to a routine journal/folder
    // change), a rebuild already in progress for this SAME drive owns Files/Dirs/State until IT finishes:
    // _recordIndexes[drive] still points at the OLD index for the whole rebuild (BuildDrives only swaps
    // it in at completion), so an ordinary change notification arriving mid-rebuild from that drive's own
    // monitor (still alive throughout, by design -- see DriveMonitorFactory) would otherwise overwrite the
    // in-progress scan's own reported progress with the stale old index's total and flip the row back to
    // "ready" early -- the exact up/down flicker this guard exists to prevent.
    internal void UpdateDriveCounts(string drive, bool markReady = false)
    {
        var item = Status.Drives.FirstOrDefault(d => d.Drive.Equals(drive, StringComparison.OrdinalIgnoreCase));
        if (item == null)
            return;

        if (!markReady && item.State == "indexing")
            return;

        if (_recordIndexes.TryGetValue(drive, out var live))
        {
            var (files, dirs) = CountsOf(live);
            item.Files = files;
            item.Dirs = dirs;
        }
        item.State = "ready";
    }

    public void Dispose()
    {
        this.DisposeAllDriveMonitors();
        DiscardWalkRecorders();
        // Removed under the lock before they are disposed, like every other drop: an idle compaction still in
        // flight (SearchEngine's Timer does not wait for it) enumerates and drops entries under this lock, and
        // takes a registered index that is disposed for one a failed save left unusable.
        List<LiveIndex> indexes;
        lock (_lockObj)
        {
            _driveMetadata.Clear();
            indexes = _recordIndexes.Values.ToList();
            _recordIndexes.Clear();
        }
        foreach (var live in indexes)
            live.Dispose();
    }

    // Outside the lock, like every monitor's Dispose: it waits for a flush already in flight.
    internal void DiscardWalkRecorders()
    {
        List<FolderWalkRecorder> recorders;
        lock (_lockObj)
        {
            recorders = _walkRecorders.Values.ToList();
            _walkRecorders.Clear();
        }
        foreach (var recorder in recorders)
            recorder.Dispose();
    }

    internal void PublishStatusChanged()
    {
        try
        {
            StatusChanged?.Invoke(SnapshotStatus());
        }
        catch
        {
        }
    }

    public void NotifyStatusChanged() => PublishStatusChanged();

    public void NotifyProgressChanged()
    {
        var now = Environment.TickCount64;
        var last = Interlocked.Read(ref _lastProgressPublishTicks);
        if (now - last < 100)
            return;

        Interlocked.Exchange(ref _lastProgressPublishTicks, now);
        PublishStatusChanged();
    }
}
