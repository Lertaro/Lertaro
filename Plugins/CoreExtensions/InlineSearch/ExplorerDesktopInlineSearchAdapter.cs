using Lertaro.PluginSdk.Abstractions.Plugins.WindowAdapters;

namespace Lertaro.Plugins.CoreExtensions.InlineSearch;

// Inline search for the desktop (Progman/WorkerW). Split out from ExplorerInlineSearchAdapter so this
// component can stay disabled by default: typing on the desktop is usually accidental, not a request to
// search the Desktop folder.
public class ExplorerDesktopInlineSearchAdapter : IInlineSearchAdapter
{
    private readonly ExplorerInlineSearchSupport _support =
        new(isDesktop: true, "Plugins_ExplorerDesktopInlineSearchAdapterName");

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
}
