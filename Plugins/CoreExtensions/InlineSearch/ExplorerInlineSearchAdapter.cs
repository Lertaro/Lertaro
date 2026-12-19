using Lertaro.PluginSdk.Abstractions.Plugins.WindowAdapters;

namespace Lertaro.Plugins.CoreExtensions.InlineSearch;

// Inline search for Explorer's folder windows (CabinetWClass). The desktop is a separate adapter so it
// can be disabled on its own -- see ExplorerDesktopInlineSearchAdapter.
public class ExplorerInlineSearchAdapter : IInlineSearchAdapter
{
    private readonly ExplorerInlineSearchSupport _support =
        new(isDesktop: false, "Plugins_ExplorerInlineSearchAdapterName");

    public string Name => _support.Name;

    public bool IsFileExplorer => true;

    public bool CanHandle(IntPtr hwnd, string className, string processName)
        => _support.CanHandle(hwnd, className, processName);

    public bool CanTrigger(IntPtr focusedHwnd, string className)
        => _support.CanTrigger(focusedHwnd, className);

    public string? GetSearchScope(IntPtr hwnd) => _support.GetSearchScope(hwnd);

    public bool ExecuteItem(IntPtr hwnd, string path, string searchInput)
        => _support.ExecuteItem(hwnd, path, searchInput);

    public void OnSelectionChanged(IntPtr hwnd, string path)
        => _support.OnSelectionChanged(hwnd, path);

    public void OnSearchFinished(IntPtr hwnd, bool executed)
        => _support.OnSearchFinished(hwnd, executed);

    public IEnumerable<string> GetListItems(IntPtr hwnd) => _support.GetListItems(hwnd);

    public bool GetDockBounds(IntPtr hwnd, out AdapterRect rect)
        => _support.GetDockBounds(hwnd, out rect);

    public bool CanEnterActionsMode(IntPtr hwnd) => _support.CanEnterActionsMode(hwnd);

    internal static bool ShouldDeferDirectOpenToApp(bool isDesktop, bool isDir, bool alwaysOpen)
        => ExplorerInlineSearchSupport.ShouldDeferDirectOpenToApp(isDesktop, isDir, alwaysOpen);
}
