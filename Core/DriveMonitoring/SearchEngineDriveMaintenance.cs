using Lertaro.Core.Indexer.Usn;
using Lertaro.Core.IndexV2.Persistence;
namespace Lertaro.Core.DriveMonitoring;

internal sealed class SearchEngineDriveMaintenance
{
    private static readonly string IndexCacheDir = LocalDriveCacheLocator.DefaultCacheDir;
    private readonly UsnIndexer _indexer;
    private readonly Func<MachineSettings> _settings;
    private readonly Func<CancellationToken> _token;
    private readonly Func<bool> _isRebuilding;
    private readonly Action _onActivityCompleted;
    private readonly TimeProvider _time;
    private readonly Action<Action> _runWork;
    internal readonly HashSet<string> _pendingDriveRebuilds = new(StringComparer.OrdinalIgnoreCase);
    // One CancellationTokenSource per in-flight rebuild -- guarded by the same lock as
    // _pendingDriveRebuilds since a CTS should exist for exactly the lifetime a drive is in that set.
    // Lets CancelDriveRebuild (SearchEngineDriveMaintenanceCancellationExtensions.cs) stop a single
    // drive's own rebuild without touching the app-wide lifetime token (_token()) every other drive's
    // monitor also derives from. internal rather than private so that extension method can reach it.
    internal readonly Dictionary<string, CancellationTokenSource> _activeRebuildCts = new(StringComparer.OrdinalIgnoreCase);
    // Drives owed a forced rebuild once their running one ends. Two requests land here: a failed removal's
    // recovery, and a rebuild asked for while the drive was unplugged, which is replayed on its return.
    private readonly HashSet<string> _rebuildAfterRemoval = new(StringComparer.OrdinalIgnoreCase);
    // Drives asked to re-index while their own rebuild was still running -- see QueueDriveRebuild(string) --
    // each with the lifetime token the latest such request was raised under, and whether any of them came for
    // an index left unusable (TryBeginRebuild's `serving`), recorded under the same lock the rebuild's end
    // decides under. A cancellation of that rebuild does not discard them (see RebuildDrive), unless that token was
    // cancelled: a full rebuild started after the request, and it walks the drive after the loss.
    private readonly Dictionary<string, (CancellationToken RaisedUnder, bool Unusable)> _rebuildAgain = new(StringComparer.OrdinalIgnoreCase);
    // Each running rebuild's lifetime token at its start, and whether it is itself the recovery of a loss:
    // every rebuild a monitor or recovery asked for (a monitor's request, a failed removal's forced one, a
    // re-insertion replay), and a manual rebuild or a status refresh's restore too if it superseded a waiting
    // retry. That request was used up when the walk started, so if the walk is cancelled (a Stop, a removal
    // request) before it hands over, the loss is owed again (see RebuildDrive). A status refresh's restore
    // that supersedes no retry (a first index, a re-selected or "pending" drive, a drive back from a removal
    // with nothing owed) recovers no loss, so a Stop of it sticks, like one of a manual rebuild (a journal
    // drive still serving a complete index owes the catch-up that gives it back its watcher, see RebuildDrive;
    // a removal request drops the index and owes none). Guarded by the
    // _pendingDriveRebuilds lock, with the same lifetime as an entry there.
    private readonly Dictionary<string, (CancellationToken Lifetime, bool Recovering, bool Removing)> _started = new(StringComparer.OrdinalIgnoreCase);
    // A drive keeps asking when it loses changes faster than it can be walked: a FAT32/exFAT card filled by
    // a copy or a camera, whose watchers overflow (the walk's own recording, or the live monitor right after
    // each hand-over), or a journal drive whose monitor keeps failing. Walking it again at once would only
    // collect the next loss, so each such walk waits instead. The first wait is 30 s, long enough for a
    // typical burst of writes to settle. Each wait after that doubles while the drive keeps asking -- during
    // a walk, or within the last wait after one ends -- so the walk rate drops geometrically. A drive that
    // stays quiet for that long starts over from an immediate walk. Every request still ends in a walk.
    // A loss owed by a walk that was stopped (a Stop, a removal request) waits the longest, MaxRetryDelay,
    // while the drive still serves a usable index: a Stop means "not now", and a walk back 30 s later is one
    // the user has to stop again. A drive left serving nothing (a removal request drops its index, a failed
    // save left it unusable) keeps the usual wait. The long wait itself is not recorded as a back-off step:
    // the walk after it moves one step up, as after any retry (a Stop re-owes the loss as if the drive had
    // asked again), not to the 10-min maximum.
    // ponytail: the cap leaves a drive that never goes quiet with one whole-volume walk every 10 min,
    // indefinitely. Upgrade path: a per-directory re-scan of what the lost events touched (IDX-01), so the
    // recovery is never a whole-volume walk.
    private static readonly TimeSpan FirstRetryDelay = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan MaxRetryDelay = TimeSpan.FromMinutes(10);
    // The one delayed retry each drive is waiting on, and the back-off step it stands for: its own wait, except
    // for a stopped walk's retry, which waits 10 min while the drive still serves a usable index (see
    // FirstRetryDelay). Guarded by the
    // _pendingDriveRebuilds lock. A drive is never both here and pending: any rebuild that starts
    // supersedes its wait (see TryBeginRebuild). A monitor's or recovery's request that arrives during the
    // wait collapses into it. A Stop keeps it; removal can shorten its grace period (CancelDriveRebuild).
    // It is cancelled by
    // the drive being removed from configuration (RefreshDrivesInStatus). The
    // lifetime token it is linked to also cancels it (a full rebuild, or Dispose); a follow-up raised before a
    // full rebuild began never becomes one (see _rebuildAgain). If the drive was deselected without that
    // refresh, the retry finds it deselected when it fires and does nothing.
    private readonly Dictionary<string, (CancellationTokenSource Retry, TimeSpan Step, DateTimeOffset Due)> _delayedRebuilds = new(StringComparer.OrdinalIgnoreCase);
    // When each drive's last rebuild chain ended, as the end of the wait a request arriving before then still
    // gets (see TryBeginRebuild), and that wait. Guarded by the _pendingDriveRebuilds lock.
    private readonly Dictionary<string, (DateTimeOffset Until, TimeSpan Delay, CancellationToken EndedUnder)> _quietUntil = new(StringComparer.OrdinalIgnoreCase);
    public bool HasPendingRebuilds { get { lock (_pendingDriveRebuilds) return _pendingDriveRebuilds.Count > 0; } }

    // False only for a mounted drive whose volume is not selected. An unmounted drive cannot name its volume,
    // so it counts as selected: its rebuild fails fast and parks it for re-insertion. Queries the volume, so
    // callers keep it out of the _pendingDriveRebuilds lock.
    private bool IsSelected(string drive) =>
        VolumeHelper.GetVolumeId(drive) is not { } volumeId || _settings().IsLocalDriveEnabled(volumeId);

    // `time` is the clock the delayed retries wait on. `runWork` runs a rebuild's work off the caller's thread.
    // SearchEngine passes TimeProvider.System and Task.Run.
    public SearchEngineDriveMaintenance(
        UsnIndexer indexer,
        Func<MachineSettings> settings,
        Func<CancellationToken> token,
        Func<bool> isRebuilding,
        Action onActivityCompleted,
        TimeProvider time,
        Action<Action> runWork)
    {
        _indexer = indexer;
        _settings = settings;
        _token = token;
        _isRebuilding = isRebuilding;
        _onActivityCompleted = onActivityCompleted;
        _time = time;
        _runWork = runWork;
    }
    public void RefreshDrivesInStatus()
    {
        try
        {
            var detected = VolumeHelper.DetectIndexableLocalDrives();
            var detectedSet = new HashSet<string>(detected, StringComparer.OrdinalIgnoreCase);
            var cachedEntries = LocalDriveCacheLocator.ListCachedDrives(IndexCacheDir);
            var cachedPaths = cachedEntries.ToDictionary(e => e.Drive, e => e.Path, StringComparer.OrdinalIgnoreCase);
            var visible = detected.Concat(cachedEntries.Select(e => e.Drive)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(d => d).ToList();
            var settings = _settings();
            var supported = detected.Where(d => settings.IsLocalDriveEnabled(VolumeHelper.GetVolumeId(d))).ToList();
            var enabled = new HashSet<string>(supported, StringComparer.OrdinalIgnoreCase);
            var disabled = visible.Where(d => !enabled.Contains(d)).ToList();
            var drivesToBuild = new List<string>();
            lock (_indexer.LockObj)
            {
                var current = _indexer.Status.Drives.ToDictionary(d => d.Drive, StringComparer.OrdinalIgnoreCase);
                var next = new List<UsnIndexer.DriveIndexStatus>();
                foreach (var drive in visible)
                    next.Add(DriveMaintenanceHelper.UpdateStatus(drive, detectedSet.Contains(drive), enabled.Contains(drive), IndexCacheDir, current, drivesToBuild, cachedPaths));
                _indexer.Status.Drives = next;
            }
            foreach (var drive in disabled)
            {
                _indexer.RemoveDriveMonitor(drive);
                _indexer.DropDriveFromRuntime(drive);
                // A mounted drive listed here was removed from configuration, so its waiting retry has nothing
                // left to recover. If it is selected again, UpdateStatus sees the disabled->enabled edge
                // (ShouldRestoreAfterEnable) and queues the restore itself. An unmounted drive keeps its retry:
                // that rebuild fails fast and parks the drive with a re-insertion waiter (SettleFailedBuild).
                if (detectedSet.Contains(drive))
                    CancelDelayedRebuild(drive);
            }
            // Not forced: QueueDriveRebuild restores from the cache and catches up through the USN
            // journal, and only falls back to a full $MFT scan when that cache cannot be used. Forcing
            // here turned every status poll that still saw "pending" into another whole-volume scan.
            foreach (var drive in drivesToBuild)
                QueueDriveRebuild(drive, forceRebuild: false);
        }
        catch (Exception ex)
        {
            Logger.Log($"[SearchEngine] Failed to refresh drive statuses: {ex.Message}", LogLevel.Error);
        }
    }
    public UsnIndexer.IndexerStatus BuildStatusSnapshot()
    {
        RefreshDrivesInStatus();
        // Under LockObj like every other Status mutation (UpdateMaintenanceBusyState, PopulateCountsFromCache,
        // the initializer): SnapshotStatus() deep-copies under that same lock, and an unlocked write here let a
        // concurrent snapshot observe a half-updated status.
        lock (_indexer.LockObj)
            _indexer.Status.IsMaintenanceBusy = _isRebuilding() || HasPendingRebuilds;
        PopulateCountsFromCache();
        // Return a locked, deep-copied snapshot (UsnIndexer.SnapshotStatus), not the live, mutable Status
        // object. PipeResponseBinarySerializer.WriteStatusAsync reads every drive's Files/Dirs/State
        // TWICE (once to size the buffer, once to write it) with no lock held; a concurrent
        // UpdateDriveProgress call from a scanner thread (running under LockObj) mutating the same
        // objects between those two passes produced a torn, internally-inconsistent snapshot -- visible
        // in the UI as the item count flickering up and down during a rebuild instead of only increasing.
        return _indexer.SnapshotStatus();
    }
    public bool RebuildDriveIndex(string drive) => RebuildDriveIndex(drive, followUpIfBusy: false);

    // `followUpIfBusy` (see QueueDriveRebuild): false for a client's request, whose false goes back to the
    // client. True for a re-insertion waiter replaying the request. Nobody would retry that request if it were
    // refused, and the restore that the volume's arrival may already have started is not the forced rebuild
    // that was asked for.
    internal bool RebuildDriveIndex(string drive, bool followUpIfBusy)
    {
        drive = DriveMaintenanceHelper.NormalizeDrive(drive);
        if (drive.Length == 0)
            return false;
        var driveId = VolumeHelper.GetVolumeId(drive);
        if (driveId == null)
            // An unmounted volume cannot answer for its own volume id (GetVolumeInformationW needs the
            // mount), so the enabled check below is impossible here. Refusing on that floor is exactly what
            // made a rebuild clicked while the disk was unplugged never happen after it went back in: the
            // request was recorded nowhere. Take it, park the stale cache, and rebuild on re-insertion.
            return DriveArrivalRecovery.ArmRebuildForReinsertion(_indexer, IndexCacheDir, drive, _token(),
                name => RebuildDriveIndex(name, followUpIfBusy: true));
        if (!_settings().IsLocalDriveEnabled(driveId))
        {
            // The App discards a false reply without saying anything, so this is the only trace a rebuild
            // click that did nothing leaves -- and "the volume id changed" is the one reason a user cannot
            // fix by re-clicking.
            Logger.Log($"[SearchEngine] Ignored rebuild request for drive {drive}: its volume is not among the indexed drives.", LogLevel.Warn);
            return false;
        }
        return QueueDriveRebuild(drive, forceRebuild: true, followUpIfBusy: followUpIfBusy);
    }
    public bool DeleteDriveIndex(string drive)
    {
        drive = DriveMaintenanceHelper.NormalizeDrive(drive);
        if (drive.Length == 0)
            return false;
        LocalDriveCacheLocator.Delete(IndexCacheDir, drive);
        _indexer.DropDriveFromRuntime(drive);
        var detected = VolumeHelper.DetectIndexableLocalDrives();
        var detectedSet = new HashSet<string>(detected, StringComparer.OrdinalIgnoreCase);
        var isPresent = detectedSet.Contains(drive);
        var isEnabled = isPresent && _settings().IsLocalDriveEnabled(VolumeHelper.GetVolumeId(drive));
        lock (_indexer.LockObj)
        {
            var status = _indexer.Status.Drives.FirstOrDefault(d => d.Drive.Equals(drive, StringComparison.OrdinalIgnoreCase));
            if (status != null)
            {
                status.Enabled = isEnabled;
                status.Kind = isPresent ? VolumeHelper.GetDisplayFileSystemType(drive) : "-";
                status.State = isPresent ? (isEnabled ? "ready" : "disabled") : "unavailable";
                status.Files = 0;
                status.Dirs = 0;
            }
        }
        Logger.Log($"[SearchEngine] Deleted cached index for drive {drive} by client request.");
        _indexer.RaiseDirectoriesChanged(drive, null);
        return true;
    }
    // The re-index callback every monitor and recovery path is handed. A request for a drive whose own
    // rebuild is still running -- the missed-folder-change follow-up that rebuild raises at its end, or its
    // old monitor giving up mid-walk -- used to be refused below as a duplicate and lost. It now runs after
    // that rebuild instead (see RebuildDrive), like QueueDriveRebuildAfterRemoval: at once the first time, and
    // after a growing delay when the drive keeps asking during each follow-up.
    public void QueueDriveRebuild(string drive) => QueueDriveRebuild(drive, forceRebuild: false, followUpIfBusy: true);

    // `followUpIfBusy`: a request for a drive whose rebuild is already running is recorded to run after it, as
    // a forced follow-up (_rebuildAfterRemoval) or a plain one (_rebuildAgain). False refuses the request
    // instead, for the two callers that do not need a follow-up: a manual rebuild, whose false goes back to
    // the client, and a status poll asking to build a "pending" drive, which the running rebuild is already
    // building.
    internal bool QueueDriveRebuild(string drive, bool forceRebuild, bool followUpIfBusy = false)
    {
        // Read before the lock, since it takes UsnIndexer.LockObj; only a plain follow-up request needs it. Only
        // read: the rebuild that starts consumes it (RebuildDrive), so a request parked behind a running rebuild,
        // or refused, leaves it for the rebuild that does.
        var serving = forceRebuild || !followUpIfBusy || !_indexer.IsLeftUnusable(drive);
        CancellationTokenSource? cts;
        lock (_pendingDriveRebuilds)
            cts = TryBeginRebuild(drive, forceRebuild, followUpIfBusy, serving);
        if (cts == null)
            return false;
        StartRebuild(drive, forceRebuild, cts, followUpDelay: null);
        return true;
    }

    // The whole decision (refuse, record a follow-up, collapse into a waiting retry, or take the drive) runs
    // inside the critical section the caller holds on _pendingDriveRebuilds. When the "is it pending" check
    // and the Add ran under two separate acquisitions, a request that lost the race between them fell into
    // the duplicate branch and was neither run nor recorded. Only StartRebuild, which runs outside the lock,
    // publishes state and starts the work.
    // `serving`: false for a drive whose index the idle compactor or the catch-up save just found unusable.
    // It serves nothing, so it is not made to wait out a backoff meant for a drive that keeps losing changes
    // while it serves: it is walked now, superseding a waiting retry.
    private CancellationTokenSource? TryBeginRebuild(string drive, bool forceRebuild, bool followUpIfBusy, bool serving = true)
    {
        if (_isRebuilding())
        {
            // Dropped on purpose, not parked: the startup initializer owns its own deferred set for
            // the requests it makes, and the startup indexes every selected drive it detected (a journal drive by a
            // catch-up from its cache). Parking here as well duplicated the whole
            // startup build -- one flush of five parked drives re-ran every $MFT scan after the
            // initial build had just finished.
            Logger.Log($"[SearchEngine] Ignored rebuild request for drive {drive}: a full rebuild is running.", LogLevel.Debug);
            return null;
        }
        if (_pendingDriveRebuilds.Contains(drive))
        {
            if (!followUpIfBusy)
                Logger.Log($"[SearchEngine] Ignored duplicate rebuild request for drive {drive}.");
            else if (forceRebuild)
                _rebuildAfterRemoval.Add(drive);
            else
                _rebuildAgain[drive] = (_token(), !serving || (_rebuildAgain.TryGetValue(drive, out var earlier) && earlier.Unusable));
            return null;
        }
        // A monitor's or recovery's plain request while a retry waits joins it: the walk that retry runs
        // starts after this request, so it observes whatever this request was about. A forced one (a manual
        // rebuild, a removal that failed) asks for more than that walk, so it runs now and the retry it
        // supersedes is cancelled. So does a status refresh's restore, which comes for a drive just
        // re-selected (whose index the deselection dropped) or still "pending". That drive needs its walk now.
        if (!forceRebuild && followUpIfBusy && serving && _delayedRebuilds.TryGetValue(drive, out var waiting) && !waiting.Retry.IsCancellationRequested)
            return null;
        // A monitor's or recovery's plain request soon after the drive's last rebuild ended (within that
        // rebuild's wait) is the drive asking again, as if it had asked during the walk: it waits, and the wait
        // keeps doubling. Without this, a FAT32/exFAT drive whose live monitor overflows right after every
        // hand-over -- the walk's own recording absorbs what happens during the walk -- restarted an immediate
        // whole-drive walk every time. A full rebuild since then walked the drive afresh, so its wait is gone.
        if (_quietUntil.Remove(drive, out var quiet) && !forceRebuild && followUpIfBusy && serving &&
            !quiet.EndedUnder.IsCancellationRequested && _time.GetUtcNow() < quiet.Until)
        {
            ScheduleDelayedRebuild(drive, quiet.Delay);
            return null;
        }
        var superseded = CancelDelayedRebuild(drive);
        var lifetime = _token();
        _started[drive] = (lifetime, followUpIfBusy || superseded, false);
        _pendingDriveRebuilds.Add(drive);
        var cts = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
        _activeRebuildCts[drive] = cts;
        return cts;
    }

    internal bool HasDelayedRebuild(string drive)
    {
        lock (_pendingDriveRebuilds)
            return _delayedRebuilds.ContainsKey(drive);
    }

    // Caller holds _pendingDriveRebuilds. Removal will drop the index after cancelling the scan, so record
    // that intent before the scan can settle. A waiting recovery loses the long, serving-index grace period;
    // repeated requests never postpone its existing deadline or advance its back-off step.
    internal bool PrepareCancellation(string drive, bool removalRequested)
    {
        if (removalRequested && _started.TryGetValue(drive, out var started))
            _started[drive] = (started.Lifetime, started.Recovering, true);
        if (!_delayedRebuilds.TryGetValue(drive, out var waiting))
            return false;
        if (removalRequested && !waiting.Retry.IsCancellationRequested &&
            _time.GetUtcNow() + waiting.Step < waiting.Due)
        {
            CancelDelayedRebuild(drive);
            ScheduleDelayedRebuild(drive, waiting.Step);
        }
        return true;
    }

    // Removes and cancels the drive's waiting retry; false when there is none. Cancel only: the retry's own
    // continuation (RunDelayedRebuild) disposes it, after it finds the entry gone.
    internal bool CancelDelayedRebuild(string drive)
    {
        lock (_pendingDriveRebuilds)
        {
            if (!_delayedRebuilds.Remove(drive, out var waiting))
                return false;
            waiting.Retry.Cancel();
            return true;
        }
    }

    // The caller holds _pendingDriveRebuilds, and the drive is neither pending nor waiting.
    // `step`: the back-off step the retry stands for, which its walk's follow-up doubles. Defaults to `delay`.
    private void ScheduleDelayedRebuild(string drive, TimeSpan delay, TimeSpan? step = null)
    {
        Logger.Log($"[SearchEngine] Drive {drive} still owes a re-index (it asked again soon after its last rebuild, or that rebuild was stopped); retrying in {delay.TotalSeconds:0} s.", LogLevel.Warn);
        var retry = CancellationTokenSource.CreateLinkedTokenSource(_token());
        _delayedRebuilds[drive] = (retry, step ?? delay, _time.GetUtcNow() + delay);
        // Not ExecuteSynchronously, so a Cancel() made under the lock never runs this continuation inline.
        _ = Task.Delay(delay, _time, retry.Token).ContinueWith(_ => RunDelayedRebuild(drive, retry), TaskScheduler.Default);
    }

    // The waiting retry's continuation: it runs when the delay elapses or when the retry is cancelled.
    private void RunDelayedRebuild(string drive, CancellationTokenSource retry)
    {
        CancellationTokenSource? cts = null;
        var delay = TimeSpan.Zero;
        // Deselected after the retry was scheduled, and no status refresh has cancelled it yet: re-selecting
        // the drive restores it (ShouldRestoreAfterEnable), so there is nothing left for this retry to do.
        var selected = !retry.IsCancellationRequested && IsSelected(drive);
        lock (_pendingDriveRebuilds)
        {
            // Not ours any more: whoever removed the entry also cancelled it. That is the drive being
            // deselected, or a rebuild that has started and supersedes the retry.
            if (_delayedRebuilds.TryGetValue(drive, out var waiting) && ReferenceEquals(waiting.Retry, retry))
            {
                _delayedRebuilds.Remove(drive);
                delay = waiting.Step;
                // If the retry is cancelled while still ours, the lifetime token did it: either a full rebuild
                // covers the drive, or the engine is shutting down.
                if (selected)
                    cts = TryBeginRebuild(drive, forceRebuild: false, followUpIfBusy: true);
            }
        }
        retry.Dispose();
        if (cts != null)
            StartRebuild(drive, forceRebuild: false, cts, TimeSpan.FromTicks(Math.Min(delay.Ticks * 2, MaxRetryDelay.Ticks)));
    }

    // `followUpDelay`: how long a follow-up requested during this rebuild waits. Null runs it at once, which
    // is what a rebuild started by an outside request gets.
    private void StartRebuild(string drive, bool forceRebuild, CancellationTokenSource cts, TimeSpan? followUpDelay)
    {
        UpdateMaintenanceBusyState();
        _indexer.SetDriveState(drive, "indexing", resetCounts: true);
        _runWork(() => RebuildDrive(drive, forceRebuild, cts, followUpDelay));
    }

    private void RebuildDrive(string drive, bool forceRebuild, CancellationTokenSource cts, TimeSpan? followUpDelay)
    {
        var handedOver = false;
        // Any rebuild of the drive that runs after its index was left unusable is the rebuild that index asked
        // for, so a later request does not skip the backoff for it (see TryBeginRebuild's `serving`). Consumed
        // here, when the work runs, not when the rebuild is taken: that runs under _pendingDriveRebuilds, which
        // must not take LockObj. A request parked between the two can skip one backoff it did not need.
        _indexer.ConsumeLeftUnusable(drive);
        try
        {
            cts.Token.ThrowIfCancellationRequested();
            handedOver = forceRebuild
                ? ForceRebuildDrive(drive, cts.Token)
                : DriveRecovery.RestoreOrRebuild(_indexer, IndexCacheDir, drive, _token(), QueueDriveRebuild, cts.Token,
                    driveName => this.CancelDriveRebuild(driveName, removalRequested: true), driveName => this.QueueDriveRebuildAfterRemoval(driveName));
        }
        // ObjectDisposedException joins the cancellation branch for the same reason it does in
        // IndexBuilder.BuildDrives: cancelling disposes the volume handle, a SafeHandle cannot abort the
        // native read already in flight, and the next P/Invoke on the disposed handle throws this instead
        // of returning false. Left in the general branch a plain Stop request would report "failed".
        catch (Exception ex) when (ex is OperationCanceledException
                                   || (ex is ObjectDisposedException && cts.Token.IsCancellationRequested))
        {
            DriveArrivalRecovery.SettleFailedBuild(_indexer, drive, wasCancelled: true, cts.Token, _token(), QueueDriveRebuild, QueueDriveRebuild);
        }
        catch (Exception ex)
        {
            Logger.Log($"[SearchEngine] Failed to build drive {drive}: {ex.Message}", LogLevel.Error);
            DriveArrivalRecovery.SettleFailedBuild(_indexer, drive, wasCancelled: false, cts.Token, _token(), QueueDriveRebuild, QueueDriveRebuild);
        }
        finally
        {
            CompleteRebuild(drive, cts, followUpDelay, handedOver);
        }
    }

    // Settles the completed scan and schedules any recovery still owed, independently of native I/O.
    internal void CompleteRebuild(string drive, CancellationTokenSource cts, TimeSpan? followUpDelay, bool handedOver)
    {
        CancellationTokenSource? next = null;
        var nextForced = false;
        TimeSpan? nextFollowUpDelay = null;
        // Read before the lock, since it queries the volume. A drive deselected while it rebuilt gets no
        // follow-up: the status refresh has dropped (or is about to drop) its index and monitor, and
        // re-selecting it restores it through ShouldRestoreAfterEnable.
        var selected = IsSelected(drive);
        // Read before the queue lock, since it takes LockObj. A concurrent removal is recorded under the
        // queue lock and overrides this snapshot, including when it has not dropped the index yet.
        var (servesIndex, servesJournalIndex) = !handedOver
            ? ServedIndex(drive)
            : (false, false);
        lock (_pendingDriveRebuilds)
        {
            // A plain request is a recovery obligation (a monitor's loss, a lost recording, a failed walk's
            // owed re-walk), and cancelling this walk does not discharge it: only a walk that starts after
            // the loss does. So a cancelled rebuild keeps it too, as a waiting retry rather than an
            // immediate walk, and a stopped one that still serves a usable index at the longest wait (see
            // FirstRetryDelay). A full rebuild that
            // began after the request walks the drive after the loss, so a request raised under the
            // lifetime token it cancelled is dropped here; one raised after it began (under the new
            // token) is not. A removal request's cancellation keeps it the same way (see
            // CancelDriveRebuild); a failed removal's forced follow-up runs below and answers it too.
            var cancelled = cts.IsCancellationRequested;
            _started.Remove(drive, out var started);
            var rebuildAgain = _rebuildAgain.Remove(drive, out var again) && !again.RaisedUnder.IsCancellationRequested;
            // Asked for after the index was left unusable (this rebuild consumed any earlier flag at its
            // start): the drive serves nothing, so its follow-up runs at once rather than waiting out a
            // backoff. Not after a Stop, which never restarts the walk at once. Read from the request's own
            // entry, under this lock: a flag read before it could miss a request parked in between.
            var unusable = rebuildAgain && again.Unusable;
            // A stopped walk that was itself recovering a loss owes it again, by the same rule: the
            // request it was started for was used up when it started. Not once it has handed over: the
            // build ignores a cancel from then on, so that walk did recover it.
            // Stopped by its own source (a Stop, a removal request), not by a full rebuild or shutdown.
            var stopped = cancelled && !started.Lifetime.IsCancellationRequested;
            var catchUp = false;
            if (stopped && !handedOver)
            {
                if (started.Recovering)
                    rebuildAgain = true;
                // A walk that recovers no loss owes no walk once stopped. But on a journal drive the walk
                // releases the watcher before it starts, so the drive would serve its index with nothing
                // applying changes to it until the next rebuild or startup. A plain retry restores it from its
                // cache and catches up through the journal (DriveRecovery.RestoreOrRebuild), as a startup does:
                // normally without a walk, though a failed catch-up walks, as at startup. Only for a complete
                // index: an incomplete one would resume the walk that was stopped. (Stopped before its work
                // began, the walk released nothing, and the catch-up is needless but harmless.)
                else
                    catchUp = !rebuildAgain && servesJournalIndex && !started.Removing;
            }
            // A failed scan released the journal watcher just like a stopped scan. Restore it from a
            // complete cache too; otherwise this drive stays stale until another explicit rebuild.
            else if (!handedOver && !cancelled && !started.Lifetime.IsCancellationRequested)
                catchUp = !rebuildAgain && servesJournalIndex && !started.Removing;
            _pendingDriveRebuilds.Remove(drive);
            if (_activeRebuildCts.Remove(drive, out var current) && ReferenceEquals(current, cts))
                cts.Dispose();
            // The next rebuild is taken here, under the same lock that just released this one, so no other
            // request can slip in between and leave it refused as a duplicate. TryBeginRebuild returns
            // null only when a full rebuild is running, and that rebuild covers the drive.
            var forcedAgain = _rebuildAfterRemoval.Remove(drive);
            if (!selected)
            {
                if (forcedAgain || rebuildAgain)
                    Logger.Log($"[SearchEngine] Skipped the follow-up rebuild of drive {drive}: it is no longer among the indexed drives.");
            }
            else if (forcedAgain)
            {
                // A forced scan also answers the plain follow-up, so rebuildAgain needs no run of its own.
                nextForced = true;
                next = TryBeginRebuild(drive, forceRebuild: true, followUpIfBusy: true);
            }
            else if (rebuildAgain && !cancelled && (followUpDelay is null || unusable))
            {
                next = TryBeginRebuild(drive, forceRebuild: false, followUpIfBusy: true, serving: !unusable);
                // Run at once for an unusable index, but at the back-off this chain had reached, so a drive
                // that keeps asking does not start over at the first delay.
                nextFollowUpDelay = followUpDelay ?? FirstRetryDelay;
            }
            // A follow-up asked for again, or asked for during a cancelled rebuild. Running it at once is how
            // a busy FAT32/exFAT drive loops forever, so it waits instead (see FirstRetryDelay).
            else if (rebuildAgain)
            {
                var step = followUpDelay ?? FirstRetryDelay;
                // !unusable: a failed save that parked its request after ServedIndex was read serves nothing either.
                ScheduleDelayedRebuild(drive, stopped && servesIndex && !unusable && !started.Removing ? MaxRetryDelay : step, step);
            }
            // Not the longest wait: nothing was lost, so the catch-up is expected to need no walk, and until it
            // runs the drive applies no changes. Like any retry, its walk counts one step up the back-off.
            else if (catchUp)
                ScheduleDelayedRebuild(drive, followUpDelay ?? FirstRetryDelay);
            // Not asked again: the chain ends here, but a request within its wait still continues it.
            else
            {
                var wait = followUpDelay ?? FirstRetryDelay;
                // Stamped with the lifetime this rebuild started under: a full rebuild that cancelled it
                // installed a new token before it settled, and walks the drive afresh.
                _quietUntil[drive] = (_time.GetUtcNow() + wait, wait, started.Lifetime);
            }
        }
        UpdateMaintenanceBusyState();
        _onActivityCompleted();
        if (next != null)
            StartRebuild(drive, nextForced, next, nextFollowUpDelay);
    }

    // Whether the drive still serves a usable index, and whether its registered index is a journal drive's
    // (NTFS/ReFS) from a finished scan, so its cache can be caught up through the journal. Read from the
    // index's own metadata, without querying the volume.
    private (bool Serves, bool CompleteJournal) ServedIndex(string drive)
    {
        bool completeJournal;
        lock (_indexer.LockObj)
        {
            if (!_indexer._recordIndexes.ContainsKey(drive))
                return (false, false);
            completeJournal = _indexer._driveMetadata.TryGetValue(drive, out var metadata)
                && VolumeHelper.IsJournalCapableFileSystem(metadata.FileSystemType)
                && _indexer.IsDriveIndexComplete(drive);
        }
        // An index a failed save left unusable stays registered for its catch-up (#573), but serves nothing,
        // so a stopped walk's retry keeps the usual wait. It still counts as a complete journal index: a Stop of
        // a walk that recovers no loss then owes the catch-up that replaces it. Read outside LockObj, see
        // HasUsableIndex.
        return (_indexer.HasUsableIndex(drive), completeJournal);
    }

    // True once the new index is handed over to a monitor.
    private bool ForceRebuildDrive(string drive, CancellationToken token)
    {
        Logger.Log($"[SearchEngine] Rebuilding drive {drive} by client request.");
        lock (_indexer.LockObj)
        {
            _indexer.Status.State = "indexing";
            _indexer.Status.Progress = 0;
            _indexer.Status.ActiveDrives = new List<string> { drive };
        }
        _indexer.SetDriveState(drive, "indexing");
        // Watcher stopped, device notification kept -- same reasoning as DriveRecovery.RestoreOrRebuild.
        if (VolumeHelper.SupportsUsnJournal(drive))
            _indexer.ReleaseDriveMonitor(drive);
        var wasCancelled = false;
        var metadata = _indexer.BuildDrives(new[] { drive }, clearExisting: false, cacheDir: IndexCacheDir,
            getToken: _ => token, onDriveCancelled: _ => wasCancelled = true, forceFullScan: true);
        if (metadata.Count == 0)
        {
            // "cached" for a Stop, "failed" for an error, and -- if the volume went away mid-scan -- a
            // forced rebuild queued for the moment it is back, since this is the request the user made
            // against this one drive. See DriveRecovery.RestoreOrRebuild for the same three-way settle.
            DriveArrivalRecovery.SettleFailedBuild(_indexer, drive, wasCancelled, token, _token(),
                name => RebuildDriveIndex(name, followUpIfBusy: true), QueueDriveRebuild);
            return false;
        }

        // Always handed over once the new index is in: see DriveRecovery.RestoreOrRebuild.
        EnsureDriveMonitor(drive, metadata[0].JournalId, metadata[0].NextUsn, token);
        // Same missed-folder-change check as DriveRecovery.RestoreOrRebuild -- queue a rebuild for it.
        if (_indexer.ConsumeMissedFolderChangeDuringRebuild(drive))
            QueueDriveRebuild(drive);
        return true;
    }

    private void EnsureDriveMonitor(string drive, ulong journalId, long nextUsn, CancellationToken buildToken) =>
        DriveMonitorFactory.EnsureMonitor(_indexer, drive, journalId, nextUsn, _token(), buildToken, QueueDriveRebuild,
            driveName => this.CancelDriveRebuild(driveName, removalRequested: true), driveName => this.QueueDriveRebuildAfterRemoval(driveName));

    private void PopulateCountsFromCache()
    {
        var totalFiles = 0;
        var totalDirs = 0;

        lock (_indexer.LockObj)
        {
            foreach (var drive in _indexer.Status.Drives)
            {
                if (!drive.Enabled)
                {
                    drive.Files = 0;
                    drive.Dirs = 0;
                    continue;
                }
                if (drive.State == "indexing")
                {
                    totalFiles += drive.Files;
                    totalDirs += drive.Dirs;
                    continue;
                }

                if (_indexer._recordIndexes.TryGetValue(drive.Drive, out var live))
                {
                    var (files, dirs) = UsnIndexer.CountsOf(live);
                    drive.Files = files;
                    drive.Dirs = dirs;
                    totalFiles += files;
                    totalDirs += dirs;
                    continue;
                }

                if (string.IsNullOrWhiteSpace(drive.CachePath) || !File.Exists(drive.CachePath))
                {
                    if (drive.State != "indexing")
                    {
                        drive.Files = 0;
                        drive.Dirs = 0;
                    }
                    continue;
                }

                SnapshotFormat.Meta? meta;
                try
                {
                    meta = SnapshotFormat.TryReadHeaderFromFile(drive.CachePath);
                }
                catch (IOException)
                {
                    // Busy right now (e.g. a checkpoint mid-write) -- not evidence of corruption, try
                    // again next refresh instead of reporting stale/zeroed counts.
                    continue;
                }
                if (meta == null)
                    continue;

                if (drive.State != "indexing")
                {
                    drive.Files = meta.TotalFiles;
                    drive.Dirs = meta.TotalDirs;
                }
                totalFiles += meta.TotalFiles;
                totalDirs += meta.TotalDirs;
            }

            _indexer.Status.TotalFiles = totalFiles;
            _indexer.Status.TotalDirs = totalDirs;
        }
    }

    private void UpdateMaintenanceBusyState()
    {
        lock (_indexer.LockObj)
            _indexer.Status.IsMaintenanceBusy = _isRebuilding() || HasPendingRebuilds;
        _indexer.NotifyStatusChanged();
    }
}
