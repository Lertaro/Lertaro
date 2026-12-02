using System.IO;
using Lertaro.PluginSdk.Abstractions.Plugins.WindowAdapters;
using Lertaro.PluginSdk.Services;

namespace Lertaro.Plugins.BulkRenameUtility;

public sealed class BulkRenameUtilityInlineSearchAdapter : IInlineSearchAdapter, IInlineSearchDockAnchor
{
    public string Name => "Bulk Rename Utility";
    public bool IsFileExplorer => true;
    public bool CanRecognizeHost(nint hwnd, string className, string processName) =>
        BulkRenameWindow.Matches(hwnd, className, processName);
    public bool CanHandle(nint hwnd, string className, string processName) =>
        CanRecognizeHost(hwnd, className, processName) && Enabled("EnableInlineSearch");

    public bool CanTrigger(nint hwnd, string className) => BulkRenameWindow.IsBrowserPane(hwnd, className);
    public bool CanShowQuickNav(nint hwnd, string className) => CanTrigger(hwnd, className) && Enabled("EnableQuickNav");
    public string? GetSearchScope(nint hwnd) => BulkRenameWindow.Folder(hwnd);
    public bool GetDockBounds(nint hwnd, out AdapterRect rect) => BulkRenameWindow.GetPaneBounds(hwnd, out rect);
    public Point? GetDockTopRight(nint hwnd) => BulkRenameWindow.GetDockTopRight(hwnd);
    public bool CanEnterActionsMode(nint hwnd) => true;

    public bool ExecuteItem(nint hwnd, string path, string searchInput) =>
        Path.EndsInDirectorySeparator(path) ? BulkRenameWindow.GoTo(hwnd, path, null) : LocateItem(hwnd, path);

    public bool LocateItem(nint hwnd, string path)
    {
        var item = Path.TrimEndingDirectorySeparator(path);
        return Path.GetDirectoryName(item) is { } folder && BulkRenameWindow.GoTo(hwnd, folder, Path.GetFileName(item));
    }

    private static bool Enabled(string key) => PluginSettingsService.GetSetting("Lertaro.Plugins.BulkRenameUtility", key, true);
}
