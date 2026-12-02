using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Lertaro.Plugins.BulkRenameUtility.Tests;

[TestClass]
public sealed class BulkRenameUtilityTests
{
    [TestMethod]
    public void MissingWindowOrRelativePathCannotNavigate()
    {
        var adapter = new BulkRenameUtilityInlineSearchAdapter();
        Assert.IsFalse(adapter.CanRecognizeHost(0, "#32770", "Bulk Rename Utility"));
        Assert.IsFalse(adapter.CanTrigger(0, "SysTreeView32"));
        Assert.IsFalse(adapter.ExecuteItem(0, @"relative\", ""));
        Assert.IsFalse(adapter.LocateItem(0, "file.txt"));
        Assert.IsNull(adapter.GetSearchScope(0));
    }

    [TestMethod]
    public void RecognizesOnlyTheRenameFormAndItsBrowserPanes()
    {
        using var process = Process.GetProcessesByName("Bulk Rename Utility").FirstOrDefault(p => p.MainWindowHandle != 0);
        if (process == null) Assert.Inconclusive("Requires an open Bulk Rename Utility window.");
        var window = process.MainWindowHandle;
        var adapter = new BulkRenameUtilityInlineSearchAdapter();
        Assert.IsTrue(adapter.CanRecognizeHost(window, "#32770", process.ProcessName));
        Assert.IsFalse(adapter.CanRecognizeHost(window, "#32770", "notepad"));
        Assert.IsFalse(adapter.CanRecognizeHost(0, "#32770", process.ProcessName));
        Assert.IsTrue(adapter.CanTrigger(GetDlgItem(window, 1000), "SysTreeView32"));
        Assert.IsTrue(adapter.CanTrigger(GetDlgItem(window, 1001), "SysListView32"));
        foreach (var id in new[] { 1010, 1011, 1019, 1288 })
        {
            var edit = GetDlgItem(window, id);
            Assert.AreNotEqual(0, edit);
            Assert.IsFalse(adapter.CanTrigger(edit, id == 1288 ? "MFCEditBrowse" : "Edit"));
        }
        Assert.IsTrue(adapter.GetDockBounds(window, out var rect));
        Assert.IsGreaterThan(rect.Left, rect.Right);
    }

    [DllImport("user32.dll")] private static extern nint GetDlgItem(nint window, int id);
}
