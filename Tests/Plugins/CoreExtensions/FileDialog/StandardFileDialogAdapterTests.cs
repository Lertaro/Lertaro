using Lertaro.Plugins.CoreExtensions.FileDialog;
using Lertaro.PluginSdk;

namespace Lertaro.Plugins.CoreExtensions.Tests.FileDialog;

// This probe decides whether the inline card hides files, so it is pinned against the control shapes measured
// off live dialogs: an Open/Save dialog carries the shell's file-name ComboBoxEx32 #1148 (whose own child Edit
// repeats that same id), a FOS_PICKFOLDERS picker has no #1148 at all and puts a plain Edit #1152 in that slot.
// Real windows, because the probe reads real Win32 class names and dialog control ids.
[TestClass]
[DoNotParallelize]
public sealed class StandardFileDialogAdapterTests
{
    private Action<string, LogLevel>? _previousLogAction;
    private readonly List<string> _logs = [];

    [TestInitialize]
    public void CaptureLogs()
    {
        _previousLogAction = Logger.LogAction;
        Logger.LogAction = (message, level) =>
        {
            lock (_logs) _logs.Add($"{level}: {message}");
        };
    }

    [TestCleanup]
    public void RestoreLogs() => Logger.LogAction = _previousLogAction;

    private bool Logged(string fragment) => _logs.Exists(line => line.Contains(fragment, StringComparison.Ordinal));

    [TestMethod]
    [DataRow("Open")]
    [DataRow("打印")]
    [DataRow("Print")]
    public void TheOpenDialogShapeTakesFiles(string title)
    {
        var adapter = new StandardFileDialogAdapter();
        using var dialog = FakeCommonDialog.WithNameCombo();
        dialog.SetTitle(title);

        Assert.IsTrue(adapter.CanHandle(dialog.Hwnd, "#32770", "notepad"));
        Assert.IsFalse(adapter.TargetIsFolderOnly);
    }

    [TestMethod]
    public void TheBrowseForFolderShapeTakesOnlyFolders()
    {
        var adapter = new StandardFileDialogAdapter();
        using var dialog = FakeCommonDialog.WithFolderEdit();

        Assert.IsTrue(adapter.CanHandle(dialog.Hwnd, "#32770", "someapp"));
        Assert.IsTrue(adapter.TargetIsFolderOnly);
    }

    // The probe asks both halves of its question on purpose: a frame that has no #1148 to begin with must not
    // be guessed at, because guessing here is what hides every file from someone trying to pick one.
    [TestMethod]
    public void AFrameWithNeitherControlIsNotGuessedAt()
    {
        var adapter = new StandardFileDialogAdapter();
        using var dialog = FakeCommonDialog.WithNeitherNameField();

        Assert.IsTrue(adapter.CanHandle(dialog.Hwnd, "#32770", "someapp"));
        Assert.IsFalse(adapter.TargetIsFolderOnly);
    }

    // The address bar is not the only tell. A picker whose band is collapsed or absent still draws the
    // DirectUI shell view, and leaving it unclaimed was how tssh's zenity folder picker fell to the legacy
    // browse adapter -- which that dialog ignores, silently.
    [TestMethod]
    public void TheModernShellViewWithoutAnAddressBarIsStillClaimed()
    {
        var adapter = new StandardFileDialogAdapter();
        using var dialog = FakeCommonDialog.ModernFolderPicker();

        Assert.IsTrue(adapter.CanHandle(dialog.Hwnd, "#32770", "tssh"));
    }

    [TestMethod]
    [DataRow(false, "drawing.psd")]
    [DataRow(true, "user typing.psd")]
    public void FolderFallback_CancelledBeforeSubmit_PreservesTheDocumentName(bool userEdits, string expected)
    {
        using var dialog = FakeCommonDialog.WithFolderEdit();
        using var other = FakeCommonDialog.WithNeitherNameField();
        dialog.SetText("drawing.psd");
        var foreground = dialog.Hwnd;
        var result = new StandardFileDialogAdapter().NavigateTo(dialog.Hwnd, AppContext.BaseDirectory, () =>
        {
            Assert.IsTrue(DialogEditVerifier.Matches(DialogEditVerifier.ReadText(dialog.Edit), AppContext.BaseDirectory));
            if (userEdits) dialog.SetText("user typing.psd");
            foreground = other.Hwnd;
        }, () => foreground);

        Assert.IsFalse(result);
        Assert.AreEqual(expected, DialogEditVerifier.ReadText(dialog.Edit));
    }

    [TestMethod]
    [DataRow(true, true)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    public void FolderFallback_OnlyFolderPickersAcceptAChangedNameAfterArrival(bool folderPicker, bool shellUpdatesName)
    {
        using var dialog = FakeCommonDialog.WithFolderEdit();
        dialog.SetText("previous");
        var folder = AppContext.BaseDirectory;
        var ok = StandardDialogNavigation.Navigate(dialog.Hwnd, dialog.Edit, folder, true,
            () => { }, () => dialog.Hwnd, _ =>
            {
                if (shellUpdatesName) dialog.SetText("new selection");
                return folder;
            }, folderPicker);

        Assert.AreEqual(folderPicker, ok);
        Assert.AreEqual(shellUpdatesName ? "new selection" : folder, DialogEditVerifier.ReadText(dialog.Edit));
    }

    [TestMethod]
    public void FolderFallback_RequiresArrivalAndRestoresOriginalName()
    {
        using var dialog = FakeCommonDialog.WithFolderEdit();
        dialog.SetText("图层 1.psd");
        var folder = AppContext.BaseDirectory;
        var polls = 0;
        var ok = StandardDialogNavigation.Navigate(dialog.Hwnd, dialog.Edit, folder, true, () => { },
            () => dialog.Hwnd, _ => ++polls == 2 ? folder : null);
        Assert.IsTrue(ok);
        Assert.AreEqual(2, polls);
        Assert.AreEqual("图层 1.psd", DialogEditVerifier.ReadText(dialog.Edit));
    }

    [TestMethod]
    [DataRow(0, 1, true)]
    [DataRow(1, 2, true)]
    [DataRow(2, 2, false)]
    public void FolderFallback_VerifiesEachRestoreAndRetriesAtMostOnce(int droppedWrites, int expectedWrites, bool restored)
    {
        using var dialog = FakeCommonDialog.WithFolderEdit();
        const string original = "保留名称.psd";
        dialog.SetText(original);
        var writes = 0;
        using var probe = new EnterRecorder(dialog.Edit, text => text == original && ++writes <= droppedWrites);
        var folder = AppContext.BaseDirectory;
        var ok = StandardDialogNavigation.Navigate(dialog.Hwnd, dialog.Edit, folder, true,
            () => { }, () => dialog.Hwnd, _ => folder);

        Assert.AreEqual(restored, ok);
        Assert.AreEqual(expectedWrites, writes);
        Assert.AreEqual(restored ? original : folder, DialogEditVerifier.ReadText(dialog.Edit));
    }

    [TestMethod]
    public void FolderFallback_UserTypesDuringFirstRestore_PreservesTheirEdit()
    {
        using var dialog = FakeCommonDialog.WithFolderEdit();
        dialog.SetText("original.psd");
        var writes = 0;
        using var probe = new EnterRecorder(dialog.Edit, text =>
        {
            if (text != "original.psd") return false;
            writes++;
            dialog.SetText("new name.psd");
            return true;
        });
        var folder = AppContext.BaseDirectory;
        Assert.IsFalse(StandardDialogNavigation.Navigate(dialog.Hwnd, dialog.Edit, folder, true,
            () => { }, () => dialog.Hwnd, _ => folder));
        Assert.AreEqual(1, writes);
        Assert.AreEqual("new name.psd", DialogEditVerifier.ReadText(dialog.Edit));
    }

    [TestMethod]
    public void MissingTarget_DoesNotSubmitTheSaveDialog()
    {
        using var dialog = FakeCommonDialog.WithFolderEdit();
        dialog.SetText("drawing.psd");
        using var recorder = new EnterRecorder(dialog.Edit);
        Assert.IsFalse(new StandardFileDialogAdapter().NavigateTo(dialog.Hwnd, @"C:\Lertaro-Missing\missing-file.psd",
            () => Assert.Fail("Unexpected submission"), () => dialog.Hwnd));
        Assert.AreEqual("drawing.psd", DialogEditVerifier.ReadText(dialog.Edit));
        Assert.IsFalse(recorder.ReadQueuedEnter());
    }

    // The owned card may keep the keyboard while its host receives the path.
    [TestMethod]
    public void EnterIsDeliveredWhileTheOwnedCardIsForeground()
    {
        var adapter = new StandardFileDialogAdapter();
        using var dialog = FakeCommonDialog.WithFolderEdit();
        using var card = FakeCommonDialog.OwnedCard(dialog.Hwnd);
        using var recorder = new EnterRecorder(dialog.Edit);

        Assert.IsTrue(adapter.NavigateTo(dialog.Hwnd, typeof(StandardFileDialogAdapterTests).Assembly.Location, () => { }, () => card.Hwnd));
        Assert.IsTrue(recorder.ReadQueuedEnter(),
            "NavigateTo queued no Enter into the field, so the dialog would never switch directory");
    }

    [TestMethod]
    public void EnterIsDeliveredWhileAnOwnedTopLevelCardIsForeground()
    {
        var adapter = new StandardFileDialogAdapter();
        using var dialog = FakeCommonDialog.WithFolderEdit();
        using var card = FakeCommonDialog.OwnedTopLevel(dialog.Hwnd);
        using var recorder = new EnterRecorder(dialog.Edit);

        Assert.IsTrue(adapter.NavigateTo(dialog.Hwnd, typeof(StandardFileDialogAdapterTests).Assembly.Location, () => { }, () => card.Hwnd));
        Assert.IsTrue(recorder.ReadQueuedEnter(),
            "NavigateTo queued no Enter into the field, so the dialog would never switch directory");
    }

    // Every refusal used to be a bare false, so the only clue left in hook.log was how many milliseconds
    // passed before "declined to navigate". The reason and the foreground handle are what tell the two
    // failure families apart: an entry check that ran before the focus hand-off, and a mid-flow check
    // that lost the foreground while waiting.
    [TestMethod]
    public void NavigateTo_WhenDialogIsNotForeground_LogsTheReasonAndForegroundHandle()
    {
        var adapter = new StandardFileDialogAdapter();
        using var dialog = FakeCommonDialog.WithFolderEdit();
        using var other = FakeCommonDialog.WithNeitherNameField();
        dialog.SetText("drawing.psd");

        Assert.IsFalse(adapter.NavigateTo(dialog.Hwnd, AppContext.BaseDirectory, () => { }, () => other.Hwnd));

        Assert.IsTrue(Logged("Declined navigation"), "a refusal must leave a line behind");
        Assert.IsTrue(Logged("dialog is not foreground"));
        Assert.IsTrue(Logged($"foreground=0x{other.Hwnd.ToInt64():x}"));
    }

    [TestMethod]
    public void NavigateTo_MissingTarget_LogsWhyItWasDeclined()
    {
        using var dialog = FakeCommonDialog.WithFolderEdit();
        dialog.SetText("drawing.psd");

        Assert.IsFalse(new StandardFileDialogAdapter().NavigateTo(dialog.Hwnd, @"C:\Lertaro-Missing\missing-file.psd",
            () => { }, () => dialog.Hwnd));

        Assert.IsTrue(Logged("target is neither an existing folder nor an existing file"));
        Assert.IsTrue(Logged(@"C:\Lertaro-Missing\missing-file.psd"));
    }

    [TestMethod]
    public void NavigateTo_FocusLostWhileWaiting_LogsTheRefusalAndCurrentForeground()
    {
        using var dialog = FakeCommonDialog.WithFolderEdit();
        using var other = FakeCommonDialog.WithNeitherNameField();
        dialog.SetText("drawing.psd");
        var foreground = dialog.Hwnd;

        Assert.IsFalse(new StandardFileDialogAdapter().NavigateTo(dialog.Hwnd, AppContext.BaseDirectory,
            () => foreground = other.Hwnd, () => foreground));

        Assert.IsTrue(Logged("name field is not ready to submit"));
        Assert.IsTrue(Logged($"foreground=0x{other.Hwnd.ToInt64():x}"));
    }
}
