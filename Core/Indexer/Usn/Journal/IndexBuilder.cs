using System.Diagnostics;
using Lertaro.Core.DriveMonitoring;
using Lertaro.Core.Indexer.NetworkDrive.Walk;

namespace Lertaro.Core.Indexer.Usn.Journal;

internal static class IndexBuilder
{
    public static List<(string Drive, ulong JournalId, long NextUsn)> BuildDrives(
        JournalReader reader,
        IReadOnlyList<string> drives,
        Action<string, string> setDriveState,
        Action<string, int, int> onDriveProgress,
        Func<string, Action<int, int>?, CancellationToken, FileRecordStore?> buildFolderDrive,
        Action<string, FileRecordStore, int, int> onFolderDriveCompleted,
        Action<string, UsnDriveIndexResult, int, int> onDriveCompleted,
        Action<double> onCompleted,
        Func<string, CancellationToken>? getToken = null,
        Action<string>? onDriveCancelled = null,
        Func<string, FileRecordStore?>? getPreviousStore = null,
        Action<string, FileRecordStore, NetworkDriveWalkStats, CancellationToken>? onDriveCheckpoint = null,
        Func<string, CancellationToken, DriveIndexRemovalScope?>? createDriveRemovalScope = null)
    {
        getToken ??= _ => CancellationToken.None;
        getPreviousStore ??= _ => null;
        var stopWatch = Stopwatch.StartNew();

        var indexResults = new (string Drive, UsnDriveIndexResult? Result)[drives.Count];
        var folderResults = new (string Drive, FileRecordStore? Result)[drives.Count];
        var cancelled = new bool[drives.Count];

        Parallel.For(0, drives.Count, i =>
        {
            var drive = drives[i];
            Logger.Log($"[UsnIndexer] Indexing drive {drive} in parallel ({i + 1}/{drives.Count})");
            var parentToken = getToken(drive);
            using var removalScope = createDriveRemovalScope?.Invoke(drive, parentToken);
            var token = removalScope?.Token ?? parentToken;
            try
            {
                var fs = VolumeHelper.GetFileSystemType(drive);
                if (VolumeHelper.IsJournalCapableFileSystem(fs))
                    indexResults[i] = (drive, reader.IndexDrive(drive, getPreviousStore(drive), (files, dirs) => onDriveProgress(drive, files, dirs),
                        onDriveCheckpoint == null ? null : (store, stats) => onDriveCheckpoint(drive, store, stats, token), token));
                else
                    folderResults[i] = (drive, buildFolderDrive(drive, (files, dirs) => onDriveProgress(drive, files, dirs), token));
            }
            catch (Exception ex) when (ex is OperationCanceledException || ex is ObjectDisposedException)
            {
                // Caught HERE, per drive, rather than left to escape the Parallel.For body -- an exception
                // escaping one iteration is not contained to it: .NET stops scheduling further iterations
                // and can abandon others still in flight, then rethrows as an AggregateException from this
                // whole call. A single drive's Stop request must not abort every other drive's own scan.
                //
                // ObjectDisposedException has to join that bucket: a cancel disposes the volume handle
                // through the token registration (see JournalReader.cs), and a SafeHandle cannot abort a
                // synchronous native read already in flight, so the close is deferred and the NEXT P/Invoke
                // on the handle throws ObjectDisposedException rather than returning false. Keyed on this
                // drive's token so any other disposed-handle fault still reports as a failure below.
                cancelled[i] = token.IsCancellationRequested;
            }
        });

        var monitorsToStart = HandInDrives(drives, indexResults, folderResults, cancelled,
            setDriveState, onFolderDriveCompleted, onDriveCompleted, onDriveCancelled);

        stopWatch.Stop();
        onCompleted(stopWatch.Elapsed.TotalSeconds);

        return monitorsToStart;
    }

    // Commits each completed scan independently; a failed drive must not discard later drives' results.
    internal static List<(string Drive, ulong JournalId, long NextUsn)> HandInDrives(
        IReadOnlyList<string> drives,
        (string Drive, UsnDriveIndexResult? Result)[] indexResults,
        (string Drive, FileRecordStore? Result)[] folderResults,
        bool[] cancelled,
        Action<string, string> setDriveState,
        Action<string, FileRecordStore, int, int> onFolderDriveCompleted,
        Action<string, UsnDriveIndexResult, int, int> onDriveCompleted,
        Action<string>? onDriveCancelled)
    {
        var monitorsToStart = new List<(string Drive, ulong JournalId, long NextUsn)>();
        for (var i = 0; i < drives.Count; i++)
        {
            var drive = drives[i];
            var res = indexResults[i].Result;
            if (res != null)
            {
                var data = res;
                Logger.Log($"[UsnIndexer] Drive {drive} indexing completed. Found {data.ItemCount} items.");
                setDriveState(drive, "indexing");

                var progress = (int)(((double)(i + 1) / drives.Count) * 100);
                if (TryHandIn(drive, () => onDriveCompleted(drive, data, progress, i + 1)))
                    monitorsToStart.Add((drive, data.JournalId, data.NextUsn));
            }
            else if (folderResults[i].Result != null)
            {
                var result = folderResults[i].Result!;
                Logger.Log($"[UsnIndexer] Drive {drive} folder scan completed. Found {result.Records.Count} items.");
                setDriveState(drive, "indexing");

                var progress = (int)(((double)(i + 1) / drives.Count) * 100);
                if (TryHandIn(drive, () => onFolderDriveCompleted(drive, result, progress, i + 1)))
                    monitorsToStart.Add((drive, 0, 0));
            }
            else if (cancelled[i])
            {
                Logger.Log($"[UsnIndexer] Drive {drive} indexing cancelled by user request.");
                onDriveCancelled?.Invoke(drive);
            }
            else
            {
                Logger.Log($"[UsnIndexer] Drive {drive} indexing failed.", LogLevel.Error);
            }
        }

        return monitorsToStart;
    }

    // A drive whose hand-in throws (its new index could not be written) is reported as failed, with no
    // monitor, like a scan that failed. Escaping, it stopped every later drive's hand-in as well.
    private static bool TryHandIn(string drive, Action handIn)
    {
        try
        {
            handIn();
            return true;
        }
        catch (Exception ex)
        {
            Logger.Log($"[UsnIndexer] Drive {drive} indexing failed: its new index could not be handed in. {ex.Message}", LogLevel.Error);
            return false;
        }
    }
}
