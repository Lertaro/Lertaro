using Lertaro.Core.Indexer.Usn;

namespace Lertaro.Core.DriveMonitoring;

// Cancels pending drive-maintenance operations.
internal static class SearchEngineDriveMaintenanceCancellationExtensions
{
    // Mirrors NetworkIndexer.CancelDrive for a local drive's own rebuild: the user's Stop, and a removal
    // request (a query-remove, or a volume lock or dismount, whose volume the walk must let go of). True if the
    // drive has a rebuild running or a delayed retry waiting. Neither caller discharges what the drive owes. A
    // waiting retry is the recovery a stopped or lost walk still owes: a cancel during the walk turns it into
    // exactly this retry (see RebuildDrive), so a cancel a moment after the walk ended keeps it too, and it is
    // already "not now". Removal shortens a long wait because it drops the served index. It does not hand
    // the obligation to its own recovery either: that forced
    // rebuild only comes through the registration that heard the request (DriveMonitorFactory), and a status
    // refresh that finds the drive absent, or a walk's hand-over, replaces that registration first. A retry
    // that fires while the volume is still locked or gone fails fast and parks the drive, so the drive's
    // return can cost one extra walk.
    public static bool CancelDriveRebuild(this SearchEngineDriveMaintenance maintenance, string drive, bool removalRequested = false)
    {
        drive = DriveMaintenanceHelper.NormalizeDrive(drive);
        lock (maintenance._pendingDriveRebuilds)
        {
            if (maintenance.PrepareCancellation(drive, removalRequested))
                return true;
            if (!maintenance._activeRebuildCts.TryGetValue(drive, out var cts) || cts is null)
                return false;

            // Cancelled inside the lock it was read under: RebuildDrive's finally removes and disposes
            // that same instance while holding it, so a Stop landing exactly as the rebuild completed used
            // to call Cancel() on a disposed source and throw ObjectDisposedException at the caller. The
            // only things registered on this token are handle.Dispose and a FolderWalkRecorder's Abandon,
            // neither of which comes back here.
            cts.Cancel();
            return true;
        }
    }

    // A forced rebuild now, or after the one already running for this drive -- decided in one critical
    // section (see TryBeginRebuild), so a request racing another queue is never left as a refused duplicate.
    public static void QueueDriveRebuildAfterRemoval(this SearchEngineDriveMaintenance maintenance, string drive) =>
        maintenance.QueueDriveRebuild(DriveMaintenanceHelper.NormalizeDrive(drive), forceRebuild: true,
            followUpIfBusy: true);
}
