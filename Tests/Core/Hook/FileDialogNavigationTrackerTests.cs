using Lertaro.Core.Hook;

namespace Lertaro.Core.Tests.Hook;

[TestClass]
public sealed class FileDialogNavigationTrackerTests
{
    private static readonly IntPtr Dialog = new(0x1000);

    [TestMethod]
    public void FirstSighting_DoesNotReadProvider()
    {
        var tracker = new FileDialogNavigationTracker();
        tracker.SetLastActiveExplorerPath(@"C:\Old");
        Assert.IsNull(tracker.NoteDialogSeen(Dialog, true, () => throw new AssertFailedException("No read on first sighting")));
        Assert.AreEqual(@"C:\Old", tracker.LastActiveExplorerPath);
    }

    [TestMethod]
    public void DesktopReturn_FollowsOnlyOnDirectReactivationAndKeepsTheBrowsedFolder()
    {
        const string desktop = @"D:\Redirected\Desktop";
        var tracker = new FileDialogNavigationTracker();
        tracker.SetLastActiveExplorerPath(@"Z:\Work");

        Assert.IsNull(tracker.NoteDialogSeen(Dialog, false, desktopPath: desktop));
        var folder = tracker.NoteDialogSeen(Dialog, false, desktopPath: desktop);
        Assert.AreEqual(desktop + "\\", FileDialogNavigationTracker.FollowTarget(folder, @"C:\Home", enabled: true));
        Assert.IsNull(FileDialogNavigationTracker.FollowTarget(folder, desktop, enabled: true));
        Assert.IsNull(FileDialogNavigationTracker.FollowTarget(folder, @"C:\Home", enabled: false));
        Assert.AreEqual(@"Z:\Work", tracker.LastActiveExplorerPath);
        Assert.IsNull(tracker.NoteDialogSeen(Dialog, false));
    }

    [TestMethod]
    public void ReturningFromProvider_RefreshesLastActiveExplorerPathEvenWithoutAPoll()
    {
        var tracker = new FileDialogNavigationTracker();
        tracker.SetLastActiveExplorerPath(@"C:\Old");
        tracker.NoteDialogSeen(Dialog, false);
        Assert.AreEqual(@"D:\Current", tracker.NoteDialogSeen(Dialog, true, () => @"D:\Current"));
        Assert.AreEqual(@"D:\Current", tracker.LastActiveExplorerPath);
        Assert.IsNull(tracker.NoteDialogSeen(Dialog, false));
    }

    [TestMethod]
    public void ChangedFolder_FollowsOncePerDialogEvenAfterAnInterveningApp()
    {
        var tracker = new FileDialogNavigationTracker();
        var other = new IntPtr(0x2000);
        tracker.NoteDialogSeen(Dialog, false);
        tracker.NoteDialogSeen(other, false);
        tracker.SetLastActiveExplorerPath(@"Z:\Work");
        Assert.AreEqual(@"Z:\Work", tracker.NoteDialogSeen(Dialog, false));
        Assert.IsNull(tracker.NoteDialogSeen(Dialog, false));
        Assert.AreEqual(@"Z:\Work", tracker.NoteDialogSeen(other, false));
        tracker.SetLastActiveExplorerPath(@"z:\Work\");
        Assert.IsNull(tracker.NoteDialogSeen(other, false));
    }

    [TestMethod]
    public void DisabledFollow_StillRefreshesQuickSwitchAndDoesNotReplayOnEnable()
    {
        var tracker = new FileDialogNavigationTracker();
        tracker.NoteDialogSeen(Dialog, false);
        var folder = tracker.NoteDialogSeen(Dialog, true, () => @"D:\Current");
        Assert.IsNull(FileDialogNavigationTracker.FollowTarget(folder, @"C:\Home", enabled: false));
        Assert.AreEqual(@"D:\Current", tracker.LastActiveExplorerPath);
        Assert.IsNull(tracker.NoteDialogSeen(Dialog, false));
        Assert.AreEqual(@"D:\Current", tracker.NoteDialogSeen(Dialog, true, () => @"D:\Current"));
    }

    [TestMethod]
    [DataRow(@"Z:\Work.2026", @"C:\Old", @"Z:\Work.2026\")]
    [DataRow(@"\\nas\share\Docs\", null, @"\\nas\share\Docs\")]
    [DataRow(@"Z:\", @"C:\", @"Z:\")]
    [DataRow(@"C:\Work", @"c:\WORK\", null)]
    [DataRow("shell:Downloads", @"C:\Old", null)]
    [DataRow("relative", null, null)]
    [DataRow(null, null, null)]
    public void FollowTarget_OnlyNavigatesToAnotherAbsoluteFolder(string? folder, string? current, string? expected) => Assert.AreEqual(expected, FileDialogNavigationTracker.FollowTarget(folder, current, enabled: true));

    [TestMethod]
    public void NonProviderActivation_DoesNotReadUnrelatedHostOrChangePath()
    {
        var tracker = new FileDialogNavigationTracker();
        tracker.SetLastActiveExplorerPath(@"C:\Old");
        tracker.NoteDialogSeen(Dialog, false);
        tracker.SetLastActiveExplorerPath(@"c:\OLD");
        tracker.NoteDialogSeen(Dialog, false, () => throw new AssertFailedException("Must not read an unrelated host"));
        Assert.AreEqual(@"C:\Old", tracker.LastActiveExplorerPath);
    }

    [TestMethod]
    public void FailedFreshRead_PreservesLastKnownPath()
    {
        var tracker = new FileDialogNavigationTracker();
        tracker.SetLastActiveExplorerPath(@"C:\Known");
        tracker.NoteDialogSeen(Dialog, false);
        Assert.AreEqual(@"C:\Known", tracker.NoteDialogSeen(Dialog, true, () => null));
        Assert.AreEqual(@"C:\Known", tracker.LastActiveExplorerPath);
    }

    [TestMethod]
    public void SecondDialog_AndClearedTracker_AreFirstSightings()
    {
        var tracker = new FileDialogNavigationTracker();
        tracker.NoteDialogSeen(Dialog, true, () => throw new AssertFailedException("No read on first sighting"));
        tracker.SetLastActiveExplorerPath(@"D:\Changed");
        tracker.NoteDialogSeen(new IntPtr(0x2000), true,
            () => throw new AssertFailedException("A second dialog is also a first sighting"));
        tracker.Clear();
        Assert.IsNull(tracker.LastActiveExplorerPath);
        tracker.SetLastActiveExplorerPath(@"C:\NewSession");
        tracker.NoteDialogSeen(Dialog, true,
            () => throw new AssertFailedException("Clear forgets which dialogs were seen"));
    }
}
