using System.Runtime.InteropServices;
using Lertaro.Plugins.Bandizip.Win32;

namespace Lertaro.Plugins.Bandizip.Tests.Win32;

[TestClass]
public sealed class BandizipDialogInteropTests
{
    [TestMethod]
    [DataRow(1021, 1024)]
    [DataRow(1026, 1032)]
    public void Extract_UsesMatchingComboAndNotifiesItsParent(int comboId, int treeId)
    {
        using var dialog = new Dialog();
        var unrelated = dialog.Add("Edit", 1001);
        var combo = dialog.Add("ComboBox", comboId, 2); // CBS_DROPDOWN creates the real child Edit.
        dialog.Add("SysTreeView32", treeId);
        var adapter = new BandizipExtractDialogAdapter();

        Assert.IsTrue(adapter.CanHandle(dialog.Handle, "#32770", "Bandizip"));
        Assert.IsFalse(new BandizipAddFilesDialogAdapter().CanHandle(dialog.Handle, "#32770", "Bandizip"));
        Assert.IsTrue(adapter.NavigateTo(dialog.Handle, @"D:\测试 目录"));
        Assert.AreEqual(@"D:\测试 目录", adapter.GetCurrentPath(dialog.Handle));
        Assert.AreEqual("", BandizipDialogInterop.GetText(unrelated));
        Assert.AreEqual((combo, comboId), dialog.EditChanged);
    }

    [TestMethod]
    [DataRow(1339, 1024, 1094, 1293)]
    [DataRow(1476, 1032, 1141, 1418)]
    public void AddFiles_OnlyFillsTheDirectoryField(int editId, int treeId, int listId, int buttonId)
    {
        using var dialog = new Dialog();
        var fileName = dialog.Add("Edit", 1469);
        dialog.Add("Edit", editId);
        dialog.Add("SysTreeView32", treeId);
        dialog.Add("SysListView32", listId);
        var adapter = new BandizipAddFilesDialogAdapter();
        Assert.IsFalse(adapter.CanHandle(dialog.Handle, "#32770", "Bandizip"));
        dialog.Add("Button", buttonId);

        Assert.IsTrue(adapter.CanHandle(dialog.Handle, "#32770", "Bandizip"));
        Assert.IsFalse(new BandizipExtractDialogAdapter().CanHandle(dialog.Handle, "#32770", "Bandizip"));
        Assert.IsTrue(adapter.NavigateTo(dialog.Handle, @"D:\测试 目录"));
        Assert.AreEqual(@"D:\测试 目录", adapter.GetCurrentPath(dialog.Handle));
        Assert.AreEqual("", BandizipDialogInterop.GetText(fileName));
    }

    [TestMethod]
    [DataRow(1021, 1032, 2)]
    [DataRow(1026, 1024, 2)]
    [DataRow(1026, 1032, 3)] // CBS_DROPDOWNLIST has no editable child.
    public void Extract_RejectsMixedLayoutsAndUnrelatedEdits(int comboId, int treeId, int style)
    {
        using var dialog = new Dialog();
        dialog.Add("ComboBox", comboId, style);
        dialog.Add("SysTreeView32", treeId);
        dialog.Add("Edit", 1001);
        Assert.IsFalse(new BandizipExtractDialogAdapter().CanHandle(dialog.Handle, "#32770", "Bandizip"));
    }

    private sealed class Dialog : IDisposable
    {
        public nint Handle { get; }
        public (nint Combo, int Id) EditChanged { get; private set; }
        private readonly SubclassProc _callback;

        public Dialog()
        {
            InitCommonControls();
            Handle = CreateWindowEx(0, "Static", null, 0x80000000, 0, 0, 100, 100, 0, 0, 0, 0);
            _callback = Observe;
            Assert.IsTrue(SetWindowSubclass(Handle, _callback, 1, 0));
        }

        public nint Add(string name, int id, int style = 0)
        {
            var control = CreateWindowEx(0, name, null, 0x40000000 | (uint)style, 0, 0, 100, 40, Handle, id, 0, 0);
            Assert.AreNotEqual(0, control, name);
            return control;
        }

        private nint Observe(nint hwnd, uint msg, nint wParam, nint lParam, nuint id, nuint data)
        {
            if (msg == 0x0111 && (wParam >> 16) == 5) // WM_COMMAND / CBN_EDITCHANGE
                EditChanged = (lParam, (int)wParam & 0xffff);
            return DefSubclassProc(hwnd, msg, wParam, lParam);
        }

        public void Dispose()
        {
            DestroyWindow(Handle);
            GC.KeepAlive(_callback);
        }
    }

    private delegate nint SubclassProc(nint hwnd, uint msg, nint wParam, nint lParam, nuint id, nuint data);

    [DllImport("comctl32.dll")]
    private static extern void InitCommonControls();

    [DllImport("comctl32.dll")]
    private static extern bool SetWindowSubclass(nint hwnd, SubclassProc callback, nuint id, nuint data);

    [DllImport("comctl32.dll")]
    private static extern nint DefSubclassProc(nint hwnd, uint msg, nint wParam, nint lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint CreateWindowEx(int exStyle, string name, string? title, uint style, int x, int y,
        int width, int height, nint parent, nint menu, nint instance, nint param);

    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(nint hwnd);
}
