using Lertaro.Core.DriveMonitoring;
using Lertaro.Core.IndexV2;

namespace Lertaro.Core.Indexer.Usn;

// Advances the durable USN watermark and persists snapshots during idle maintenance. UsnMonitor advances
// progress; SearchEngine's idle trim saves it. Persisting live progress bounds replay work after restart
// and reduces exposure to journal wrap.
internal static class UsnIndexerDurabilityExtensions
{
    // Pending delta changes required before an idle tick is worth rewriting the whole snapshot for.
    // Self-throttling rather than timed: Compact swaps in a fresh DeltaOverlay, so this gate closes the
    // moment a write succeeds and only reopens once this much NEW churn has accumulated.
    internal const int IdleCompactPendingThreshold = 4096;

    // Records the journal position a successfully applied batch reached, so the next persist can stamp
    // it. Only ever called for a batch ApplyUsnRecords said it applied, and never past a pin, which is
    // what keeps "watermark <= what the snapshot actually contains" true.
    public static void AdvanceJournalWatermark(this UsnIndexer indexer, string drive, ulong journalId, long nextUsn)
    {
        lock (indexer.LockObj)
        {
            if (!indexer._driveMetadata.TryGetValue(drive, out var metadata))
                return;

            if (metadata.JournalWatermarkPinned)
                return;

            if (metadata.JournalId != journalId)
            {
                // The journal was recreated under a still-running monitor. Nothing newer can be
                // replayed from here, so pin at the last position this instance was consistent with.
                metadata.JournalWatermarkPinned = true;
                Logger.Log($"[UsnIndexer] {drive}: journal changed from {metadata.JournalId} to {journalId} mid-session; watermark pinned at {metadata.NextUsn} so the next cold start replays from there.", LogLevel.Warn);
                return;
            }

            if (metadata.HasUnresolvedLinks)
                return;

            metadata.JournalId = journalId;
            metadata.NextUsn = nextUsn;
        }
    }

    // Stops the watermark for a drive's CURRENT metadata instance, called when a batch had nowhere to
    // land. Cold start is the recovery path for a pin (catch-up replays from the persisted stamp), and a
    // rebuild clears it by installing a new instance.
    public static void PinJournalWatermark(this UsnIndexer indexer, string drive)
    {
        lock (indexer.LockObj)
            if (indexer._driveMetadata.TryGetValue(drive, out var metadata))
                metadata.JournalWatermarkPinned = true;
    }

    public static bool IsJournalWatermarkPinned(this UsnIndexer indexer, string drive)
    {
        lock (indexer.LockObj)
            return indexer._driveMetadata.TryGetValue(drive, out var metadata) && metadata.CheckpointBlocked;
    }

    // Caller holds LockObj and has verified that this is still the drive's current LiveIndex/metadata.
    internal static bool PreserveJournalRecoveryStamp(LiveIndex live, UsnIndexer.DriveRuntimeMetadata metadata)
    {
        if (!VolumeHelper.IsJournalCapableFileSystem(metadata.FileSystemType))
            return false;
        CompactionStamp? recovery;
        try { recovery = live.RecoveryStamp; }
        catch (ObjectDisposedException) { return false; }
        if (recovery is not { } stamp) return false;
        var nextUsn = stamp.NextUsn!.Value;
        if (metadata.CheckpointBlocked && metadata.JournalId == stamp.JournalId)
            nextUsn = Math.Min(nextUsn, metadata.NextUsn);
        metadata.JournalId = stamp.JournalId!.Value;
        metadata.NextUsn = nextUsn;
        metadata.JournalWatermarkPinned = true;
        return true;
    }

    // Folds each drive's accumulated delta into its cache file, stamped with the live watermark (journal
    // drives) or the metadata it was built with (FAT32/exFAT drives, whose only in-session persist this is).
    // Returns how many drives were written. Cheap to call often: drives below IdleCompactPendingThreshold
    // are skipped outright and Compact's own force:false path skips one whose delta emptied meanwhile.
    // `onReindexRequired` is the plain per-drive rebuild request: a lost journal delta requests catch-up,
    // a FAT32/exFAT drive whose write failed a re-walk, and any drive whose index was left unusable a rebuild.
    public static int CompactIdleDeltas(this UsnIndexer indexer, string cacheDir, Action<string>? onReindexRequired)
    {
        var targets = new List<(string Drive, LiveIndex Live, CompactionStamp Stamp)>();
        var toDrop = new List<(string Drive, DriveMonitorRegistration? Watcher)>();
        var toCatchUp = new List<string>();
        lock (indexer.LockObj)
        {
            foreach (var (drive, live) in indexer._recordIndexes)
            {
                if (!indexer._driveMetadata.TryGetValue(drive, out var metadata))
                    continue;

                // A folder (FAT32/exFAT) drive mid-rebuild: this LiveIndex is about to be replaced
                // wholesale and the rebuild's own SnapshotWriter.Write owns the cache path, so writing it
                // here would only race that. Its stamp is just the metadata it was built with -- there
                // is no live journal position to advance.
                var journal = VolumeHelper.IsJournalCapableFileSystem(metadata.FileSystemType);
                if (!journal &&
                    indexer.Status.Drives.Any(d => d.Drive.Equals(drive, StringComparison.OrdinalIgnoreCase) && d.State == "indexing"))
                    continue;

                // Runs on SearchEngine's idle Timer, where an escaping exception ends the process. Every swap and
                // drop removes an index from _recordIndexes before disposing it, or disposes it within the same
                // critical section on this lock (so does UsnIndexer.Dispose). So one still registered that throws
                // here was left unusable by a failed save: another pass's Compact, the catch-up save
                // (IndexCacheManager.SaveDrivesToCache) or the alias reconciler. It serves nothing, and is
                // recovered like the one below, unless whoever found it first already asked (ClaimRecoveryReport).
                int pending;
                try
                {
                    pending = live.PendingChangeCount;
                }
                catch (ObjectDisposedException)
                {
                    if (onReindexRequired is null)
                    {
                        // Keep it discoverable and unclaimed until a pass can actually request recovery.
                        PreserveJournalRecoveryStamp(live, metadata);
                        continue;
                    }
                    if (!live.ClaimRecoveryReport())
                        continue;
                    if (journal && PreserveJournalRecoveryStamp(live, metadata))
                        toCatchUp.Add(drive);
                    else
                        toDrop.Add((drive, journal ? WatcherOf(indexer, drive) : null));
                    continue;
                }
                if (pending < IdleCompactPendingThreshold)
                    continue;

                // A replay owns its drive until it finishes: Compact holds the LiveIndex write lock
                // across the merge and the whole snapshot rewrite, and taking it in the middle of a
                // catch-up drain stalls exactly the replay that is trying to catch up before the journal
                // moves on. The watermark stays where it is, so the next tick after the drain persists
                // the same changes -- nothing is lost by waiting.
                if (indexer.IsReplayInProgress(drive))
                    continue;

                // Stamp read BEFORE Compact, never after: a batch landing in between can only make the
                // persisted content NEWER than the stamp, so the next cold start replays a few records
                // that were already applied (harmless, and RemoveLink reports them). The opposite order
                // could persist a stamp ahead of content, which is the permanent hole this pins against.
                targets.Add((drive, live, new CompactionStamp(metadata.JournalId, metadata.NextUsn)));
            }
            foreach (var drive in toCatchUp)
                indexer._leftUnusable.Add(drive);
            foreach (var (drive, _) in toDrop)
            {
                indexer.DropDriveFromRuntime(drive);
                indexer._leftUnusable.Add(drive);
            }
        }
        // Outside the lock, like the requests below: they can start a rebuild.
        foreach (var drive in toCatchUp)
        {
            Logger.Log($"[UsnIndexer] {drive}: its index was left unusable by a failed save; watermark pinned and catch-up requested.", LogLevel.Error);
            onReindexRequired?.Invoke(drive);
        }
        foreach (var (drive, watcher) in toDrop)
            RecoverDropped(indexer, drive, watcher, onReindexRequired, "its index was left unusable by a failed save");

        var written = 0;
        foreach (var (drive, live, stamp) in targets)
        {
            try
            {
                // Outside LockObj on purpose: this holds the LiveIndex write lock across a full merge and
                // a multi-hundred-MB rewrite, which no search should queue behind while the indexer is
                // otherwise idle. Compact's own force:false gate re-checks the delta under that lock.
                if (live.Compact(LocalDriveCacheLocator.GetCachePath(cacheDir, drive), stamp))
                    written++;
            }
            catch (Exception ex)
            {
                bool replaced, journal, unusable, recoverJournal, reported;
                DriveMonitorRegistration? watcher = null;
                lock (indexer.LockObj)
                {
                    replaced = !indexer._recordIndexes.TryGetValue(drive, out var current) || !ReferenceEquals(current, live);
                    journal = indexer._driveMetadata.TryGetValue(drive, out var metadata) &&
                        VolumeHelper.IsJournalCapableFileSystem(metadata.FileSystemType);
                    // A journal drive keeps its index, reopened or unusable: the watermark is pinned to the last
                    // snapshot's position (the recovery stamp Compact recorded) and the drive catches up from
                    // there. Its monitor keeps running on it: a batch the unusable index refuses fails and is retried,
                    // never skipped. The monitor logs, waits 2 s and re-reads the same batch until the drive's
                    // recovery starts; each successful read resets its error count, so it never gives up on its own.
                    // Dropping it instead left that monitor moving past batches with no index to land in.
                    recoverJournal = !replaced && metadata != null && PreserveJournalRecoveryStamp(live, metadata);
                    // A failed write that could not reopen any snapshot either leaves the LiveIndex unusable,
                    // and Compact says so with an ObjectDisposedException wrapping the write's failure. One
                    // without an inner exception comes from an index something else left unusable meanwhile
                    // (another pass, the catch-up save). Only the first to find it asks (ClaimRecoveryReport).
                    // Any other drive's unusable index is dropped, under the lock that just found it current, so
                    // a rebuild swapping a new index in cannot land between the check and the drop.
                    var leftUnusable = !replaced && ex is ObjectDisposedException;
                    // Pinning above is still required, but a missing callback cannot consume the one report
                    // or drop the only runtime entry through which a later pass can discover this failure.
                    if (leftUnusable && onReindexRequired is null)
                        continue;
                    reported = !leftUnusable || live.ClaimRecoveryReport();
                    unusable = leftUnusable && !recoverJournal && reported;
                    if (unusable)
                    {
                        if (journal)
                            watcher = WatcherOf(indexer, drive);
                        indexer.DropDriveFromRuntime(drive);
                    }
                    if (leftUnusable && reported)
                        indexer._leftUnusable.Add(drive);
                }
                if (recoverJournal)
                {
                    if (reported)
                    {
                        Logger.Log($"[UsnIndexer] {drive}: index save lost journal changes; watermark pinned and catch-up requested. {ex.Message}", LogLevel.Error);
                        onReindexRequired?.Invoke(drive);
                    }
                    continue;
                }
                // A rebuild swapped this drive's LiveIndex out mid-write: its own SnapshotWriter.Write owns the
                // cache path now, so there is nothing left for this persist to say. Nor is there for an unusable
                // index another reader already asked for.
                if ((ex is ObjectDisposedException && replaced) || !reported)
                    continue;
                if (unusable)
                {
                    RecoverDropped(indexer, drive, watcher, onReindexRequired, $"idle compaction left the index unusable ({ex.Message})");
                    continue;
                }
                // Any other failure leaves the index serving: the snapshot on disk was reopened (without the
                // changes since the last write), the merge failed before anything was touched, or only the open
                // of a fresh file failed. A FAT32/exFAT drive has no journal to find what the reopen dropped, so
                // it is re-walked from the index it serves, in all three cases since they cannot be told apart
                // here without racing live changes; the walk's hand-in keeps serving that snapshot if its own
                // write fails too (OnDriveCompleted). It goes through RequestFolderReindex, so a walk already
                // recording the drive covers it. A journal drive whose snapshot reopened was handled above; one
                // whose merge failed before anything was touched has no recovery stamp and lost nothing.
                if (replaced || journal)
                {
                    Logger.Log($"[UsnIndexer] {drive}: idle compaction failed: {ex.Message}", LogLevel.Error);
                    continue;
                }
                Logger.Log($"[UsnIndexer] {drive}: idle compaction failed and may have dropped the changes since the last write; re-walking the drive. {ex.Message}", LogLevel.Error);
                indexer.RequestFolderReindex(drive, onReindexRequired);
            }
        }

        return written;
    }

    // Caller holds LockObj. A journal drive's live watcher, captured under the lock that drops its index, so a
    // rebuild that installs a new monitor afterwards is never the one stopped.
    private static DriveMonitorRegistration? WatcherOf(UsnIndexer indexer, string drive) =>
        indexer._driveMonitors.TryGetValue(drive, out var monitor) ? monitor as DriveMonitorRegistration : null;

    // A dropped index serves nothing until its drive is rebuilt. A journal drive's watcher (only its watcher:
    // the device notification stays, as in DriveRecovery.RestoreOrRebuild) is stopped first. Left running with
    // no index to land in, it moved past the batches it read, and the restore's catch-up then stamped over
    // them; the catch-up from the cache file's own stamp replays them instead.
    private static void RecoverDropped(UsnIndexer indexer, string drive, DriveMonitorRegistration? watcher,
        Action<string>? onReindexRequired, string why)
    {
        Logger.Log($"[UsnIndexer] {drive}: {why}; dropped it and rebuilding the drive.", LogLevel.Error);
        watcher?.DisposeMonitor();
        indexer.RequestFolderReindex(drive, onReindexRequired);
    }
}
