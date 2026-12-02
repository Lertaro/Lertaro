using System.Diagnostics;
using Lertaro.PluginSdk.Abstractions.Plugins.WindowAdapters;
using System.Runtime.InteropServices;

namespace Lertaro.Plugins.BulkRenameUtility.Tests;

[TestClass]
public sealed class BulkRenameUtilityTests
{
    [TestMethod]
    [DataRow(1916, 146, 1916, 146)]
    [DataRow(2200, 146, 1916, 146)]
    [DataRow(1899, 146, 1916, 146)]
    [DataRow(1916, 457, 1918, 457)]
    [DataRow(200, 146, 1918, 457)]
    public void DockUsesVisibleHeaderThenListBottom(int right, int top, int expectedRight, int expectedTop)
    {
        var list = new AdapterRect { Left = 282, Top = 144, Right = 1918, Bottom = 457 };
        var header = new AdapterRect { Left = 284, Top = top, Right = right, Bottom = top + 24 };
        Assert.AreEqual(new System.Drawing.Point(expectedRight, expectedTop), BulkRenameWindow.DockTopRight(list, header));
        Assert.AreEqual(new System.Drawing.Point(1918, 457), BulkRenameWindow.DockTopRight(list, null));
    }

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
        Assert.IsTrue(GetWindowRect(GetDlgItem(window, 1001), out var list));
        Assert.AreEqual(list.Right > list.Left && list.Bottom > list.Top, adapter.GetDockBounds(window, out var bounds));
        Assert.AreEqual(list, bounds);
    }

    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint window, out AdapterRect rect);
    [DllImport("user32.dll")] private static extern nint GetDlgItem(nint window, int id);
}
