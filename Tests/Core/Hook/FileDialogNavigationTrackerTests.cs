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
        tracker.NoteDialogSeen(Dialog, true, () => throw new AssertFailedException("No read on first sighting"));
        Assert.AreEqual(@"C:\Old", tracker.LastActiveExplorerPath);
    }

    [TestMethod]
    public void ReturningFromProvider_RefreshesLastActiveExplorerPathEvenWithoutAPoll()
    {
        var tracker = new FileDialogNavigationTracker();
        tracker.SetLastActiveExplorerPath(@"C:\Old");
        tracker.NoteDialogSeen(Dialog, false);
        tracker.NoteDialogSeen(Dialog, true, () => @"D:\Current");
        Assert.AreEqual(@"D:\Current", tracker.LastActiveExplorerPath);
    }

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
        tracker.NoteDialogSeen(Dialog, true, () => null);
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
