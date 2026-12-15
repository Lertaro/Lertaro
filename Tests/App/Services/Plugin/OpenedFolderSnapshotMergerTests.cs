using Lertaro.App.Services.Plugin;

namespace Lertaro.App.Tests.Services.Plugin;

[TestClass]
public sealed class OpenedFolderSnapshotMergerTests
{
    private static readonly IntPtr First = new(0x100);
    private static readonly IntPtr Second = new(0x200);
    private static readonly IntPtr Third = new(0x300);

    private static OpenedFolderSnapshotMerger.Entry Entry(string path, IntPtr hwnd) => new(path, hwnd);

    [TestMethod]
    public void ReportedWindows_ReplaceTheirPreviousEntries()
    {
        var existing = new[] { Entry(@"C:\Old", First), Entry(@"C:\Other", Second) };
        var reported = new[] { Entry(@"D:\New", First) };

        var merged = OpenedFolderSnapshotMerger.Merge(existing, reported, _ => true);

        Assert.HasCount(2, merged);
        Assert.AreEqual(@"D:\New", merged[0].Path);
        Assert.AreEqual(First, merged[0].WindowHandle);
        Assert.AreEqual(@"C:\Other", merged[1].Path);
        Assert.AreEqual(Second, merged[1].WindowHandle);
    }

    [TestMethod]
    public void EmptyReport_KeepsAliveWindowsAndDropsClosedOnes()
    {
        var existing = new[] { Entry(@"C:\StillOpen", First), Entry(@"C:\Closed", Second) };

        var merged = OpenedFolderSnapshotMerger.Merge(existing, Array.Empty<OpenedFolderSnapshotMerger.Entry>(),
            hwnd => hwnd == First);

        Assert.HasCount(1, merged);
        Assert.AreEqual(@"C:\StillOpen", merged[0].Path);
        Assert.AreEqual(First, merged[0].WindowHandle);
    }

    // A collector that timed out omits its windows from the report while those windows are still open.
    [TestMethod]
    public void WindowsMissingFromOneReport_AreAppendedAfterReportedOnes()
    {
        var existing = new[] { Entry(@"C:\TimedOut", First), Entry(@"C:\AlsoOpen", Second) };
        var reported = new[] { Entry(@"D:\Answered", Third) };

        var merged = OpenedFolderSnapshotMerger.Merge(existing, reported, _ => true);

        Assert.HasCount(3, merged);
        Assert.AreEqual(@"D:\Answered", merged[0].Path);
        Assert.AreEqual(@"C:\TimedOut", merged[1].Path);
        Assert.AreEqual(@"C:\AlsoOpen", merged[2].Path);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(256)]
    public void TwoConsecutiveMisses_ExpireEntryEvenWhenWindowStillExists(int handle)
    {
        var reported = new[] { Entry(@"C:\Open", new IntPtr(handle)) };
        var firstMiss = OpenedFolderSnapshotMerger.Merge(reported, [], _ => true);
        Assert.HasCount(1, firstMiss);
        Assert.IsEmpty(OpenedFolderSnapshotMerger.Merge(firstMiss, [], _ => true));

        var refreshed = OpenedFolderSnapshotMerger.Merge(firstMiss, reported, _ => true);
        Assert.HasCount(1, OpenedFolderSnapshotMerger.Merge(refreshed, [], _ => true));
    }

    [TestMethod]
    public void MultipleFoldersOfOneWindow_AreReplacedTogether()
    {
        var existing = new[] { Entry(@"C:\OldTab", First), Entry(@"C:\OldPanel", First) };
        var reported = new[] { Entry(@"D:\ActiveTab", First), Entry(@"D:\OtherPanel", First) };

        var merged = OpenedFolderSnapshotMerger.Merge(existing, reported, _ => true);

        CollectionAssert.AreEqual(new[] { @"D:\ActiveTab", @"D:\OtherPanel" }, merged.Select(entry => entry.Path).ToArray());
    }

    [TestMethod]
    public void ZeroHandleEntry_IsKeptWhenNotReported()
    {
        var existing = new[] { Entry(@"C:\NoHandle", IntPtr.Zero) };

        var merged = OpenedFolderSnapshotMerger.Merge(existing, Array.Empty<OpenedFolderSnapshotMerger.Entry>(), _ => false);

        Assert.HasCount(1, merged);
        Assert.AreEqual(@"C:\NoHandle", merged[0].Path);
    }

    [TestMethod]
    public void DistinctPaths_CollapseDuplicatesIgnoringCaseAndPreserveOrder()
    {
        var entries = new[]
        {
            Entry(@"C:\Same", First),
            Entry(@"D:\Other", Second),
            Entry(@"c:\same", Third)
        };

        var paths = OpenedFolderSnapshotMerger.DistinctPaths(entries);

        CollectionAssert.AreEqual(new[] { @"C:\Same", @"D:\Other" }, paths);
    }
}
