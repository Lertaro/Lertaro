using Lertaro.Plugins.CoreExtensions.FileDialog;

namespace Lertaro.Plugins.CoreExtensions.Tests.FileDialog;

// The classic GetOpenFileName/GetSaveFileName frame carries the same "write the path, then press Enter" pair as
// the modern one, and had the same foreground requirement on that Enter. The card that starts a navigation keeps
// the keyboard on purpose, so a classic dialog never moved either.
[TestClass]
public sealed class ClassicFileDialogAdapterTests
{
    // CanHandle is the gate the hook asks before it will hand a window to this adapter at all.
    [TestMethod]
    [DataRow("ComboBoxEx32", 1148, "Open", "ComboBox")]
    [DataRow("ComboBox", 1148, "打印", "ComboBox")]
    [DataRow("Edit", 1148, "Save", "ComboBox")]
    [DataRow("Edit", 1152, "打印", "ComboBox")]
    [DataRow("ComboBoxEx32", 1148, "打印", "ComboBox")]
    [DataRow("Edit", 1152, "Print", "ComboBoxEx32")]
    public void TheClassicFrameIsRecognized(string nameClass, int nameId, string title, string typeClass)
    {
        var adapter = new ClassicFileDialogAdapter();
        using var dialog = FakeCommonDialog.Classic(nameClass, nameId, typeClass);
        dialog.SetTitle(title);

        Assert.IsTrue(adapter.CanHandle(dialog.Hwnd, "#32770", "someapp"));
    }

    [TestMethod]
    [DataRow(false, "打印")]
    [DataRow(true, "打印")]
    [DataRow(false, "Print")]
    [DataRow(true, "Imprimer")]
    public void PrintDialogWithPageRangeEditsIsNotAFileDialog(bool pageRangeEnabled, string title)
    {
        using var dialog = FakeCommonDialog.Print(pageRangeEnabled);
        dialog.SetTitle(title);

        Assert.IsFalse(new ClassicFileDialogAdapter().CanHandle(dialog.Hwnd, "#32770", "someapp"));
        Assert.IsFalse(new StandardFileDialogAdapter().CanHandle(dialog.Hwnd, "#32770", "someapp"));
        Assert.IsFalse(new FolderBrowserDialogAdapter().CanHandle(dialog.Hwnd, "#32770", "someapp"));
    }

    [TestMethod]
    [DataRow("ComboBox", 1139)]
    [DataRow("ComboBox", 0)]
    [DataRow("Button", 1136)]
    [DataRow("Edit", 1136)]
    public void FileNameEditRequiresTheFileTypeCombo(string typeClass, int typeId)
    {
        using var dialog = FakeCommonDialog.Classic("Edit", 1152, typeClass, typeId);

        Assert.IsFalse(new ClassicFileDialogAdapter().CanHandle(dialog.Hwnd, "#32770", "someapp"));
    }

    [TestMethod]
    public void RenameFormWithReusedControlIdsIsNotAFileDialog()
    {
        using var form = FakeCommonDialog.RenameForm();
        Assert.IsFalse(new ClassicFileDialogAdapter().CanHandle(form.Hwnd, "#32770", "Bulk Rename Utility"));
    }

    [TestMethod]
    public void FolderNavigation_LosingFocusRestoresOriginalNameWithoutPostingEnter()
    {
        using var dialog = FakeCommonDialog.ClassicWithEdit();
        dialog.SetText("draft.txt");
        using var recorder = new EnterRecorder(dialog.Edit);
        var foreground = dialog.Hwnd;

        Assert.IsFalse(new ClassicFileDialogAdapter().NavigateTo(dialog.Hwnd, @"Z:\reports\",
            () => foreground = IntPtr.Zero, () => foreground));
        Assert.AreEqual("draft.txt", DialogEditVerifier.ReadText(dialog.Edit));
        Assert.IsFalse(recorder.ReadQueuedEnter());
    }

    [TestMethod]
    public void EnterIsDeliveredWhileTheOwnedCardIsForeground()
    {
        var adapter = new ClassicFileDialogAdapter();
        using var dialog = FakeCommonDialog.ClassicWithEdit();
        using var card = FakeCommonDialog.OwnedCard(dialog.Hwnd);
        using var recorder = new EnterRecorder(dialog.Edit);

        Assert.IsTrue(adapter.NavigateTo(dialog.Hwnd, @"C:\Lertaro-Test-Target", () => { }, () => card.Hwnd));
        Assert.IsTrue(recorder.ReadQueuedEnter(),
            "NavigateTo queued no Enter into the field, so the dialog would never switch directory");
    }
}
