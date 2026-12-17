using System.Runtime.InteropServices;
using Lertaro.Core.Hook;
using Lertaro.Core.Hook.Commands;
using Lertaro.PluginSdk.Abstractions.Plugins.WindowAdapters;

namespace Lertaro.Core.Tests.Hook.Commands;

[TestClass]
public sealed class FileDialogCommandHandlerTests
{
    private static readonly IntPtr Dialog = new(42);
    private const string Folder = @"C:\收藏\";
    private const int WS_POPUP = unchecked((int)0x80000000);
    private const int WS_CHILD = 0x40000000;

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void NavigateResolvingAdapter_BackgroundDialog_DoesNotRestoreOrSubmit(bool autoFollow)
    {
        var hwnd = CreateWindow("STATIC", IntPtr.Zero, WS_POPUP);
        try
        {
            Assert.AreNotEqual(IntPtr.Zero, hwnd);
            var adapter = new RecordingAdapter();
            using var tracker = new ExplorerTracker { ActiveHwnd = hwnd, ActiveAdapter = adapter };
            FileDialogCommandHandler.NavigateResolvingAdapter(tracker, hwnd, @"Y:\Reports\",
                restoreFocus: !autoFollow, autoFollow: autoFollow);
            Assert.IsEmpty(adapter.Calls);
        }
        finally
        {
            DestroyWindow(hwnd);
        }
    }

    [TestMethod]
    public void Navigate_Favorite_RestoresFocusBeforeWritingTheExactPath()
    {
        var adapter = new RecordingAdapter();
        var foreground = new IntPtr(99); // Inline card initially owns the foreground.
        adapter.OnRestore = () => foreground = Dialog;

        Assert.IsTrue(FileDialogCommandHandler.Navigate(adapter, Dialog, Folder, true, () => foreground));

        CollectionAssert.AreEqual(new[] { "focus", "navigate" }, adapter.Calls);
        Assert.AreEqual(Dialog, adapter.Window);
        Assert.AreEqual(Folder, adapter.Path);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Navigate_FocusWasNotTransferred_DoesNotWritePath(bool reportedSuccess)
    {
        // Some adapters return true even when Windows refuses SetForegroundWindow.
        var adapter = new RecordingAdapter { RestoreResult = reportedSuccess };

        Assert.IsFalse(FileDialogCommandHandler.Navigate(adapter, Dialog, Folder, true, () => new IntPtr(99)));

        CollectionAssert.AreEqual(new[] { "focus" }, adapter.Calls);
        Assert.IsNull(adapter.Path);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Navigate_ExistingInlineRoute_PreservesAdapterResultWithoutRestoringFocus(bool result)
    {
        var adapter = new RecordingAdapter { NavigateResult = result };

        Assert.AreEqual(result, FileDialogCommandHandler.Navigate(adapter, Dialog, Folder, false,
            () => throw new AssertFailedException("The existing route must not query foreground.")));

        CollectionAssert.AreEqual(new[] { "navigate" }, adapter.Calls);
        Assert.AreEqual(Folder, adapter.Path);
    }

    [TestMethod]
    public void Navigate_AdapterDeclinesAfterFocus_ReturnsFailure()
    {
        var adapter = new RecordingAdapter { NavigateResult = false };
        Assert.IsFalse(FileDialogCommandHandler.Navigate(adapter, Dialog, Folder, true, () => Dialog));
        CollectionAssert.AreEqual(new[] { "focus", "navigate" }, adapter.Calls);
    }

    // The inline card is an owned window of its host dialog (GWL_HWNDPARENT, not a child or WS_POPUP
    // parent link), so handing focus back can leave the card in front for a moment. It still counts as
    // the dialog being in front; an unrelated window does not.
    [TestMethod]
    public void Navigate_OwnedWindowStillForegroundAfterRestore_Proceeds()
    {
        var dialog = CreateWindow("STATIC", IntPtr.Zero, WS_POPUP);
        var card = CreateWindow("STATIC", dialog, 0);
        try
        {
            Assert.AreNotEqual(IntPtr.Zero, card);
            Assert.IsFalse(FileDialogCommandHandler.IsDialogOrOwnedWindow(dialog, IntPtr.Zero));
            Assert.IsTrue(FileDialogCommandHandler.IsDialogOrOwnedWindow(dialog, dialog));
            Assert.IsTrue(FileDialogCommandHandler.IsDialogOrOwnedWindow(dialog, card));

            var adapter = new RecordingAdapter();
            Assert.IsTrue(FileDialogCommandHandler.Navigate(adapter, dialog, Folder, true, () => card));
            CollectionAssert.AreEqual(new[] { "focus", "navigate" }, adapter.Calls);
        }
        finally
        {
            if (card != IntPtr.Zero) DestroyWindow(card);
            DestroyWindow(dialog);
        }
    }

    [TestMethod]
    public void Navigate_ChildOfOwnedWindow_CountsAsTheDialog()
    {
        var dialog = CreateWindow("STATIC", IntPtr.Zero, WS_POPUP);
        var card = CreateWindow("STATIC", dialog, 0);
        var child = CreateWindow("STATIC", card, WS_CHILD);
        try
        {
            Assert.AreNotEqual(IntPtr.Zero, child);
            Assert.IsTrue(FileDialogCommandHandler.IsDialogOrOwnedWindow(dialog, child));
        }
        finally
        {
            if (child != IntPtr.Zero) DestroyWindow(child);
            if (card != IntPtr.Zero) DestroyWindow(card);
            DestroyWindow(dialog);
        }
    }

    [TestMethod]
    public void Navigate_UnrelatedWindowForegroundAfterRestore_DoesNotWritePath()
    {
        var dialog = CreateWindow("STATIC", IntPtr.Zero, WS_POPUP);
        var other = CreateWindow("STATIC", IntPtr.Zero, WS_POPUP);
        try
        {
            var adapter = new RecordingAdapter();
            Assert.IsFalse(FileDialogCommandHandler.Navigate(adapter, dialog, Folder, true, () => other));
            CollectionAssert.AreEqual(new[] { "focus" }, adapter.Calls);
            Assert.IsNull(adapter.Path);
        }
        finally
        {
            DestroyWindow(other);
            DestroyWindow(dialog);
        }
    }

    private static IntPtr CreateWindow(string className, IntPtr owner, int style) =>
        CreateWindowEx(0, className, null, style, 0, 0, 8, 8, owner, IntPtr.Zero, GetModuleHandle(null), IntPtr.Zero);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateWindowEx(int exStyle, string className, string? title, int style,
        int x, int y, int width, int height, IntPtr owner, IntPtr menu, IntPtr instance, IntPtr param);

    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(IntPtr hwnd);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string? moduleName);

    private sealed class RecordingAdapter : IFileDialogAdapter
    {
        public List<string> Calls { get; } = [];
        public bool RestoreResult { get; init; } = true;
        public bool NavigateResult { get; init; } = true;
        public Action? OnRestore { get; set; }
        public IntPtr Window { get; private set; }
        public string? Path { get; private set; }

        public bool RestoreFocus(IntPtr hwnd)
        {
            Calls.Add("focus");
            Window = hwnd;
            OnRestore?.Invoke();
            return RestoreResult;
        }

        public bool NavigateTo(IntPtr hwnd, string path)
        {
            Calls.Add("navigate");
            Window = hwnd;
            Path = path;
            return NavigateResult;
        }

        public bool CanHandle(IntPtr hwnd, string className, string processName) => true;
        public string? GetCurrentPath(IntPtr hwnd) => null;
        public bool GetDockBounds(IntPtr hwnd, out AdapterRect rect) { rect = default; return false; }
    }
}
