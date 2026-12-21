using Lertaro.Core.Hook;

namespace Lertaro.Core.Tests.Hook;

[TestClass]
public sealed class ExplorerTrackerTests
{
    private static readonly IntPtr Dialog = new(0x1000);
    private static readonly IntPtr OtherDialog = new(0x2000);

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    public void PublishCurrentState_UnreadableDialogClearsMirrorPathButKeepsProvider(string? path)
    {
        using var tracker = new ExplorerTracker();
        using var mirror = new ExplorerTracker();
        tracker.UpdatePath(@"C:\Provider", false, isDialog: false);
        tracker.ActiveHwnd = Dialog;
        tracker.IsActiveWindowDialog = true;
        tracker.LastPath = path;
        var captured = new List<(string, bool)>();
        tracker.OnPathCaptured += (value, desktop, dialog) =>
        {
            captured.Add((value, dialog));
            mirror.UpdatePath(value, desktop, dialog);
        };

        tracker.PublishCurrentState();

        CollectionAssert.AreEqual(new[] { (@"C:\Provider", false), (string.Empty, true) }, captured);
        Assert.AreEqual(string.Empty, mirror.ActivePath);
        Assert.AreEqual(@"C:\Provider", mirror.LastActiveExplorerPath);
    }

    [TestMethod]
    public void RememberedDialogPath_IsKeptPerDialogWindow()
    {
        using var tracker = new ExplorerTracker();
        tracker.RememberDialogPath(Dialog, @"C:\First");
        tracker.RememberDialogPath(OtherDialog, @"D:\Second");

        Assert.AreEqual(@"C:\First", tracker.GetRememberedDialogPath(Dialog));
        Assert.AreEqual(@"D:\Second", tracker.GetRememberedDialogPath(OtherDialog));
        Assert.IsNull(tracker.GetRememberedDialogPath(new IntPtr(0x3000)));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void PublishCurrentState_DesktopTargetDoesNotReplaceDialogScopeOrPreviousFolder(bool dialogRecognized)
    {
        using var tracker = new ExplorerTracker();
        using var mirror = new ExplorerTracker();
        mirror.UpdatePath(@"Z:\Reports", false);
        mirror.ActiveHwnd = Dialog;
        mirror.IsActiveWindowDialog = dialogRecognized;
        tracker.IsDesktop = true;
        tracker.ActivateDialog(Dialog);
        tracker.IsActiveWindowDialog = true;
        tracker.LastPath = @"C:\Dialog";
        tracker.OnPathCaptured += (value, desktop, dialog) => mirror.UpdatePath(value, desktop, dialog);

        tracker.PublishCurrentState();

        Assert.IsNotNull(tracker.DialogDesktopPath);
        Assert.AreEqual(tracker.DialogDesktopPath, mirror.LastActiveExplorerPath);
        Assert.AreEqual(@"C:\Dialog", mirror.ActivePath);
        mirror.ActiveHwnd = OtherDialog;
        Assert.AreEqual(@"Z:\Reports", mirror.LastActiveExplorerPath);
    }

    [TestMethod]
    public void UpdatePath_DesktopDoesNotReplaceTheLastBrowsedFolder()
    {
        using var tracker = new ExplorerTracker();
        tracker.UpdatePath(@"Z:\Reports", isDesktop: false);
        tracker.UpdatePath(@"C:\Users\Me\Desktop", isDesktop: true);
        Assert.AreEqual(@"Z:\Reports", tracker.LastActiveExplorerPath);
        Assert.AreEqual(@"C:\Users\Me\Desktop", tracker.ActivePath);
    }

    [TestMethod]
    public void UpdatePath_ForDialog_RemembersItsPathWithoutBecomingFileManagerPath()
    {
        using var tracker = new ExplorerTracker();
        tracker.ActiveHwnd = Dialog;
        tracker.IsActiveWindowDialog = true;

        tracker.UpdatePath(@"C:\DialogFolder", false, isDialog: true);

        Assert.AreEqual(@"C:\DialogFolder", tracker.GetRememberedDialogPath(Dialog));
        Assert.IsNull(tracker.LastActiveExplorerPath);
    }

    [TestMethod]
    public void UpdatePath_ForFileManager_DoesNotBecomeTheDialogFallback()
    {
        using var tracker = new ExplorerTracker();
        tracker.ActiveHwnd = Dialog;
        tracker.IsActiveWindowDialog = true;

        tracker.UpdatePath(@"C:\FileManagerFolder", false, isDialog: false);

        Assert.IsNull(tracker.GetRememberedDialogPath(Dialog));
    }

    [TestMethod]
    public void EmptyOrZeroDialogPath_DoesNotEraseRememberedPath()
    {
        using var tracker = new ExplorerTracker();
        tracker.RememberDialogPath(Dialog, @"C:\Known");

        tracker.RememberDialogPath(Dialog, string.Empty);
        tracker.RememberDialogPath(IntPtr.Zero, @"D:\Ignored");

        Assert.AreEqual(@"C:\Known", tracker.GetRememberedDialogPath(Dialog));
    }

    [TestMethod]
    public void RememberedDialogPaths_StayBoundedByDroppingDeadWindows()
    {
        using var tracker = new ExplorerTracker();
        tracker.WindowIsAlive = _ => false;

        for (var index = 1; index <= 20; index++)
            tracker.RememberDialogPath(new IntPtr(0x5000 + index), $@"C:\Folder{index}");

        Assert.IsNull(tracker.GetRememberedDialogPath(new IntPtr(0x5001)));
        Assert.AreEqual(@"C:\Folder20", tracker.GetRememberedDialogPath(new IntPtr(0x5014)));
    }
}
