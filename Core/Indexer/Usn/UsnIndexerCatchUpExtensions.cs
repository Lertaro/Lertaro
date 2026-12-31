using Lertaro.Core.DriveMonitoring;

namespace Lertaro.Core.Indexer.Usn;

// Applies USN journal catch-up policy separately from live record updates.
public static class UsnIndexerCatchUpExtensions
{
    public static long CatchUpDrive(this UsnIndexer indexer, string drive, ulong journalId, long startUsn, CancellationToken token = default)
    {
        indexer.BeginReplay(drive);
        try
        {
            return indexer.CatchUpDriveCore(drive, journalId, startUsn, token);
        }
        finally
        {
            indexer.EndReplay(drive);
        }
    }

    private static long CatchUpDriveCore(this UsnIndexer indexer, string drive, ulong journalId, long startUsn, CancellationToken token)
    {
        var changes = new List<ParsedUsnRecord>();
        var limitReached = false;
        var nextUsn = indexer._reader.CatchUpDrive(drive, journalId, startUsn, record =>
        {
            if (!UsnCatchUpPolicy.CanAccept(changes.Count))
            {
                limitReached = true;
                return false;
            }

            changes.Add(record);
            return true;
        }, token);
        if (limitReached)
        {
            Logger.Log($"[UsnIndexer] Catch-up for drive {drive} exceeded {UsnCatchUpPolicy.MaxRecords} records; requiring a full re-index.", LogLevel.Warn);
            return -1;
        }

        return indexer.ApplyReplayBatch(drive, changes, nextUsn);
    }

    internal static long ApplyReplayBatch(this UsnIndexer indexer, string drive, IReadOnlyList<ParsedUsnRecord> changes, long nextUsn)
    {
        if (nextUsn < 0 || (changes.Count > 0 && !indexer.ApplyUsnRecords(drive, changes, UsnApplyOrigin.Replay)))
            return nextUsn;

        var notify = changes.Count > 0;
        lock (indexer.LockObj)
        {
            if (indexer._driveMetadata.TryGetValue(drive, out var metadata) && metadata.InitialReplayPending)
            {
                metadata.InitialReplayPending = false;
                notify = true;
            }
        }

        // Even an empty replay can make a cached allocation total definitive.
        if (notify)
        {
            indexer.RaiseDirectoriesChanged(drive, null);
            SearchCoordinator.ClearCaches();
        }

        // The live monitor starts after the changes just applied. Cache writes separately
        // respect the pinned checkpoint so unresolved metadata can be retried after restart.
        return nextUsn;
    }

    // A catch-up is the one moment the index is applying a large backlog of records it did not see
    // arrive, so it owns the drive for the duration: idle compaction reads the flag below to stay out of
    // the way rather than taking the LiveIndex write lock across a full snapshot rewrite mid-drain.
    internal static void BeginReplay(this UsnIndexer indexer, string drive)
    {
        lock (indexer.LockObj)
            indexer._replayingDrives.Add(drive);
    }

    internal static void EndReplay(this UsnIndexer indexer, string drive)
    {
        lock (indexer.LockObj)
            indexer._replayingDrives.Remove(drive);
    }

    internal static bool IsReplayInProgress(this UsnIndexer indexer, string drive)
    {
        lock (indexer.LockObj)
            return indexer._replayingDrives.Contains(drive);
    }
}
