using Lertaro.PluginSdk.Abstractions.Plugins.WindowAdapters;
using Lertaro.PluginSdk.Helpers;

namespace Lertaro.Plugins.BulkRenameUtility;

public sealed class BulkRenameUtilityPathCollector : IActivePathCollector
{
    public string Name => "Bulk Rename Utility";
    public string TargetName => Name;
    public bool CanHandle(string className) => false;
    public bool CanHandle(nint hwnd, string className, string processName) =>
        BulkRenameWindow.Matches(hwnd, className, processName);
    public string? TryGetPath(nint active, string activeClass, nint window, string windowClass, string processName) =>
        CanHandle(window, windowClass, processName) ? BulkRenameWindow.Folder(window) : null;

    public IReadOnlyList<OpenedFolder> GetOpenedFolders()
    {
        var windows = OpenFolderWindowEnumerator.FindVisibleWindows(hwnd =>
            BulkRenameWindow.IsMainWindow(hwnd) && OpenFolderWindowEnumerator.GetProcessName(hwnd).Equals(Name, StringComparison.OrdinalIgnoreCase));
        List<OpenedFolder> folders = [];
        foreach (var window in windows)
            if (BulkRenameWindow.Folder(window) is { } folder)
                folders.Add(new OpenedFolder(folder, window));
        return folders;
    }
}
