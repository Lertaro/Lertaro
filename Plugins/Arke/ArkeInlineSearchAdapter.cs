using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using Lertaro.PluginSdk.Abstractions.Plugins.WindowAdapters;
using Lertaro.PluginSdk.Services;

namespace Lertaro.Plugins.Arke;

public sealed class ArkeInlineSearchAdapter : IInlineSearchAdapter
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

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern int GetWindowRect(nint hwnd, out AdapterRect rect);
    public bool GetDockBounds(nint hwnd, out AdapterRect rect) => GetWindowRect(hwnd, out rect) != 0;
}
