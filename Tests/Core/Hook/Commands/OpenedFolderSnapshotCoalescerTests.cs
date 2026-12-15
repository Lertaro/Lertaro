using Lertaro.Core.Hook.Commands;

namespace Lertaro.Core.Tests.Hook.Commands;

[TestClass]
public sealed class OpenedFolderSnapshotCoalescerTests
{
    [TestMethod]
    public void RequestsDuringBuild_RunExactlyOneFollowUpBuild()
    {
        using var started = new ManualResetEventSlim(false);
        using var release = new ManualResetEventSlim(false);
        using var followUpDone = new ManualResetEventSlim(false);
        var runs = 0;
        var coalescer = new OpenedFolderSnapshotCoalescer(() =>
        {
            if (Interlocked.Increment(ref runs) == 1)
            {
                started.Set();
                release.Wait(TimeSpan.FromSeconds(5));
            }
            else
            {
                followUpDone.Set();
            }
        }, _ => { });

        coalescer.Request();
        Assert.IsTrue(started.Wait(TimeSpan.FromSeconds(5)));
        coalescer.Request();
        coalescer.Request();
        coalescer.Request();
        release.Set();

        Assert.IsTrue(followUpDone.Wait(TimeSpan.FromSeconds(5)));
        Thread.Sleep(100);
        Assert.AreEqual(2, Volatile.Read(ref runs));
    }

    [TestMethod]
    public void RequestRacingWithPublishCompletion_AlwaysStartsAnotherBuild()
    {
        const int iterations = 100;
        using var finishing = new Barrier(2);
        using var done = new ManualResetEventSlim();
        var runs = 0;
        var coalescer = new OpenedFolderSnapshotCoalescer(() =>
        {
            if (Interlocked.Increment(ref runs) <= iterations)
                finishing.SignalAndWait(TimeSpan.FromSeconds(5));
            else
                done.Set();
        }, _ => { });

        coalescer.Request();
        for (var i = 0; i < iterations; i++)
        {
            Assert.IsTrue(finishing.SignalAndWait(TimeSpan.FromSeconds(5)), $"Missing build {i + 1}");
            coalescer.Request();
        }

        Assert.IsTrue(done.Wait(TimeSpan.FromSeconds(5)));
        Assert.AreEqual(iterations + 1, Volatile.Read(ref runs));
    }

    [TestMethod]
    public void RequestAfterBuildCompleted_StartsANewBuild()
    {
        var runs = 0;
        var coalescer = new OpenedFolderSnapshotCoalescer(() => Interlocked.Increment(ref runs), _ => { });

        coalescer.Request();
        Assert.IsTrue(SpinWait.SpinUntil(() => Volatile.Read(ref runs) == 1, TimeSpan.FromSeconds(5)));
        coalescer.Request();

        Assert.IsTrue(SpinWait.SpinUntil(() => Volatile.Read(ref runs) == 2, TimeSpan.FromSeconds(5)));
    }

    [TestMethod]
    public void BuildFailure_IsReportedAndPendingRequestStillRuns()
    {
        using var started = new ManualResetEventSlim(false);
        using var release = new ManualResetEventSlim(false);
        using var followUpDone = new ManualResetEventSlim(false);
        var runs = 0;
        var errors = 0;
        var coalescer = new OpenedFolderSnapshotCoalescer(() =>
        {
            if (Interlocked.Increment(ref runs) == 1)
            {
                started.Set();
                release.Wait(TimeSpan.FromSeconds(5));
                throw new InvalidOperationException("collector fault");
            }
            followUpDone.Set();
        }, _ => Interlocked.Increment(ref errors));

        coalescer.Request();
        Assert.IsTrue(started.Wait(TimeSpan.FromSeconds(5)));
        coalescer.Request();
        release.Set();

        Assert.IsTrue(followUpDone.Wait(TimeSpan.FromSeconds(5)));
        Assert.AreEqual(1, Volatile.Read(ref errors));
        Assert.AreEqual(2, Volatile.Read(ref runs));
    }
}
