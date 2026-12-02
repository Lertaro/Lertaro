using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using Lertaro.PluginSdk.Abstractions.Plugins.WindowAdapters;
using Lertaro.PluginSdk.Services;

namespace Lertaro.Plugins.Arke;

public sealed class ArkeInlineSearchAdapter : IInlineSearchAdapter, IInlineSearchDockAnchor
{
    public string Name => "Arke";
    public bool IsFileExplorer => true;
    public bool CanRecognizeHost(nint hwnd, string className, string processName) =>
        className == "ArkeWindow" && string.Equals(processName, "arke", StringComparison.OrdinalIgnoreCase);
    public bool CanHandle(nint hwnd, string className, string processName) =>
        CanRecognizeHost(hwnd, className, processName) && Enabled("EnableInlineSearch");
    private static bool Enabled(string key) => PluginSettingsService.GetSetting("Lertaro.Plugins.Arke", key, true);

    public bool CanTrigger(nint focusedHwnd, string className)
    {
        if (focusedHwnd == 0 || className != "ArkeWindow") return false;
        try
        {
            return AutomationElement.FocusedElement?.Current.ControlType != ControlType.Edit;
        }
        catch (ElementNotAvailableException) { return false; }
    }

    public bool CanShowQuickNav(nint hwndUnderCursor, string classNameUnderCursor) =>
        hwndUnderCursor != 0 && classNameUnderCursor == "ArkeWindow" && Enabled("EnableQuickNav");
    public string? GetSearchScope(nint hwnd) => ArkePathCollector.ActiveFolder(hwnd);
    public bool CanEnterActionsMode(nint hwnd) => true;

    public bool ExecuteItem(nint hwnd, string path, string searchInput) =>
        Path.IsPathFullyQualified(path) && ArkeApi.Open(hwnd, Path.TrimEndingDirectorySeparator(path));

    public bool LocateItem(nint hwnd, string path)
    {
        if (!Path.IsPathFullyQualified(path)) return false;
        var item = Path.TrimEndingDirectorySeparator(path);
        return Path.GetDirectoryName(item) is { } parent && ArkeApi.Open(hwnd, parent, [Path.GetFileName(item)]);
    }

    public Point? GetDockTopRight(nint hwnd)
    {
        if (hwnd == 0) return null;
        // AccessKit exposes the command bar as a direct child in both Home and folder views.
        // Its lower right corner is the content area's upper right. The address bar is nested inside it.
        var toolbars = AutomationElement.FromHandle(hwnd).FindAll(TreeScope.Children,
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ToolBar));
        var rightmost = System.Windows.Rect.Empty;
        foreach (AutomationElement toolbar in toolbars)
        {
            var bounds = toolbar.Current.BoundingRectangle;
            if (!toolbar.Current.IsOffscreen && !bounds.IsEmpty && bounds.Width > 0 && bounds.Height > 0
                && bounds.Right > rightmost.Right)
                rightmost = bounds;
        }
        return rightmost.IsEmpty ? null : new((int)Math.Round(rightmost.Right), (int)Math.Round(rightmost.Bottom));
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern int GetWindowRect(nint hwnd, out AdapterRect rect);
    public bool GetDockBounds(nint hwnd, out AdapterRect rect) => GetWindowRect(hwnd, out rect) != 0;
}
