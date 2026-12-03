using Lertaro.Core.Indexer.NetworkDrive;
using Lertaro.Core.Indexer.NetworkDrive.Scheduling;
using Lertaro.Core.IndexV2.Persistence;

namespace Lertaro.Core.Tests.Indexer.NetworkDrive.Scheduling;

[TestClass]
[DoNotParallelize]
public sealed class NetworkIndexLifetimeTests
{
    [TestMethod]
    [DataRow("cancel", "cached")]
    [DataRow("progress", "error")]
    [DataRow("save", "error")]
    public void RefreshFailureAfterOpeningSnapshot_ReleasesItsMapping(string failure, string expectedState)
    {
        using var files = new ScanFiles();
        using var cancellation = new CancellationTokenSource();
        var finalProgressReached = false;
        var lastState = "";

        DriveRefreshRunner.RefreshDrive(files.Root, cancellation.Token,
            (_, state, items, _) =>
            {
                lastState = state;
                if (state != "indexing" || items != 1) return;
                // This small scan has no periodic progress callback. Its final callback runs after
                // NetworkIndex.Build opened the snapshot, before ownership transfers to the cache.
                finalProgressReached = true;
                switch (failure)
                {
                    case "cancel": cancellation.Cancel(); break;
                    case "progress": throw new IOException("Progress subscriber failed.");
                    case "save": File.SetAttributes(files.Cache, FileAttributes.ReadOnly); break;
                }
            },
            _ => null,
            (_, _, _, _) => Assert.Fail("A one-file scan needs no checkpoint."),
            (_, index) =>
            {
                index.Dispose();
                Assert.Fail("A failed refresh must not publish its index.");
            },
            _ => { });

        Assert.IsTrue(finalProgressReached);
        Assert.AreEqual(expectedState, lastState);
        File.SetAttributes(files.Cache, FileAttributes.Normal);
        Assert.IsFalse(File.Exists(files.Cache + ".tmp"), "Failed writes must remove their temporary snapshot.");
        using (var snapshot = Snapshot.Open(files.Cache))
        {
            Assert.AreEqual(2, snapshot.Count);
            Assert.IsFalse(snapshot.IsComplete);
        }
        // Windows refuses to shrink a mapped file even after its FileStream handle has closed.
        // No GC here: cancellation and errors must release the view before this method returns.
        using var file = new FileStream(files.Cache, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        file.SetLength(0);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CompletedRefresh_TransfersALiveIndexToTheCache(bool subscriberThrows)
    {
        using var files = new ScanFiles();
        NetworkIndex? received = null;
        try
        {
            DriveRefreshRunner.RefreshDrive(files.Root, CancellationToken.None,
                (_, _, _, _) => { }, _ => null, (_, _, _, _) => { },
                (_, index) =>
                {
                    received = index;
                    if (subscriberThrows) throw new IOException("Notification failed after cache adoption.");
                }, _ => { });

            Assert.IsNotNull(received);
            Assert.IsTrue(received.IsComplete);
            Assert.AreEqual(1, received.Count);
            Assert.AreEqual(2, received.ToStore().Records.Count);
        }
        finally { received?.Dispose(); }

        using var file = new FileStream(files.Cache, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        file.SetLength(0);
    }

    [TestMethod]
    public void CancellationBeforeFinalWrite_DoesNotCreateAnotherSnapshot()
    {
        using var files = new ScanFiles();
        using var cancellation = new CancellationTokenSource();
        var lastState = "";
        DriveRefreshRunner.RefreshDrive(files.Root, cancellation.Token,
            (_, state, _, _) => lastState = state, _ => null, (_, _, _, _) => { },
            (_, index) =>
            {
                index.Dispose();
                Assert.Fail("Cancelled scan was published.");
            }, _ => cancellation.Cancel());

        Assert.AreEqual("cached", lastState);
        Assert.IsFalse(File.Exists(files.Cache));
        Assert.IsFalse(File.Exists(files.Cache + ".tmp"));
    }

    private sealed class ScanFiles : IDisposable
    {
        internal string Root { get; } = Directory.CreateTempSubdirectory("lertaro-index-lifetime-").FullName;
        internal string Cache => NetworkDriveCacheLocator.GetCachePath(Root);

        internal ScanFiles() => File.WriteAllText(Path.Combine(Root, "entry.txt"), "content");

        public void Dispose()
        {
            foreach (var suffix in new[] { "", ".tmp", ".bak", ".uncaptured" })
            {
                var path = Cache + suffix;
                if (!File.Exists(path)) continue;
                File.SetAttributes(path, FileAttributes.Normal);
                try { File.Delete(path); } catch (IOException) { }
            }
            Directory.Delete(Root, recursive: true);
        }
    }
}
