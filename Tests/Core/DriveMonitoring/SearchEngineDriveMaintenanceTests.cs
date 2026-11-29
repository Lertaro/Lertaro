using Lertaro.Core.DriveMonitoring;
using Lertaro.Core.Indexer.Usn;
using Lertaro.Core.IndexV2;
using Lertaro.Core.IndexV2.Delta;
using Lertaro.Core.Tests.IndexV2;

namespace Lertaro.Core.Tests.DriveMonitoring;

// A re-index request raised while the same drive's own rebuild is still running -- the missed-folder-change
// follow-up at the end of that rebuild, or a monitor's request -- used to be refused as a duplicate and lost.
// Most rebuilds here run against an unmounted letter: such a rebuild fails fast and parks the drive without
// touching a volume, which is enough because follow-ups are decided after a rebuild whatever its outcome.
// Tests that need a mounted drive (a volume id, a status refresh) cancel every rebuild of it before it runs,
// so none of them reads the volume. The test runs each queued rebuild itself, and delayed retries wait on a
// clock the test advances. The lifetime source is cancelled but never disposed: a parked drive's re-insertion
// waiter is still registered on it (SearchEngine cancels without disposing for the same reason).
[TestClass]
public sealed class SearchEngineDriveMaintenanceTests
{
    private static readonly TimeSpan FirstRetryDelay = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan MaxRetryDelay = TimeSpan.FromMinutes(10);

    private static string FreeDriveLetter() =>
        Enumerable.Range('A', 26).Select(c => ((char)c).ToString()).First(l => !VolumeHelper.DetectIndexableLocalDrives().Contains(l));

    private sealed class Rig : IDisposable
    {
        public readonly CancellationTokenSource Lifetime = new();
        public readonly UsnIndexer Indexer = new();
        public readonly ManualTime Time = new();
        public readonly WorkQueue Work = new();
        public readonly SearchEngineDriveMaintenance Maintenance;

        public Rig(Func<MachineSettings>? settings = null, Func<bool>? isRebuilding = null, Func<CancellationToken>? token = null) =>
            Maintenance = new SearchEngineDriveMaintenance(Indexer, settings ?? (() => new MachineSettings()),
                token ?? (() => Lifetime.Token), isRebuilding ?? (() => false), () => { }, Time, Work.Add);

        public void Dispose()
        {
            Lifetime.Cancel();
            Indexer.Dispose();
        }
    }

    // Rebuild work, run only when the test says so. Locked, because a delayed retry queues its rebuild from the
    // pool thread its timer continuation runs on.
    private sealed class WorkQueue
    {
        private readonly List<Action> _items = new();

        public void Add(Action work)
        {
            lock (_items)
            {
                _items.Add(work);
                Monitor.PulseAll(_items);
            }
        }

        public int Count { get { lock (_items) return _items.Count; } }

        public void Run(int index)
        {
            Action work;
            lock (_items)
                work = _items[index];
            work();
        }

        public void WaitForCount(int count)
        {
            lock (_items)
                while (_items.Count < count)
                    if (!Monitor.Wait(_items, TimeSpan.FromSeconds(10)))
                        Assert.Fail($"Expected {count} queued rebuilds, got {_items.Count}.");
        }
    }

    // A clock that only moves when the test advances it. Task.Delay(delay, TimeProvider, token) waits on one
    // timer from CreateTimer and disposes it when the token is cancelled.
    private sealed class ManualTime : TimeProvider
    {
        private readonly List<ManualTimer> _timers = new();
        private TimeSpan _now;

        public override DateTimeOffset GetUtcNow()
        {
            lock (_timers)
                return DateTimeOffset.UnixEpoch + _now;
        }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new ManualTimer(this, callback, state);
            timer.Change(dueTime, period);
            return timer;
        }

        public void Advance(TimeSpan by)
        {
            List<ManualTimer> due;
            lock (_timers)
            {
                _now += by;
                due = _timers.Where(t => t.DueAt <= _now).ToList();
                _timers.RemoveAll(due.Contains);
            }
            foreach (var timer in due)
                timer.Fire();
        }

        private sealed class ManualTimer(ManualTime time, TimerCallback callback, object? state) : ITimer
        {
            public TimeSpan DueAt { get; private set; }

            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                lock (time._timers)
                {
                    time._timers.Remove(this);
                    if (dueTime == Timeout.InfiniteTimeSpan)
                        return true;
                    DueAt = time._now + dueTime;
                    time._timers.Add(this);
                }
                return true;
            }

            public void Fire() => callback(state);

            public void Dispose()
            {
                lock (time._timers)
                    time._timers.Remove(this);
            }

            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }
        }
    }

    // The original rebuild and its immediate rerun, each asked to re-index again while it ran: the drive is
    // left waiting on a delayed retry, with two rebuilds queued and run.
    private static void ReachWaitingRetry(Rig rig, string drive)
    {
        Assert.IsTrue(rig.Maintenance.QueueDriveRebuild(drive, forceRebuild: false));
        rig.Maintenance.QueueDriveRebuild(drive);
        rig.Work.Run(0);
        rig.Maintenance.QueueDriveRebuild(drive);
        rig.Work.Run(1);
        Assert.AreEqual(2, rig.Work.Count, "precondition: the follow-up of a follow-up does not run at once");
        Assert.IsFalse(rig.Maintenance.HasPendingRebuilds);
    }

    private static MachineSettings Selecting(string drive) => new() { LocalDrives = { VolumeHelper.GetVolumeId(drive)! } };

    // ReachWaitingRetry for a mounted drive: its one walk is stopped before it runs, and the request it was
    // asked for meanwhile survives the Stop as a waiting retry. No index is loaded, so it keeps the first wait.
    private static void ReachWaitingRetryWithoutReadingTheVolume(Rig rig, string drive)
    {
        Assert.IsTrue(rig.Maintenance.QueueDriveRebuild(drive, forceRebuild: false));
        Assert.IsTrue(rig.Maintenance.CancelDriveRebuild(drive)); // Stop
        rig.Maintenance.QueueDriveRebuild(drive);
        rig.Work.Run(0);
        Assert.AreEqual(1, rig.Work.Count, "precondition: a follow-up of a stopped walk does not run at once");
        Assert.IsFalse(rig.Maintenance.HasPendingRebuilds);
    }

    // True when a plain request collapses into a waiting retry instead of starting a rebuild. Starts one when
    // it does not, so it is only ever the last check of a test.
    private static bool IsWaiting(Rig rig, string drive)
    {
        var before = rig.Work.Count;
        rig.Maintenance.QueueDriveRebuild(drive);
        return rig.Work.Count == before;
    }

    [TestMethod]
    public void QueueDriveRebuild_RequestedWhileThatDriveRebuilds_RunsOnceAfterIt()
    {
        using var rig = new Rig();
        var drive = FreeDriveLetter();

        Assert.IsTrue(rig.Maintenance.QueueDriveRebuild(drive, forceRebuild: true));
        // Two requests during one rebuild collapse into one rerun.
        rig.Maintenance.QueueDriveRebuild(drive);
        rig.Maintenance.QueueDriveRebuild(drive);
        rig.Work.Run(0);

        Assert.AreEqual(2, rig.Work.Count);
        Assert.IsTrue(rig.Maintenance.HasPendingRebuilds);
        rig.Lifetime.Cancel();
        rig.Work.Run(1);
        Assert.AreEqual(2, rig.Work.Count);
        Assert.IsFalse(rig.Maintenance.HasPendingRebuilds);
    }

    // A busy FAT32/exFAT drive's old folder watcher flags a missed change on every walk, so every rebuild asks
    // for another. No request may be lost, and the walk rate still has to be bounded. So the first follow-up
    // runs at once, and each one after it waits on the clock: 30 s, then doubling up to 10 min.
    [TestMethod]
    public void QueueDriveRebuild_EveryRebuildAsksForAnother_BacksOffWithoutDroppingARequest()
    {
        using var rig = new Rig();
        var drive = FreeDriveLetter();

        Assert.IsTrue(rig.Maintenance.QueueDriveRebuild(drive, forceRebuild: false));
        rig.Maintenance.QueueDriveRebuild(drive);
        rig.Work.Run(0);
        Assert.AreEqual(2, rig.Work.Count, "the first follow-up runs at once");
        var walk = 1;
        foreach (var delay in new[] { 30, 60, 120, 240, 480, 600, 600 }.Select(s => TimeSpan.FromSeconds(s)))
        {
            rig.Maintenance.QueueDriveRebuild(drive);
            rig.Work.Run(walk);
            Assert.AreEqual(walk + 1, rig.Work.Count, "a follow-up of a follow-up ran at once");
            rig.Time.Advance(delay - TimeSpan.FromMilliseconds(1));
            Assert.AreEqual(walk + 1, rig.Work.Count, $"the retry due after {delay} ran early");
            rig.Time.Advance(TimeSpan.FromMilliseconds(1));
            rig.Work.WaitForCount(walk + 2);
            walk++;
        }
    }

    // A real loss (a watcher overflow, say) during the rerun used to be logged as dropped, with nothing queued,
    // recorded or retried afterwards.
    [TestMethod]
    public void QueueDriveRebuild_RealRequestDuringTheRerun_IsNotLost()
    {
        using var rig = new Rig();
        var drive = FreeDriveLetter();

        ReachWaitingRetry(rig, drive);
        rig.Time.Advance(FirstRetryDelay);

        rig.Work.WaitForCount(3);
    }

    // The chain ends once a rebuild completes with no request raised during it, but only resets after the
    // drive has then stayed quiet for that rebuild's wait. After that, its next request runs at once again.
    [TestMethod]
    public void QueueDriveRebuild_QuietForTheWholeWaitAfterTheChainEnded_NextRequestRunsAtOnce()
    {
        using var rig = new Rig();
        var drive = FreeDriveLetter();

        ReachWaitingRetry(rig, drive);
        rig.Time.Advance(FirstRetryDelay);
        rig.Work.WaitForCount(3);
        rig.Work.Run(2);
        Assert.IsFalse(rig.Maintenance.HasPendingRebuilds, "precondition: the chain ended");
        rig.Time.Advance(FirstRetryDelay * 2); // the wait of the retry that just ran

        rig.Maintenance.QueueDriveRebuild(drive);
        rig.Maintenance.QueueDriveRebuild(drive);
        rig.Work.Run(3);

        Assert.AreEqual(5, rig.Work.Count);
    }

    // A FAT32/exFAT drive's walk recording absorbs what its live monitor asks for during the walk, so a drive
    // whose monitor overflows right after every hand-over asks only once each rebuild has ended -- and used to
    // restart an immediate whole-drive walk every time. Asked again within the last rebuild's wait, it waits,
    // and the wait keeps doubling.
    [TestMethod]
    public void QueueDriveRebuild_AskedAgainSoonAfterItsRebuildEnded_WaitsAndKeepsBackingOff()
    {
        using var rig = new Rig();
        var drive = FreeDriveLetter();

        rig.Maintenance.QueueDriveRebuild(drive);
        rig.Work.Run(0); // ends quietly
        rig.Time.Advance(FirstRetryDelay - TimeSpan.FromSeconds(1));
        rig.Maintenance.QueueDriveRebuild(drive); // the monitor overflows right after the hand-over
        Assert.AreEqual(1, rig.Work.Count, "asked again within the last rebuild's wait, and walked at once");
        rig.Time.Advance(FirstRetryDelay);
        rig.Work.WaitForCount(2);
        rig.Work.Run(1); // ends quietly too
        rig.Time.Advance(FirstRetryDelay * 2 - TimeSpan.FromSeconds(1));
        rig.Maintenance.QueueDriveRebuild(drive);
        rig.Time.Advance(FirstRetryDelay * 2 - TimeSpan.FromMilliseconds(1));
        Assert.AreEqual(2, rig.Work.Count, "the second wait did not double");
        rig.Time.Advance(TimeSpan.FromMilliseconds(1));
        rig.Work.WaitForCount(3);
    }

    // A forced rebuild (a manual one, or a failed removal's recovery) runs now and supersedes the waiting
    // retry, which then never starts a second rebuild of the same drive.
    [TestMethod]
    public void QueueDriveRebuild_ForcedWhileARetryWaits_SupersedesIt()
    {
        using var rig = new Rig();
        var drive = FreeDriveLetter();
        ReachWaitingRetry(rig, drive);

        Assert.IsTrue(rig.Maintenance.QueueDriveRebuild(drive, forceRebuild: true));
        rig.Time.Advance(FirstRetryDelay);
        rig.Work.Run(2);
        rig.Time.Advance(FirstRetryDelay); // past the forced rebuild's own wait

        Assert.AreEqual(3, rig.Work.Count);
        Assert.IsFalse(IsWaiting(rig, drive));
    }

    // Monitor and recovery requests during the wait collapse into the retry: one walk answers them all, when
    // the delay elapses.
    [TestMethod]
    public void QueueDriveRebuild_PlainRequestsWhileARetryWaits_RunOnceWhenTheDelayElapses()
    {
        using var rig = new Rig();
        var drive = FreeDriveLetter();
        ReachWaitingRetry(rig, drive);

        rig.Maintenance.QueueDriveRebuild(drive);
        rig.Maintenance.QueueDriveRebuild(drive);
        Assert.AreEqual(2, rig.Work.Count);
        Assert.IsFalse(rig.Maintenance.HasPendingRebuilds);
        rig.Time.Advance(FirstRetryDelay);
        rig.Work.WaitForCount(3);
        rig.Work.Run(2);

        Assert.AreEqual(3, rig.Work.Count);
    }

    // A removal request keeps the waiting retry, like a Stop. The removal's own forced rebuild only comes through
    // the registration that heard the request, which a status refresh or a hand-over can replace first (see the
    // two tests after the lock test below). Driven through the production removal monitor.
    [TestMethod]
    [DataRow("lock")]
    [DataRow("removal")]
    public void RemovalRequest_WhileARetryWaits_KeepsIt(string kind)
    {
        using var rig = new Rig();
        var drive = FreeDriveLetter(); // never answers: a volume still locked, or a drive still out
        ReachWaitingRetry(rig, drive);
        var removal = AttachLiveRemovalMonitor(rig, drive);
        if (kind == "lock")
            CustomEvent(removal, VolumeLock);
        else
        {
            Notify(removal, DeviceNotificationNative.DeviceQueryRemove);
            Notify(removal, DeviceNotificationNative.DeviceRemoveComplete);
        }

        Assert.IsTrue(rig.Maintenance.HasDelayedRebuild(drive), "the removal request discharged what the drive owed");
        rig.Lifetime.Cancel();
    }

    // The request a walk was started FOR is used up when it starts: by a waiting retry's own walk, by a manual
    // rebuild or a status refresh's restore that superseded the retry, or by a monitor's request that found the
    // drive idle. A Stop of that walk used to leave nothing owed, and the drive kept serving an index missing
    // what the monitor lost, or nothing at all.
    [TestMethod]
    [DataRow("retry")]
    [DataRow("forced")]
    [DataRow("status")]
    [DataRow("idle")]
    public void Stop_DuringTheWalkThatRecoversALoss_KeepsTheLossOwed(string walk)
    {
        var drive = MountedDrive();
        using var rig = new Rig(() => Selecting(drive));
        int index;
        if (walk == "idle")
        {
            rig.Maintenance.QueueDriveRebuild(drive); // a monitor's loss, drive idle: walked at once
            Assert.AreEqual(1, rig.Work.Count, "precondition: the recovery walk started");
            index = 0;
        }
        else
        {
            ReachWaitingRetryWithoutReadingTheVolume(rig, drive);
            if (walk == "retry")
                rig.Time.Advance(FirstRetryDelay); // the retry's own walk starts
            else if (walk == "forced")
                Assert.IsTrue(rig.Maintenance.RebuildDriveIndex(drive)); // a manual rebuild supersedes it
            else
                Assert.IsTrue(rig.Maintenance.QueueDriveRebuild(drive, forceRebuild: false)); // so does RefreshDrivesInStatus
            rig.Work.WaitForCount(2);
            index = 1;
        }

        Assert.IsTrue(rig.Maintenance.CancelDriveRebuild(drive)); // the user's Stop
        rig.Work.Run(index);

        Assert.IsFalse(rig.Maintenance.HasPendingRebuilds);
        Assert.IsTrue(rig.Maintenance.HasDelayedRebuild(drive), "the Stop discharged the loss the stopped walk was recovering");
    }

    // A Stop means "not now": the loss the stopped walk owed waits the longest back-off, not the first 30 s, so
    // the walk the user just stopped does not come back half a minute later while the drive serves its index.
    [TestMethod]
    public void Stop_DuringARecoveryWalk_RetriesOnlyAfterTheLongestWait()
    {
        var drive = MountedDrive();
        using var rig = new Rig(() => Selecting(drive));
        var fixture = LiveIndexFixture.Build(drive, new[] { LiveIndexFixture.Root() });
        try
        {
            rig.Indexer._recordIndexes[drive] = fixture.Index;
            rig.Maintenance.QueueDriveRebuild(drive);                 // a monitor's loss, drive idle: the recovery walk
            Assert.IsTrue(rig.Maintenance.CancelDriveRebuild(drive)); // the user's Stop
            rig.Work.Run(0);

            rig.Time.Advance(MaxRetryDelay - TimeSpan.FromMilliseconds(1));
            Assert.AreEqual(1, CountAfterSettling(rig, 2), "the stopped walk came back before the longest wait");
            rig.Time.Advance(TimeSpan.FromMilliseconds(1));
            rig.Work.WaitForCount(2);
        }
        finally
        {
            rig.Indexer._recordIndexes.Remove(drive);
            fixture.Dispose();
        }
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(590)]
    public void RemovalRequest_WhileAStoppedWalkWaits_UsesTheEarlierRecoveryDeadline(int elapsedSeconds)
    {
        var drive = MountedDrive();
        using var rig = new Rig(() => Selecting(drive));
        using var fixture = LiveIndexFixture.Build(drive, new[] { LiveIndexFixture.Root() });
        rig.Indexer._recordIndexes[drive] = fixture.Index;
        var removal = AttachLiveRemovalMonitor(rig, drive);
        rig.Maintenance.QueueDriveRebuild(drive);
        Assert.IsTrue(rig.Maintenance.CancelDriveRebuild(drive));
        rig.Work.Run(0);
        rig.Time.Advance(TimeSpan.FromSeconds(elapsedSeconds));

        Notify(removal, DeviceNotificationNative.DeviceQueryRemove);
        Assert.IsFalse(rig.Indexer._recordIndexes.ContainsKey(drive));
        rig.Indexer.RemoveDriveMonitor(drive); // A status refresh replaced the removal's registration.
        var remaining = TimeSpan.FromSeconds(Math.Min(30, 600 - elapsedSeconds));
        rig.Time.Advance(remaining - TimeSpan.FromMilliseconds(1));
        Assert.AreEqual(1, rig.Work.Count);
        rig.Time.Advance(TimeSpan.FromMilliseconds(1));

        rig.Work.WaitForCount(2);
        Assert.AreEqual(2, rig.Work.Count);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CompleteRebuild_StopAfterHandOver_RetriesOnlyANewLoss(bool newLoss)
    {
        var drive = FreeDriveLetter();
        using var rig = new Rig();
        rig.Maintenance.QueueDriveRebuild(drive);
        var build = rig.Maintenance._activeRebuildCts[drive];
        Assert.IsTrue(rig.Maintenance.CancelDriveRebuild(drive));
        if (newLoss) rig.Maintenance.QueueDriveRebuild(drive);

        rig.Maintenance.CompleteRebuild(drive, build, null, handedOver: true);

        Assert.IsFalse(rig.Maintenance.HasPendingRebuilds);
        Assert.AreEqual(newLoss, rig.Maintenance.HasDelayedRebuild(drive));
        rig.Time.Advance(FirstRetryDelay);
        if (newLoss) rig.Work.WaitForCount(2);
        Assert.AreEqual(newLoss ? 2 : 1, rig.Work.Count);
    }

    [TestMethod]
    public void CompleteRebuild_RemovalBeforeIndexDrop_DoesNotWaitAsIfStillServing()
    {
        var drive = FreeDriveLetter();
        using var rig = new Rig();
        using var fixture = LiveIndexFixture.Build(drive, new[] { LiveIndexFixture.Root() });
        rig.Indexer._recordIndexes[drive] = fixture.Index;
        rig.Maintenance.QueueDriveRebuild(drive);
        var build = rig.Maintenance._activeRebuildCts[drive];

        Assert.IsTrue(rig.Maintenance.CancelDriveRebuild(drive, removalRequested: true));
        rig.Maintenance.CompleteRebuild(drive, build, null, handedOver: false);
        rig.Indexer.DropDriveFromRuntime(drive);
        rig.Time.Advance(FirstRetryDelay);

        rig.Work.WaitForCount(2);
        Assert.AreEqual(2, rig.Work.Count);
    }

    [TestMethod]
    [DataRow("NTFS", false, true)]
    [DataRow("ReFS", true, true)]
    [DataRow("ReFS", false, false)]
    [DataRow("exFAT", true, false)]
    public void CompleteRebuild_FailedManualWalk_RestoresACompleteJournalWatch(string fileSystem, bool complete, bool retry)
    {
        var drive = FreeDriveLetter();
        using var rig = new Rig();
        using var fixture = LiveIndexFixture.Build(drive, new[] { LiveIndexFixture.Root() });
        rig.Indexer._recordIndexes[drive] = fixture.Index;
        rig.Indexer._driveMetadata[drive] = new UsnIndexer.DriveRuntimeMetadata
        {
            FileSystemType = fileSystem, IsComplete = complete,
        };
        Assert.IsTrue(rig.Maintenance.QueueDriveRebuild(drive, forceRebuild: true));
        var build = rig.Maintenance._activeRebuildCts[drive];

        rig.Maintenance.CompleteRebuild(drive, build, null, handedOver: false);

        Assert.AreEqual(retry, rig.Maintenance.HasDelayedRebuild(drive));
        rig.Time.Advance(FirstRetryDelay);
        if (!retry)
        {
            Assert.AreEqual(1, rig.Work.Count);
            return;
        }
        rig.Work.WaitForCount(2);
        build = rig.Maintenance._activeRebuildCts[drive];
        rig.Maintenance.CompleteRebuild(drive, build, FirstRetryDelay * 2, handedOver: false);
        rig.Time.Advance(FirstRetryDelay * 2 - TimeSpan.FromMilliseconds(1));
        Assert.AreEqual(2, rig.Work.Count, "Repeated failures must retain their increasing back-off.");
        rig.Time.Advance(TimeSpan.FromMilliseconds(1));
        rig.Work.WaitForCount(3);
    }

    // An index a failed save left unusable stays registered for its catch-up (#573), but serves nothing: the
    // drive shows "cached" with no files, and searches and listings skip it. A Stop of its recovery walk keeps
    // the first wait, as for a drive left with no index, not the 10 min a serving drive's retry waits.
    [TestMethod]
    public void Stop_DuringTheRecoveryWalkOfAnUnusableIndex_RetriesAfterTheFirstWait()
    {
        var drive = MountedDrive();
        using var rig = new Rig(() => Selecting(drive));
        var fixture = LiveIndexFixture.Build(drive, new[] { LiveIndexFixture.Root() });
        try
        {
            // A directory where the cache file was: the write cannot replace it nor the reopen open it.
            File.Delete(fixture.Path);
            Directory.CreateDirectory(fixture.Path);
            Assert.ThrowsExactly<ObjectDisposedException>(() => fixture.Index.Compact(fixture.Path, force: true));
            rig.Indexer._recordIndexes[drive] = fixture.Index;        // kept registered for its catch-up
            rig.Maintenance.QueueDriveRebuild(drive);                 // the failed save's recovery request
            Assert.IsTrue(rig.Maintenance.CancelDriveRebuild(drive)); // the user's Stop
            rig.Work.Run(0);

            rig.Time.Advance(FirstRetryDelay - TimeSpan.FromMilliseconds(1));
            Assert.AreEqual(1, CountAfterSettling(rig, 2), "the retry came back before the first wait");
            rig.Time.Advance(TimeSpan.FromMilliseconds(1));
            rig.Work.WaitForCount(2);
        }
        finally
        {
            rig.Indexer._recordIndexes.Remove(drive);
            fixture.Dispose();
        }
    }

    // A Stop delays the retry without moving the drive up the back-off: the walk after the 10-min wait gets the
    // follow-up wait it would have had without the Stop (60 s after a first retry), not the 10-min maximum. The
    // index is dropped before the second Stop, so that retry's timer shows the step instead of the long wait.
    [TestMethod]
    public void Stop_DuringARecoveryWalk_TheLongWaitDoesNotRaiseTheBackOff()
    {
        var drive = MountedDrive();
        using var rig = new Rig(() => Selecting(drive));
        var fixture = LiveIndexFixture.Build(drive, new[] { LiveIndexFixture.Root() });
        try
        {
            rig.Indexer._recordIndexes[drive] = fixture.Index;
            rig.Maintenance.QueueDriveRebuild(drive);                 // a monitor's loss, drive idle: the recovery walk
            Assert.IsTrue(rig.Maintenance.CancelDriveRebuild(drive)); // the user's Stop: a 10-min retry
            rig.Work.Run(0);
            rig.Time.Advance(MaxRetryDelay);
            rig.Work.WaitForCount(2);                                 // the retry's walk

            rig.Indexer._recordIndexes.Remove(drive);                 // the drive now serves nothing
            Assert.IsTrue(rig.Maintenance.CancelDriveRebuild(drive)); // stopped again: the retry waits one step
            rig.Work.Run(1);
            rig.Time.Advance(FirstRetryDelay * 2 - TimeSpan.FromMilliseconds(1));
            Assert.AreEqual(2, CountAfterSettling(rig, 3), "the retry came back before one step up the back-off");
            rig.Time.Advance(TimeSpan.FromMilliseconds(1));
            rig.Work.WaitForCount(3);
        }
        finally
        {
            rig.Indexer._recordIndexes.Remove(drive);
            fixture.Dispose();
        }
    }

    // A removal request (here a volume lock) stops the walk too, but it also drops the drive's index, so the
    // drive serves nothing while the retry waits: that retry keeps the first wait. Its own recovery, the unlock's
    // forced rebuild, only comes through the registration that heard the request, which a status refresh can
    // replace while the volume is locked; the retry is then all that is left.
    // The lock row's "volume" is a missing directory, whose stopped walk parks the drive; the query-remove row is
    // a mounted drive, whose stopped walk settles as "cached", so only the removal drops its index.
    [TestMethod]
    [DataRow("lock")]
    [DataRow("query-remove")]
    public void RemovalRequest_DuringARecoveryWalk_LeavesNoIndex_RetriesAfterTheFirstWait(string kind)
    {
        var root = Directory.CreateTempSubdirectory("lertaro-lock-").FullName;
        var drive = kind == "lock" ? DriveMaintenanceHelper.NormalizeDrive(Path.Combine(root, "vol")) : MountedDrive();
        using var rig = kind == "lock" ? new Rig() : new Rig(() => Selecting(drive));
        var fixture = LiveIndexFixture.Build(drive, new[] { LiveIndexFixture.Root() });
        try
        {
            rig.Indexer._recordIndexes[drive] = fixture.Index;
            var removal = AttachLiveRemovalMonitor(rig, drive);
            rig.Maintenance.QueueDriveRebuild(drive);             // a monitor's loss, drive idle: the recovery walk
            if (kind == "lock")
                CustomEvent(removal, VolumeLock);                 // stops the walk and drops the index
            else
                Notify(removal, DeviceNotificationNative.DeviceQueryRemove);
            Assert.IsFalse(rig.Indexer._recordIndexes.ContainsKey(drive), "precondition: the lock dropped the index");
            Assert.IsTrue(rig.Indexer.RemoveDriveMonitor(drive)); // RefreshDrivesInStatus while locked
            rig.Work.Run(0);

            rig.Time.Advance(FirstRetryDelay);
            rig.Work.WaitForCount(2);
        }
        finally
        {
            rig.Lifetime.Cancel();
            rig.Indexer._recordIndexes.Remove(drive);
            try { fixture.Dispose(); } catch { }
            Directory.Delete(root, recursive: true);
        }
    }

    // A failed removal's recovery (query-remove-failed -> QueueDriveRebuildAfterRemoval) is a forced rebuild,
    // on an idle drive or as the forced follow-up of the rebuild the query-remove cancelled. The query-remove
    // already released the monitor and dropped the index, so this walk is the drive's only recovery: a Stop
    // of it owes it again, like any other recovery walk.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Stop_DuringAFailedRemovalsForcedRecovery_KeepsTheLossOwed(bool asFollowUp)
    {
        var drive = MountedDrive();
        using var rig = new Rig(() => Selecting(drive));
        var index = 0;
        if (asFollowUp)
        {
            Assert.IsTrue(rig.Maintenance.QueueDriveRebuild(drive, forceRebuild: false)); // a status refresh's restore
            Assert.IsTrue(rig.Maintenance.CancelDriveRebuild(drive));                     // the query-remove cancels it
            rig.Maintenance.QueueDriveRebuildAfterRemoval(drive);                         // the removal failed
            rig.Work.Run(0);
            Assert.AreEqual(2, rig.Work.Count, "precondition: the forced recovery runs after the cancelled rebuild");
            index = 1;
        }
        else
        {
            rig.Maintenance.QueueDriveRebuildAfterRemoval(drive); // the removal failed, drive idle
            Assert.AreEqual(1, rig.Work.Count, "precondition: the forced recovery started");
        }

        Assert.IsTrue(rig.Maintenance.CancelDriveRebuild(drive)); // the user's Stop
        rig.Work.Run(index);

        Assert.IsFalse(rig.Maintenance.HasPendingRebuilds);
        Assert.IsTrue(rig.Maintenance.HasDelayedRebuild(drive), "the Stop discharged a failed removal's recovery");
    }

    // A manual rebuild of an idle drive, and a status refresh's restore of a drive not indexed yet (its first
    // index, a re-selected or "pending" drive), recover no loss. So once the user stops one nothing is owed: no
    // retry walks the drive again behind their back, and a second Stop is never needed. (With no index loaded
    // here, the journal drive's catch-up below is not owed either.)
    [TestMethod]
    [DataRow("manual")]
    [DataRow("status")]
    public void Stop_DuringAWalkThatRecoversNoLoss_LeavesNoRetry(string walk)
    {
        var drive = MountedDrive();
        using var rig = new Rig(() => Selecting(drive));
        Assert.IsTrue(walk == "manual"
            ? rig.Maintenance.RebuildDriveIndex(drive)
            : rig.Maintenance.QueueDriveRebuild(drive, forceRebuild: false)); // RefreshDrivesInStatus
        Assert.AreEqual(1, rig.Work.Count, "precondition: the walk started");

        Assert.IsTrue(rig.Maintenance.CancelDriveRebuild(drive));
        rig.Work.Run(0);

        Assert.IsFalse(rig.Maintenance.HasPendingRebuilds);
        Assert.IsFalse(rig.Maintenance.HasDelayedRebuild(drive), "a Stop of a walk that recovers no loss left a retry");
    }

    // A journal drive's walk releases its watcher before it starts. Stopped before it handed over, a walk that
    // recovers no loss leaves the drive serving its old index with nothing applying changes to it. It is owed the
    // cache-and-journal catch-up a startup makes, soon, and only for a complete journal index: an incomplete one
    // (a ReFS walk's checkpoint) would resume the walk that was stopped, and a FAT32/exFAT drive has no journal.
    [TestMethod]
    [DataRow("NTFS", true, true)]
    [DataRow("ReFS", true, true)]
    [DataRow("ReFS", false, false)]
    [DataRow("exFAT", true, false)]
    public void Stop_DuringAJournalDrivesWalkThatRecoversNoLoss_OwesACatchUp(string fileSystem, bool complete, bool owed)
    {
        var drive = MountedDrive();
        using var rig = new Rig(() => Selecting(drive));
        var fixture = LiveIndexFixture.Build(drive, new[] { LiveIndexFixture.Root() });
        try
        {
            lock (rig.Indexer.LockObj)
            {
                rig.Indexer._recordIndexes[drive] = fixture.Index;
                rig.Indexer._driveMetadata[drive] = new UsnIndexer.DriveRuntimeMetadata { FileSystemType = fileSystem, IsComplete = complete };
            }
            Assert.IsTrue(rig.Maintenance.RebuildDriveIndex(drive));  // a manual rebuild of an idle drive
            Assert.IsTrue(rig.Maintenance.CancelDriveRebuild(drive)); // the user's Stop
            rig.Work.Run(0);

            Assert.AreEqual(owed, rig.Maintenance.HasDelayedRebuild(drive), owed
                ? "the stopped walk left the journal drive with no watcher and nothing owed"
                : "a Stop of a walk that recovers no loss left a retry");
            if (!owed)
                return;
            rig.Time.Advance(FirstRetryDelay);
            rig.Work.WaitForCount(2);
        }
        finally
        {
            rig.Indexer._recordIndexes.Remove(drive);
            fixture.Dispose();
        }
    }

    // A removal request (here a volume lock) during a journal drive's walk that recovers no loss drops the
    // drive's index and leaves the drive to the lock's own recovery: no catch-up is owed, and the unlock's
    // forced rebuild is the one walk.
    [TestMethod]
    public void RemovalRequest_DuringAJournalDrivesWalkThatRecoversNoLoss_OwesNoCatchUp_TheUnlockRebuilds()
    {
        var root = Directory.CreateTempSubdirectory("lertaro-lock-").FullName;
        var drive = DriveMaintenanceHelper.NormalizeDrive(Path.Combine(root, "vol"));
        using var rig = new Rig();
        var fixture = LiveIndexFixture.Build(drive, new[] { LiveIndexFixture.Root() });
        try
        {
            lock (rig.Indexer.LockObj)
            {
                rig.Indexer._recordIndexes[drive] = fixture.Index;
                rig.Indexer._driveMetadata[drive] = new UsnIndexer.DriveRuntimeMetadata { FileSystemType = "NTFS", IsComplete = true };
            }
            var removal = AttachLiveRemovalMonitor(rig, drive);
            Assert.IsTrue(rig.Maintenance.QueueDriveRebuild(drive, forceRebuild: true)); // a manual rebuild of an idle drive
            CustomEvent(removal, VolumeLock);
            rig.Work.Run(0);
            Assert.IsFalse(rig.Maintenance.HasDelayedRebuild(drive), "a catch-up was owed for an index the lock dropped");

            Directory.CreateDirectory(drive); // the unlock: the root is readable again
            rig.Work.WaitForCount(2);         // the probe's forced recovery
            Assert.AreEqual(2, CountAfterSettling(rig, 3), "the unlock cost more than the one walk");
        }
        finally
        {
            rig.Lifetime.Cancel();
            rig.Indexer._recordIndexes.Remove(drive);
            try { fixture.Dispose(); } catch { }
            Directory.Delete(root, recursive: true);
        }
    }

    // A recovery walk stopped by a volume lock (chkdsk /f, a format or imaging tool) keeps what it owed as a
    // waiting retry. The lock's own recovery, the removal monitor's access probe, queues a forced rebuild once
    // the volume is readable, and that supersedes the retry: one walk after the unlock. The "volume" is a
    // directory that does not exist until the unlock, so the production probe is released deterministically.
    [TestMethod]
    public void VolumeLock_DuringARecoveryWalk_KeepsTheLossOwedUntilTheUnlocksRebuild()
    {
        var root = Directory.CreateTempSubdirectory("lertaro-lock-").FullName;
        var drive = DriveMaintenanceHelper.NormalizeDrive(Path.Combine(root, "vol"));
        using var rig = new Rig();
        try
        {
            var removal = AttachLiveRemovalMonitor(rig, drive);
            rig.Maintenance.QueueDriveRebuild(drive); // a monitor's loss, drive idle: the recovery walk
            Assert.AreEqual(1, rig.Work.Count, "precondition: the recovery walk started");
            CustomEvent(removal, VolumeLock);         // the walk is stopped, the probe starts
            rig.Work.Run(0);                          // the stopped walk settles while the volume is locked
            Assert.IsTrue(rig.Maintenance.HasDelayedRebuild(drive), "the lock discharged the loss the walk was recovering");

            Directory.CreateDirectory(drive);          // the unlock: the root is readable again
            rig.Work.WaitForCount(2);                  // the probe's forced recovery
            Assert.IsFalse(rig.Maintenance.HasDelayedRebuild(drive), "the unlock's rebuild did not supersede the retry");
            Assert.AreEqual(2, CountAfterSettling(rig, 3), "the unlock cost more than the one recovery walk");
        }
        finally
        {
            rig.Lifetime.Cancel();
            Directory.Delete(root, recursive: true);
        }
    }

    // Why a removal request keeps what the drive owes: the removal's own forced rebuild only comes through the
    // registration that heard the request, and a status refresh that sees the drive absent (any status poll, or
    // another volume's arrival; a locked volume is not ready either) removes that registration. The re-insertion
    // waiter (TryRecoverDriveMonitor) and the unlock's access probe then bring nothing. The drive's only walk is
    // the refresh's restore on its return, which supersedes the kept retry, so a Stop of it keeps the loss owed.
    [TestMethod]
    [DataRow("removal")]
    [DataRow("lock")]
    public void RemovalAndAStatusRefreshWhileTheDriveIsAway_AStopOfTheReturnRestoreKeepsTheLoss(string kind)
    {
        var root = Directory.CreateTempSubdirectory("lertaro-away-").FullName;
        var drive = kind == "lock" ? DriveMaintenanceHelper.NormalizeDrive(Path.Combine(root, "vol")) : MountedDrive();
        using var rig = kind == "lock" ? new Rig() : new Rig(() => Selecting(drive));
        try
        {
            ReachWaitingRetryWithoutReadingTheVolume(rig, drive); // the drive owes a re-walk
            var removal = AttachLiveRemovalMonitor(rig, drive);
            if (kind == "lock")
            {
                CustomEvent(removal, VolumeLock);
                Assert.IsTrue(rig.Indexer.RemoveDriveMonitor(drive)); // RefreshDrivesInStatus while locked
                Directory.CreateDirectory(drive);                     // the unlock
            }
            else
            {
                Notify(removal, DeviceNotificationNative.DeviceQueryRemove);
                lock (rig.Indexer.LockObj) // the waiter checks under it
                {
                    Notify(removal, DeviceNotificationNative.DeviceRemoveComplete);
                    Assert.IsTrue(rig.Indexer.RemoveDriveMonitor(drive)); // RefreshDrivesInStatus: absent, cached
                }
            }
            Assert.AreEqual(1, CountAfterSettling(rig, 2), "precondition: the removal's own rebuild never comes");

            Assert.IsTrue(rig.Maintenance.QueueDriveRebuild(drive, forceRebuild: false)); // back: the refresh's restore
            Assert.IsTrue(rig.Maintenance.CancelDriveRebuild(drive));                     // the user's Stop
            rig.Work.Run(1);

            Assert.IsTrue(rig.Maintenance.HasDelayedRebuild(drive),
                "the removal took over the drive's owed re-walk, and a Stop of the only walk that recovers it discharged it");
        }
        finally
        {
            rig.Lifetime.Cancel();
            try { Directory.Delete(root, recursive: true); } catch { }
        }
    }

    // The other way the registration is replaced: a query-remove reaches a FAT32/exFAT drive's re-walk between
    // "built" and its hand-over, so the cancel stops nothing. The hand-over installs a new registration, which
    // never saw the request, and Replay asks for a re-walk for the recording the query-remove abandoned, parked
    // behind the still-pending rebuild. The removal then fails: the old registration is invalidated, so its
    // failure brings no forced rebuild, and the new one restores nothing. The parked re-walk is the only
    // recovery left, so the cancel keeps it.
    [TestMethod]
    public void RemovalFailsAfterTheCancelledRebuildHandedOver_TheReWalkIsStillOwed()
    {
        var drive = MountedDrive();
        using var rig = new Rig(() => Selecting(drive));
        var first = AttachLiveRemovalMonitor(rig, drive);
        rig.Maintenance.QueueDriveRebuild(drive);                 // a monitor's loss: the re-walk starts
        Assert.AreEqual(1, rig.Work.Count, "precondition: the re-walk started");

        Notify(first, DeviceNotificationNative.DeviceQueryRemove); // Safely remove: cancels it, past its last check
        var second = AttachLiveRemovalMonitor(rig, drive);         // its hand-over: EnsureMonitor installs a new one
        rig.Maintenance.QueueDriveRebuild(drive);                  // Replay: the recording was abandoned
        rig.Work.Run(0);                                           // the re-walk settles (here: before reading the volume)

        Notify(first, DeviceNotificationNative.DeviceQueryRemoveFailed); // the removal is vetoed
        Notify(second, DeviceNotificationNative.DeviceQueryRemoveFailed);

        Assert.IsTrue(rig.Work.Count > 1 || rig.Maintenance.HasDelayedRebuild(drive),
            "the re-walk owed for the abandoned recording was dropped, and the failed removal brought no rebuild either");
        rig.Lifetime.Cancel();
    }
    // The drive's live registration with the production removal monitor, wired as EnsureDriveMonitor wires it.
    private static DriveDeviceRemovalMonitor AttachLiveRemovalMonitor(Rig rig, string drive)
    {
        var registration = new DriveMonitorRegistration(new Nothing(), null);
        var removal = DriveMonitorFactory.CreateRemovalMonitor(rig.Indexer, drive, registration, rig.Lifetime.Token,
            rig.Maintenance.QueueDriveRebuild, d => rig.Maintenance.CancelDriveRebuild(d, removalRequested: true),
            d => rig.Maintenance.QueueDriveRebuildAfterRemoval(d));
        Assert.IsTrue(registration.ReplaceRemovalMonitor(removal));
        rig.Indexer.RegisterDriveMonitor(drive, registration);
        return removal;
    }

    private static void Notify(DriveDeviceRemovalMonitor monitor, int action) =>
        monitor.HandleNotification(IntPtr.Zero, IntPtr.Zero, action, IntPtr.Zero, 0);

    // Gives a timer continuation on the pool the chance to queue a rebuild, then reports the count.
    private static int CountAfterSettling(Rig rig, int unexpected)
    {
        SpinWait.SpinUntil(() => rig.Work.Count >= unexpected, TimeSpan.FromSeconds(2));
        return rig.Work.Count;
    }

    private static readonly Guid VolumeLock = new("50708874-c9af-11d1-8fef-00a0c9a06d32");   // GUID_IO_VOLUME_LOCK
    private static readonly Guid VolumeUnlock = new("9a8c3d68-d0cb-11d1-8fef-00a0c9a06d32"); // GUID_IO_VOLUME_UNLOCK

    private static void CustomEvent(DriveDeviceRemovalMonitor monitor, Guid guid)
    {
        var data = System.Runtime.InteropServices.Marshal.AllocHGlobal(24);
        try
        {
            System.Runtime.InteropServices.Marshal.StructureToPtr(guid, IntPtr.Add(data, 8), false);
            monitor.HandleNotification(IntPtr.Zero, IntPtr.Zero, DeviceNotificationNative.DeviceCustomEvent, data, 24u);
        }
        finally
        {
            System.Runtime.InteropServices.Marshal.FreeHGlobal(data);
        }
    }

    private sealed class Nothing : IDisposable
    {
        public void Dispose() { }
    }

    // A per-drive rebuild that a full rebuild cancelled settles after the full rebuild installed its new
    // lifetime token. Its quiet window is stamped with the token it started under, so it ends with that full
    // rebuild too.
    [TestMethod]
    public void QueueDriveRebuild_AfterAFullRebuildThatCancelledTheLastRebuild_DoesNotInheritTheQuietWindow()
    {
        var drive = FreeDriveLetter();
        var generation = new CancellationTokenSource();
        using var rig = new Rig(token: () => generation.Token);
        try
        {
            rig.Maintenance.QueueDriveRebuild(drive);   // per-drive rebuild, generation 1
            generation.Cancel();                        // a full rebuild starts, cancelling it...
            generation = new CancellationTokenSource(); // ...under a new lifetime token
            rig.Work.Run(0);                            // the cancelled rebuild settles

            rig.Maintenance.QueueDriveRebuild(drive);   // the full rebuild's request for the drive

            Assert.AreEqual(2, rig.Work.Count, "the request waited out a backoff from before the full rebuild");
        }
        finally
        {
            generation.Cancel();
        }
    }

    // A rebuild of the drive that starts after its index was dropped as unusable is the rebuild the drop asked
    // for: the flag does not outlive it and let a later, unrelated request skip its backoff.
    [TestMethod]
    public void DroppedUnusable_ARebuildThatStartedSince_KeepsTheNextRequestsBackoff()
    {
        using var rig = new Rig();
        var drive = FreeDriveLetter();
        lock (rig.Indexer.LockObj)
            rig.Indexer._leftUnusable.Add(drive);                                // the compactor dropped it
        Assert.IsTrue(rig.Maintenance.QueueDriveRebuild(drive, forceRebuild: true)); // a rebuild of it ran first
        rig.Work.Run(0);                                                             // and ended quietly

        rig.Maintenance.QueueDriveRebuild(drive); // a monitor's loss within that rebuild's wait

        Assert.AreEqual(1, rig.Work.Count, "a stale flag skipped the quiet-window backoff");
    }

    // A drive whose index the idle compactor just dropped as unusable serves nothing, so its rebuild does not
    // wait out a backoff meant for a drive that keeps losing changes while it serves: a waiting retry, or the
    // quiet window after its last rebuild. It starts now. (The compactor's side: UsnIndexerDurabilityExtensionsTests.)
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void QueueDriveRebuild_IndexDroppedAsUnusable_IsNotMadeToWaitOutTheBackoff(bool retryWaiting)
    {
        using var rig = new Rig();
        var drive = FreeDriveLetter();
        if (retryWaiting)
            ReachWaitingRetry(rig, drive);
        else
        {
            rig.Maintenance.QueueDriveRebuild(drive);
            rig.Work.Run(0); // ends quietly: a request within its wait would wait
        }
        var before = rig.Work.Count;
        lock (rig.Indexer.LockObj)
            rig.Indexer._leftUnusable.Add(drive); // CompactIdleDeltas dropped it

        rig.Maintenance.QueueDriveRebuild(drive); // and asked for its rebuild

        Assert.AreEqual(before + 1, rig.Work.Count, "the drive serves nothing and its rebuild waits");
        Assert.IsFalse(rig.Maintenance.HasDelayedRebuild(drive));
    }

    // The idle compactor drops the drive's index while a follow-up rebuild of it walks (after that rebuild
    // consumed any earlier drop) and asks for its rebuild, which is parked behind the running one. The drive
    // serves nothing, so that request neither uses up the flag nor waits out a backoff: the next rebuild runs
    // as soon as this one ends.
    [TestMethod]
    public void DroppedUnusableDuringAFollowUpsWalk_TheNextRebuildRunsAtOnce()
    {
        var drive = FreeDriveLetter();
        var duringTheWalk = false;
        Rig? self = null;
        using var rig = new Rig(token: () =>
        {
            if (duringTheWalk) // RebuildDrive reads the token for the walk, after its start
            {
                duringTheWalk = false;
                lock (self!.Indexer.LockObj)
                    self.Indexer._leftUnusable.Add(drive); // CompactIdleDeltas drops the index
                self.Maintenance.QueueDriveRebuild(drive);    // and asks for its rebuild
            }
            return self!.Lifetime.Token;
        });
        self = rig;
        Assert.IsTrue(rig.Maintenance.QueueDriveRebuild(drive, forceRebuild: false));
        rig.Maintenance.QueueDriveRebuild(drive);
        rig.Work.Run(0);
        Assert.AreEqual(2, rig.Work.Count, "precondition: the first follow-up runs at once");

        duringTheWalk = true;
        rig.Work.Run(1); // the follow-up, whose own follow-up would wait

        Assert.AreEqual(3, rig.Work.Count, "the drive serves nothing, and its rebuild was made to wait");
        Assert.IsFalse(rig.Maintenance.HasDelayedRebuild(drive));
    }

    // The same, with the drop and its request landing at the rebuild's end, after the walk. The end decides
    // under _pendingDriveRebuilds; it used to read the unusable flag under LockObj just before, so a request
    // parked between the two reads was decided with the stale flag and waited out the backoff. Staged by
    // holding _pendingDriveRebuilds while the follow-up runs to its end on another thread. If it is blocked
    // anywhere else instead, the test still passes on the fixed code and cannot fail falsely.
    [TestMethod]
    public void DroppedUnusableAsAFollowUpEnds_TheNextRebuildRunsAtOnce()
    {
        using var rig = new Rig();
        var drive = FreeDriveLetter();
        Assert.IsTrue(rig.Maintenance.QueueDriveRebuild(drive, forceRebuild: false));
        rig.Maintenance.QueueDriveRebuild(drive);
        rig.Work.Run(0);
        Assert.AreEqual(2, rig.Work.Count, "precondition: the first follow-up runs at once");

        Thread worker;
        Monitor.Enter(rig.Maintenance._pendingDriveRebuilds);
        try
        {
            worker = new Thread(() => rig.Work.Run(1)) { IsBackground = true };
            worker.Start();
            var settled = 0;
            var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(20);
            while (settled < 20 && DateTime.UtcNow < deadline)
            {
                settled = (worker.ThreadState & ThreadState.WaitSleepJoin) != 0 ? settled + 1 : 0;
                Thread.Sleep(25);
            }
            Assert.AreEqual(20, settled, "precondition: the follow-up reached its end's decision");

            lock (rig.Indexer.LockObj)
                rig.Indexer._leftUnusable.Add(drive); // CompactIdleDeltas drops the index
            rig.Maintenance.QueueDriveRebuild(drive);  // and asks for its rebuild: parked behind the running one
        }
        finally
        {
            Monitor.Exit(rig.Maintenance._pendingDriveRebuilds);
        }
        Assert.IsTrue(worker.Join(TimeSpan.FromSeconds(20)));

        Assert.IsFalse(rig.Maintenance.HasDelayedRebuild(drive), "the drive serves nothing, and its rebuild waits out the backoff");
        Assert.AreEqual(3, rig.Work.Count, "the parked rebuild did not run as soon as the running one ended");
    }

    // The same, end to end: the idle compaction that leaves the index unusable, while a retry waits.
    [TestMethod]
    public void CompactIdleDeltas_LeftUnusableWhileARetryWaits_RebuildsTheDriveNow()
    {
        var drive = MountedDrive();
        using var rig = new Rig(() => Selecting(drive));
        ReachWaitingRetryWithoutReadingTheVolume(rig, drive);
        var cacheDir = Directory.CreateTempSubdirectory("lertaro-tests-").FullName;
        var fixture = LiveIndexFixture.Build(drive, new[] { LiveIndexFixture.Root() });
        try
        {
            rig.Indexer._recordIndexes[drive] = fixture.Index;
            rig.Indexer._driveMetadata[drive] = new UsnIndexer.DriveRuntimeMetadata { FileSystemType = "exFAT" };
            var path = LocalDriveCacheLocator.GetCachePath(cacheDir, drive);
            AddChurn(fixture.Index, 0);
            Assert.AreEqual(1, rig.Indexer.CompactIdleDeltas(cacheDir, rig.Maintenance.QueueDriveRebuild), "precondition: the first write lands");
            File.Delete(path);               // a directory where the cache file was: the write cannot replace it,
            Directory.CreateDirectory(path); // and the reopen cannot open it
            AddChurn(fixture.Index, 100_000);

            rig.Indexer.CompactIdleDeltas(cacheDir, rig.Maintenance.QueueDriveRebuild);

            Assert.IsFalse(rig.Indexer._recordIndexes.ContainsKey(drive), "precondition: the unusable index was dropped");
            Assert.AreEqual(2, rig.Work.Count, "the drive has no index, and its rebuild waits on the retry's backoff");
            Assert.IsTrue(rig.Maintenance.CancelDriveRebuild(drive)); // so it never reads the volume
        }
        finally
        {
            rig.Indexer._recordIndexes.Remove(drive);
            try { fixture.Dispose(); } catch { }
            try { Directory.Delete(cacheDir, recursive: true); } catch { }
        }
    }

    // The catch-up save (#573's recovery) that leaves a journal drive's index unusable asks for its recovery
    // itself, and the idle pass then stays silent (the claim is spent). That request skips the backoff too: the
    // drive serves nothing, here inside the quiet window of its last rebuild.
    [TestMethod]
    public void CatchUpSaveLeavesTheIndexUnusable_ItsRebuildSkipsTheBackoff()
    {
        var cacheDir = Directory.CreateTempSubdirectory("lertaro-tests-").FullName;
        using var fixture = LiveIndexFixture.Build("C", new[] { LiveIndexFixture.Root() });
        using var rig = new Rig(() => Selecting("C"));
        try
        {
            // The drive's last rebuild ended a moment ago: a plain request now would wait out its quiet window.
            Assert.IsTrue(rig.Maintenance.QueueDriveRebuild("C", forceRebuild: false));
            Assert.IsTrue(rig.Maintenance.CancelDriveRebuild("C"));
            rig.Work.Run(0);
            Assert.IsFalse(rig.Maintenance.HasDelayedRebuild("C"), "precondition: nothing owed");

            lock (rig.Indexer.LockObj)
            {
                rig.Indexer._recordIndexes["C"] = fixture.Index;
                rig.Indexer._driveMetadata["C"] = new UsnIndexer.DriveRuntimeMetadata
                {
                    SourceKind = FileRecordSourceKind.LocalMft, IdKind = FileRecordIdKind.MftFrn,
                    FileSystemType = "NTFS", JournalId = 7, NextUsn = 100,
                };
            }
            Directory.CreateDirectory(LocalDriveCacheLocator.GetCachePath(cacheDir, "C")); // write and reopen both fail
            Assert.ThrowsExactly<ObjectDisposedException>(() =>
                rig.Indexer.SaveDrivesToCache(cacheDir, new() { ("C", 7UL, 150L) }, rig.Maintenance.QueueDriveRebuild),
                "precondition: the catch-up save left the index unusable");
            rig.Indexer.CompactIdleDeltas(cacheDir, rig.Maintenance.QueueDriveRebuild); // the next idle pass

            Assert.IsFalse(rig.Maintenance.HasDelayedRebuild("C"), "the drive serves nothing, and its rebuild waits out the backoff");
            Assert.AreEqual(2, rig.Work.Count, "the unusable index's rebuild did not start at once");
            Assert.IsTrue(rig.Maintenance.CancelDriveRebuild("C")); // so it never reads the volume
        }
        finally
        {
            lock (rig.Indexer.LockObj)
            {
                rig.Indexer._recordIndexes.Clear();
                rig.Indexer._driveMetadata.Clear();
            }
            try { Directory.Delete(cacheDir, recursive: true); } catch { }
        }
    }
    private static void AddChurn(LiveIndex index, int first) => index.Mutate((_, delta) =>
    {
        for (var i = first; i < first + UsnIndexerDurabilityExtensions.IdleCompactPendingThreshold; i++)
            DeltaLinkOps.AddLink(delta, (ulong)(i + 2), 1, $"churn{i}.txt", FileRecordFlags.None);
    });

    // A full rebuild walked the drive afresh, so the wait left by its last per-drive rebuild no longer applies:
    // the first request after the startup (the initializer's own recovery, say) runs at once.
    [TestMethod]
    public void QueueDriveRebuild_AfterAFullRebuild_DoesNotInheritTheQuietWindow()
    {
        var drive = FreeDriveLetter();
        var generation = new CancellationTokenSource();
        using var rig = new Rig(token: () => generation.Token);
        try
        {
            rig.Maintenance.QueueDriveRebuild(drive);
            rig.Work.Run(0); // ends quietly
            generation.Cancel();
            generation = new CancellationTokenSource(); // a full rebuild ran

            rig.Maintenance.QueueDriveRebuild(drive);

            Assert.AreEqual(2, rig.Work.Count, "the request waited out a backoff from before the full rebuild");
        }
        finally
        {
            generation.Cancel();
        }
    }

    // A plain request raised before a Stop is a recovery obligation, so it survives as a waiting retry, but it
    // never restarts the walk the user stopped at once, even behind a forced rebuild.
    [TestMethod]
    public void QueueDriveRebuild_RequestedBeforeAStop_DoesNotRerun()
    {
        using var rig = new Rig();
        var drive = FreeDriveLetter();

        Assert.IsTrue(rig.Maintenance.QueueDriveRebuild(drive, forceRebuild: true));
        rig.Maintenance.QueueDriveRebuild(drive);
        Assert.IsTrue(rig.Maintenance.CancelDriveRebuild(drive));
        rig.Work.Run(0);

        Assert.AreEqual(1, rig.Work.Count);
        Assert.IsFalse(rig.Maintenance.HasPendingRebuilds);
    }

    // A busy FAT32/exFAT drive keeps asking during each follow-up walk. A user's Stop landing while that walk
    // runs keeps the loss as a waiting retry (QueueDriveRebuild_RaisedAroundAStop_IsKeptAsAWaitingRetry); the
    // same click landing a moment after the walk ended found the waiting retry instead, and discarded it.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Stop_JustBeforeOrJustAfterTheWalkEnded_KeepsTheLossAsAWaitingRetry(bool stopAfterTheWalkEnded)
    {
        using var rig = new Rig();
        var drive = FreeDriveLetter();
        Assert.IsTrue(rig.Maintenance.QueueDriveRebuild(drive, forceRebuild: false));
        rig.Maintenance.QueueDriveRebuild(drive); // the monitor loses events during walk 0
        rig.Work.Run(0);
        Assert.AreEqual(2, rig.Work.Count, "precondition: the first follow-up runs at once");
        rig.Maintenance.QueueDriveRebuild(drive); // and again during walk 1

        if (!stopAfterTheWalkEnded)
            Assert.IsTrue(rig.Maintenance.CancelDriveRebuild(drive));
        rig.Work.Run(1);
        if (stopAfterTheWalkEnded)
            Assert.IsTrue(rig.Maintenance.CancelDriveRebuild(drive));

        Assert.AreEqual(2, rig.Work.Count, "the walk the user stopped started over at once");
        Assert.IsTrue(IsWaiting(rig, drive), "the Stop discarded the loss the waiting retry owed");
        rig.Time.Advance(FirstRetryDelay * 2);
        rig.Work.WaitForCount(3);
    }

    // A startup (a settings save, a client's InitializeOrLoadIndex) cancels the lifetime token and publishes a
    // new one, then walks every drive. A per-drive rebuild that carried a follow-up for a loss raised BEFORE
    // the startup unwinds once the new token is published, and its retry, linked to the new token, survived
    // the startup to walk the drive again. A loss raised after the startup began must keep its retry:
    // QueueDriveRebuild_RaisedAfterAFullRebuildWhileTheCancelledRebuildUnwinds_IsNotDropped.
    [TestMethod]
    public void StartupInterruptsARebuildCarryingAnOlderLoss_LeavesNoRetryForTheStartupToRepeat()
    {
        var drive = FreeDriveLetter();
        var generation = new CancellationTokenSource();
        var rebuilding = false;
        using var rig = new Rig(isRebuilding: () => rebuilding, token: () => generation.Token);
        try
        {
            Assert.IsTrue(rig.Maintenance.QueueDriveRebuild(drive, forceRebuild: false)); // per-drive rebuild
            rig.Maintenance.QueueDriveRebuild(drive);                                     // a loss before the startup
            rebuilding = true;                                                            // InitializeOrLoadIndex
            generation.Cancel();
            generation = new CancellationTokenSource();
            rig.Work.Run(0);                                                              // the stale rebuild unwinds
            rebuilding = false;                                                           // the startup walked the drive

            Assert.IsFalse(rig.Maintenance.HasDelayedRebuild(drive),
                "a retry survived the startup for a loss raised before it: one more whole-drive walk after the startup's own");
        }
        finally
        {
            generation.Cancel();
        }
    }

    // The engine's lifetime token is cancelled by a full rebuild (which covers the drive) and by Dispose.
    [TestMethod]
    public void LifetimeCancelled_WhileARetryWaits_RetryNeverRuns()
    {
        using var rig = new Rig();
        var drive = FreeDriveLetter();
        ReachWaitingRetry(rig, drive);

        rig.Lifetime.Cancel();
        rig.Time.Advance(FirstRetryDelay);

        Assert.AreEqual(2, rig.Work.Count);
        Assert.IsFalse(IsWaiting(rig, drive));
    }

    // A query-remove cancels the drive's rebuild through the same CancelDriveRebuild a Stop uses. That
    // cancellation must not swallow the recovery a failed removal asks for afterwards.
    [TestMethod]
    public void RemovalFailsAfterItCancelledTheRebuild_ForcedRebuildStillRuns()
    {
        using var rig = new Rig();
        var drive = FreeDriveLetter();

        Assert.IsTrue(rig.Maintenance.QueueDriveRebuild(drive, forceRebuild: false));
        rig.Maintenance.QueueDriveRebuild(drive);
        Assert.IsTrue(rig.Maintenance.CancelDriveRebuild(drive)); // query-remove
        rig.Maintenance.QueueDriveRebuildAfterRemoval(drive);     // query-remove-failed
        rig.Work.Run(0);

        Assert.AreEqual(2, rig.Work.Count);
    }

    // A rebuild asked for while the drive was unplugged is replayed by its re-insertion waiter, with the
    // arguments ArmRebuildForReinsertion is handed. If the volume's arrival has already started a restore of
    // that drive, the replay used to be refused as a duplicate. Both rebuilds here are cancelled before they
    // run, so neither reads the volume.
    [TestMethod]
    public void RebuildDriveIndex_ReplayedOnReinsertionWhileTheDriveRestores_RunsForcedAfterIt()
    {
        var drive = MountedDrive();
        using var rig = new Rig(() => Selecting(drive));

        Assert.IsTrue(rig.Maintenance.QueueDriveRebuild(drive, forceRebuild: false)); // the arrival's restore
        rig.Maintenance.RebuildDriveIndex(drive, followUpIfBusy: true);               // the waiter's replay
        rig.Lifetime.Cancel();
        rig.Work.Run(0);

        Assert.AreEqual(2, rig.Work.Count, "the replayed rebuild was refused as a duplicate");
    }

    // A mounted drive removed from configuration has nothing left for its retry to recover; the
    // disabled->enabled edge restores it if it is selected again. The drive is selected again before the delay
    // elapses, so a retry that survived the refresh would show up as a collapsed request.
    [TestMethod]
    public void RefreshDrivesInStatus_DriveNoLongerEnabled_CancelsItsRetry()
    {
        var drive = MountedDrive();
        var selected = true;
        using var rig = new Rig(() => selected ? Selecting(drive) : new MachineSettings());
        ReachWaitingRetryWithoutReadingTheVolume(rig, drive);

        selected = false;
        rig.Maintenance.RefreshDrivesInStatus();
        selected = true;
        rig.Time.Advance(FirstRetryDelay);

        Assert.AreEqual(1, rig.Work.Count, "the cancelled retry rebuilt the drive");
        Assert.IsFalse(IsWaiting(rig, drive));
    }

    // A drive deselected while it rebuilt gets no follow-up, plain or forced: the refresh drops its index, and
    // selecting it again restores it.
    [TestMethod]
    public void RebuildDrive_DriveDeselectedWhileItRebuilt_GetsNoFollowUp()
    {
        var drive = MountedDrive();
        var selected = true;
        using var rig = new Rig(() => selected ? Selecting(drive) : new MachineSettings());

        Assert.IsTrue(rig.Maintenance.QueueDriveRebuild(drive, forceRebuild: false));
        Assert.IsTrue(rig.Maintenance.CancelDriveRebuild(drive)); // keep it off the volume
        rig.Maintenance.QueueDriveRebuild(drive);                 // a plain follow-up that would survive the Stop
        rig.Maintenance.QueueDriveRebuildAfterRemoval(drive);     // and a forced one
        selected = false;
        rig.Work.Run(0);

        Assert.AreEqual(1, rig.Work.Count);
        Assert.IsFalse(rig.Maintenance.HasPendingRebuilds);
    }

    // Deselected while its retry waited, with no status refresh since to cancel it: when the delay elapses the
    // retry finds the drive deselected and does not rebuild it. The retry's own continuation is what lets the
    // drive go: until it has run, a request folds into the waiting retry; once it has, the next request starts
    // the only rebuild. Had the retry rebuilt the drive, every request would fold into that rebuild instead.
    [TestMethod]
    public void DelayedRetry_DriveDeselectedWhileItWaits_DoesNotRebuildIt()
    {
        var drive = MountedDrive();
        var selected = true;
        using var rig = new Rig(() => selected ? Selecting(drive) : new MachineSettings());
        ReachWaitingRetryWithoutReadingTheVolume(rig, drive);

        selected = false;
        rig.Time.Advance(FirstRetryDelay);

        Assert.IsTrue(SpinWait.SpinUntil(() => !IsWaiting(rig, drive), TimeSpan.FromSeconds(10)),
            "the retry still holds the drive: it is waiting, or it rebuilt the deselected drive");
        Assert.AreEqual(2, rig.Work.Count, "a deselected drive was rebuilt");
    }

    // The reverse: the drive is deselected and re-selected around the moment its retry is scheduled, so the
    // deselection's refresh had nothing to cancel. The re-selection's refresh restores the drive at once
    // instead of folding into a retry that may be minutes away.
    [TestMethod]
    public void RefreshDrivesInStatus_DriveReselectedWhileARetryWaits_RestoresItAtOnce()
    {
        var drive = MountedDrive();
        var selected = true;
        using var rig = new Rig(() => selected ? Selecting(drive) : new MachineSettings());
        Assert.IsTrue(rig.Maintenance.QueueDriveRebuild(drive, forceRebuild: false));
        Assert.IsTrue(rig.Maintenance.CancelDriveRebuild(drive)); // Stop
        rig.Maintenance.QueueDriveRebuild(drive);
        selected = false;
        rig.Maintenance.RefreshDrivesInStatus(); // deselected: no retry exists yet
        selected = true;
        rig.Work.Run(0); // the stopped walk ends and schedules the retry
        Assert.AreEqual(1, rig.Work.Count, "precondition: the retry is waiting");

        rig.Maintenance.RefreshDrivesInStatus(); // the re-selection's refresh

        Assert.AreEqual(2, rig.Work.Count, "the re-selected drive waited on the retry instead of being restored");
    }

    // #569's last-resort catch in FolderDriveMonitor.FlushPending asks for a re-walk when applying a change
    // throws. Raised while the drive's rebuild is queued but its walk recording not yet registered, that
    // request used to be refused as a duplicate. (Once the recording is registered, the request is left to it:
    // see FolderWalkRecorderTests.)
    [TestMethod]
    public void FolderMonitorFailsToApplyAChangeBeforeItsDrivesWalkRecordingRegisters_RerunsAfterIt()
    {
        using var rig = new Rig();
        var drive = FreeDriveLetter();
        using var asked = new ManualResetEventSlim();

        Assert.IsTrue(rig.Maintenance.QueueDriveRebuild(drive, forceRebuild: false));
        // Bound to the drive the way DriveMonitorFactory.EnsureMonitor binds it; the watcher itself never starts.
        // No walk recorder is registered for the drive, so RequestFolderReindex passes the request straight on.
        using (var monitor = new FolderDriveMonitor(Path.GetTempPath(), (_, _, _) => throw new IOException("The device is not ready."),
                   rig.Lifetime.Token, () => { rig.Indexer.RequestFolderReindex(drive, rig.Maintenance.QueueDriveRebuild); asked.Set(); }))
        {
            monitor.Schedule(WatcherChangeTypes.Created, Path.Combine(Path.GetTempPath(), "new-folder"));
            Assert.IsTrue(asked.Wait(TimeSpan.FromSeconds(10)), "precondition: the monitor asked for a re-walk");
        }
        rig.Work.Run(0);

        Assert.AreEqual(2, rig.Work.Count, "the monitor's request was neither run nor turned into a rerun");
    }

    // The pending check and the Add used to run under two lock acquisitions. A queue landing between them won
    // the Add, and this request fell into the duplicate branch without being recorded. The gap is held open
    // through isRebuilding, the only callback that runs before the Add. It is re-entrant on this thread, which
    // reaches the same state as another thread queueing between the two locks.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void QueueDriveRebuild_AnotherQueueWinsBetweenCheckAndAdd_StillRerunsAfterIt(bool afterRemoval)
    {
        var drive = FreeDriveLetter();
        Rig? rig = null;
        var interleaved = false;
        using var created = rig = new Rig(isRebuilding: () =>
        {
            if (!interleaved)
            {
                interleaved = true;
                Assert.IsTrue(rig!.Maintenance.QueueDriveRebuild(drive, forceRebuild: false), "the competing queue");
            }
            return false;
        });

        if (afterRemoval)
            rig.Maintenance.QueueDriveRebuildAfterRemoval(drive);
        else
            rig.Maintenance.QueueDriveRebuild(drive); // the monitor's request
        Assert.AreEqual(1, rig.Work.Count, "precondition: the competing rebuild is the only one queued");
        rig.Work.Run(0);

        Assert.AreEqual(2, rig.Work.Count, "the request was neither run nor turned into a follow-up");
    }

    // A mounted drive, so a cancelled rebuild settles as "cached" rather than arming a re-insertion waiter that
    // would cover the request by other means. Every rebuild of it is cancelled before it runs.
    private static string MountedDrive()
    {
        var drive = VolumeHelper.DetectIndexableLocalDrives().FirstOrDefault(d => VolumeHelper.GetVolumeId(d) != null);
        if (drive == null)
            Assert.Inconclusive("No mounted drive with a volume id.");
        return drive;
    }

    // A full rebuild cancels the lifetime token, which cancels a per-drive rebuild that is still unwinding
    // (TryLoadDriveFromCache, say, takes no token). The full rebuild completes and then asks for this drive:
    // the initializer's flushed "ended initialization with no monitor" request, or a request from the new
    // monitor it started. The stale rebuild is still pending, so the request becomes its follow-up, and must
    // not be discarded with the cancelled walk: it waits as a retry.
    [TestMethod]
    public void QueueDriveRebuild_RaisedAfterAFullRebuildWhileTheCancelledRebuildUnwinds_IsNotDropped()
    {
        var drive = MountedDrive();
        var generation = new CancellationTokenSource();
        using var rig = new Rig(() => Selecting(drive), token: () => generation.Token);

        Assert.IsTrue(rig.Maintenance.QueueDriveRebuild(drive, forceRebuild: false)); // per-drive rebuild, generation 1
        generation.Cancel();                                                          // a full rebuild starts...
        generation = new CancellationTokenSource();                                   // ...and completes
        rig.Maintenance.QueueDriveRebuild(drive);                                     // its request for this drive
        rig.Work.Run(0);                                                              // the stale rebuild unwinds

        Assert.AreEqual(1, rig.Work.Count);
        Assert.IsTrue(IsWaiting(rig, drive), "a request raised during the cancelled rebuild was dropped");
        generation.Cancel(); // so the retry never reads the volume
    }

    // A Stop cancels the walk, not the losses reported to it: a request made before or after the Stop is a
    // monitor's loss (or a recording's), which only a walk after it recovers. It survives the Stop as a
    // waiting retry: the user asked for that walk to stop, so the next one does not start at once.
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void QueueDriveRebuild_RaisedAroundAStop_IsKeptAsAWaitingRetry(bool beforeTheStop)
    {
        var drive = MountedDrive();
        using var rig = new Rig(() => Selecting(drive));

        Assert.IsTrue(rig.Maintenance.QueueDriveRebuild(drive, forceRebuild: false));
        if (beforeTheStop)
            rig.Maintenance.QueueDriveRebuild(drive);
        Assert.IsTrue(rig.Maintenance.CancelDriveRebuild(drive)); // Stop
        if (!beforeTheStop)
            rig.Maintenance.QueueDriveRebuild(drive);
        rig.Work.Run(0);

        Assert.AreEqual(1, rig.Work.Count, "the walk the user stopped started over at once");
        Assert.IsFalse(rig.Maintenance.HasPendingRebuilds);
        Assert.IsTrue(IsWaiting(rig, drive), "the request was dropped with the stopped walk");
    }

    // A per-drive rebuild hands its walk recording over inside RebuildDrive, while the drive is still pending.
    // A recording that lost events asks for one re-walk there, which used to be refused as a duplicate of the
    // very rebuild running it.
    [TestMethod]
    public void PerDriveHandOver_LostRecorder_ReWalkBecomesTheFollowUp()
    {
        using var rig = new Rig();
        var drive = FreeDriveLetter();
        using var build = new CancellationTokenSource();
        Assert.IsTrue(rig.Maintenance.QueueDriveRebuild(drive, forceRebuild: false));
        var recorder = new FolderWalkRecorder(drive, build.Token);
        recorder.MarkLost();
        FolderWalkRecorder.Keep(rig.Indexer, drive, recorder);

        FolderWalkRecorder.Replay(rig.Indexer, drive, build.Token, rig.Maintenance.QueueDriveRebuild); // EnsureMonitor
        rig.Work.Run(0);

        Assert.AreEqual(2, rig.Work.Count, "the hand-over's re-walk was refused as a duplicate of the rebuild running it");
    }

    // SettleFailedBuild raises the re-walk a live folder monitor left to the build from inside RebuildDrive, so
    // the drive is still pending then too. The drive has to be mounted for SettleFailedBuild to raise it, and a
    // mounted drive's rebuild cannot run here (it would read the volume), so that rebuild is stopped before it
    // runs: the follow-up it was asked for survives the Stop as a waiting retry.
    [TestMethod]
    public void SettleFailedBuild_DeferredReWalkRaisedInsideTheFailingRebuild_BecomesTheFollowUp()
    {
        var drive = MountedDrive();
        using var rig = new Rig(() => Selecting(drive));
        rig.Indexer.Status.Drives.Add(new UsnIndexer.DriveIndexStatus { Drive = drive, State = "ready", Enabled = true });
        using var build = new CancellationTokenSource();
        Assert.IsTrue(rig.Maintenance.QueueDriveRebuild(drive, forceRebuild: false));
        FolderWalkRecorder.Keep(rig.Indexer, drive, new FolderWalkRecorder(drive, build.Token));
        rig.Indexer.RequestFolderReindex(drive, _ => Assert.Fail("precondition: the request was left to the rebuild"));

        DriveArrivalRecovery.SettleFailedBuild(rig.Indexer, drive, wasCancelled: false, build.Token, rig.Lifetime.Token,
            null, rig.Maintenance.QueueDriveRebuild);
        Assert.IsTrue(rig.Maintenance.CancelDriveRebuild(drive)); // Stop
        rig.Work.Run(0);

        Assert.AreEqual(1, rig.Work.Count);
        Assert.IsTrue(IsWaiting(rig, drive), "the deferred re-walk was raised into its own pending rebuild and refused");
    }

}
