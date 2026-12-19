using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Lertaro.PluginSdk.Helpers;
using Lertaro.PluginSdk.Services;
using Lertaro.PluginSdk.Abstractions.Plugins.WindowAdapters;
using Lertaro.Plugins.CoreExtensions.Providers.Indexing;

namespace Lertaro.Plugins.CoreExtensions.InlineSearch;

// Shared implementation for the two Explorer inline-search adapters. Explorer folder windows and the
// desktop use the same shell plumbing (list items, docking, selection sync), but are separate adapter
// components so the desktop trigger can be switched off on its own -- accidental typing on the desktop
// otherwise summons the card while the user is not working inside a folder window.
internal sealed class ExplorerInlineSearchSupport
{
    private const string ExplorerProcessName = "explorer";
    private const string ExplorerWindowClass = "CabinetWClass";
    private const string DesktopWindowClass = "Progman";
    private const string DesktopHostClass = "WorkerW";
    private const string DefViewClass = "SHELLDLL_DefView";

    private readonly bool _isDesktop;
    private readonly string _nameKey;

    public ExplorerInlineSearchSupport(bool isDesktop, string nameKey)
    {
        _isDesktop = isDesktop;
        _nameKey = nameKey;
    }

    public string Name => TranslationService.Get(_nameKey);

    public bool IsFileExplorer => true;

    public bool CanHandle(IntPtr hwnd, string className, string processName)
    {
        if (string.IsNullOrEmpty(className) || string.IsNullOrEmpty(processName))
            return false;
        if (!processName.Equals(ExplorerProcessName, StringComparison.OrdinalIgnoreCase))
            return false;
        return _isDesktop
            ? IsDesktopClassName(className)
            : className.Equals(ExplorerWindowClass, StringComparison.OrdinalIgnoreCase);
    }

    public bool CanTrigger(IntPtr focusedHwnd, string className)
    {
        if (focusedHwnd == IntPtr.Zero) return false;
        var ancestors = new List<string>();
        var current = focusedHwnd;
        var sbClass = new StringBuilder(256);
        while (current != IntPtr.Zero)
        {
            sbClass.Clear();
            ExplorerAdapterHelpers.GetClassName(current, sbClass, sbClass.Capacity);
            var cls = sbClass.ToString();
            ancestors.Add(cls);
            if (cls.Equals(ExplorerWindowClass, StringComparison.OrdinalIgnoreCase) || IsDesktopClassName(cls))
                break;
            current = ExplorerAdapterHelpers.GetParent(current);
        }
        return IsTriggerClassChain(ancestors, _isDesktop);
    }

    // The focused control only proves "the host's file list has focus" once SHELLDLL_DefView is in its
    // ancestor chain, and the host class above it decides whether that list belongs to a folder window or
    // to the desktop. Kept pure so the split can be tested without a live Explorer window.
    internal static bool IsTriggerClassChain(IEnumerable<string> classesFromFocus, bool isDesktop)
    {
        var hasDefView = false;
        foreach (var cls in classesFromFocus)
        {
            if (string.IsNullOrEmpty(cls)) continue;
            if (cls.Equals(DefViewClass, StringComparison.OrdinalIgnoreCase))
            {
                hasDefView = true;
                continue;
            }
            if (cls.Equals(ExplorerWindowClass, StringComparison.OrdinalIgnoreCase))
                return !isDesktop && hasDefView;
            if (IsDesktopClassName(cls))
                return isDesktop && hasDefView;
        }
        return false;
    }

    public string? GetSearchScope(IntPtr hwnd)
    {
        var sbClass = new StringBuilder(256);
        ExplorerAdapterHelpers.GetClassName(hwnd, sbClass, sbClass.Capacity);
        var className = sbClass.ToString();
        var processName = ExplorerAdapterHelpers.GetProcessName(hwnd);
        var collector = new ExplorerPathCollector();
        return collector.TryGetPath(hwnd, className, hwnd, className, processName);
    }

    public bool ExecuteItem(IntPtr hwnd, string path, string searchInput)
    {
        try
        {
            // The Hook (which runs this) doesn't check Directory.Exists/File.Exists itself -- when it runs
            // elevated (admin auto-elevate), UAC's split token puts it in a different logon session than
            // the one that mapped any network drive letters, so a perfectly valid mapped-drive path would
            // otherwise silently resolve to "doesn't exist". The caller already knows and encodes it as a
            // trailing separator (see InlineAdapterIpcCoordinator.ExecuteItem); stripped back off here so
            // the path passed to Navigate2 is unchanged from before.
            var isDir = Path.EndsInDirectorySeparator(path);
            var cleanPath = isDir ? Path.TrimEndingDirectorySeparator(path) : path;

            var sbClass = new StringBuilder(256);
            ExplorerAdapterHelpers.GetClassName(hwnd, sbClass, sbClass.Capacity);
            var className = sbClass.ToString();

            var isDesktop = IsDesktopClassName(className);

            var alwaysOpen = PluginSettingsService.GetSetting("Lertaro.Plugins.CoreExtensions", "InlineSearchAlwaysOpen", true);

            // The adapter runs in the elevated Hook process. Defer every direct-open case to the App so
            // the target process inherits the interactive user's normal token instead of the Hook's
            // elevation. The App fallback still opens the same path, while in-place Explorer navigation
            // remains handled here.
            if (ShouldDeferDirectOpenToApp(isDesktop, isDir, alwaysOpen))
                return false;

            // Land on the item in an existing Explorer window -- navigate into a folder, or navigate to a
            // file's parent and select it -- rather than running it, matching every other file-manager
            // adapter (Total Commander, Directory Opus, XYplorer, ...), none of which ever launch a file
            // here either. TryLocateInExistingExplorer already handles both cases identically (targetFolder
            // = path for a folder, its parent for a file).
            if (TryLocateInExistingExplorer(cleanPath, isDir, hwnd))
            {
                return true;
            }

            if (isDir)
            {
                // Let the App perform the normal shell open if in-place navigation failed. The Hook is
                // elevated, so even this last-resort folder launch must not happen here.
                return false;
            }

            // A file must never be launched here -- fall back to the shell's own "open/reuse an Explorer
            // window with this item selected" instead of ProcessStartInfo, which would run it.
            return LocateViaShell(cleanPath);
        }

        catch { }

        return false;
    }

    private static bool LocateViaShell(string path) =>
        // The shared shell helper, not a private copy of the same P/Invoke pair: revealing an item is one
        // operation, and this project had its own second implementation of it.
        ShellOpenHelper.TryRevealInFolder(path);

    public void OnSelectionChanged(IntPtr hwnd, string path)
    {
        if (hwnd == IntPtr.Zero || string.IsNullOrEmpty(path)) return;
        dynamic? window = null;
        dynamic? folder = null;
        object? item = null;
        try
        {
            window = ExplorerAdapterHelpers.FindExplorerWindow(hwnd);
            if (window == null) return;
            var name = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            if (string.IsNullOrEmpty(name)) return;
            folder = window.Document.Folder;
            if (folder == null) return;
            item = folder.ParseName(name);
            if (item == null) return;
            const int svsiSelect = 0x1;
            const int svsiDeselectOthers = 0x4;
            const int svsiEnsureVisible = 0x8;
            window.Document.SelectItem(item, svsiSelect | svsiDeselectOthers | svsiEnsureVisible);
        }
        catch { }
        finally
        {
            ReleaseComObject(item);
            ReleaseComObject(folder);
            ReleaseComObject(window);
        }
    }

    public void OnSearchFinished(IntPtr hwnd, bool executed)
    {
    }

    public IEnumerable<string> GetListItems(IntPtr hwnd)
        => ExplorerInlineSearchListItems.GetListItems(hwnd);

    public bool GetDockBounds(IntPtr hwnd, out AdapterRect rect)
    {
        rect = default;
        if (hwnd == IntPtr.Zero) return false;

        var contentView = ExplorerAdapterHelpers.FindContentView(hwnd);
        if (contentView != IntPtr.Zero && ExplorerAdapterHelpers.GetWindowRect(contentView, out var contentRect))
        {
            rect = new AdapterRect { Left = contentRect.Left, Top = contentRect.Top, Right = contentRect.Right, Bottom = contentRect.Bottom };
            return true;
        }

        var nativeRect = new ExplorerAdapterHelpers.RECT();
        var result = ExplorerAdapterHelpers.DwmGetWindowAttribute(hwnd, ExplorerAdapterHelpers.DWMWA_EXTENDED_FRAME_BOUNDS, out nativeRect, Marshal.SizeOf<ExplorerAdapterHelpers.RECT>());
        if (result == 0)
        {
            rect = new AdapterRect { Left = nativeRect.Left, Top = nativeRect.Top, Right = nativeRect.Right, Bottom = nativeRect.Bottom };
            return true;
        }

        if (ExplorerAdapterHelpers.GetWindowRect(hwnd, out nativeRect))
        {
            rect = new AdapterRect { Left = nativeRect.Left, Top = nativeRect.Top, Right = nativeRect.Right, Bottom = nativeRect.Bottom };
            return true;
        }

        return false;
    }

    public bool CanEnterActionsMode(IntPtr hwnd) => true;

    internal static bool ShouldDeferDirectOpenToApp(bool isDesktop, bool isDir, bool alwaysOpen)
        => isDesktop || (!isDir && alwaysOpen);

    internal static bool IsDesktopClassName(string className) =>
        className.Equals(DesktopWindowClass, StringComparison.OrdinalIgnoreCase) ||
        className.Equals(DesktopHostClass, StringComparison.OrdinalIgnoreCase);

    private bool TryLocateInExistingExplorer(string path, bool isDir, IntPtr explorerHwnd)
    {
        if (explorerHwnd == IntPtr.Zero) return false;
        dynamic? window = null;
        try
        {
            window = ExplorerAdapterHelpers.FindExplorerWindow(explorerHwnd);
            if (window == null) return false;
            var targetFolder = isDir ? path : Path.GetDirectoryName(path);
            if (string.IsNullOrWhiteSpace(targetFolder))
                return false;
            window.Navigate2(targetFolder);
            if (!isDir)
            {
                ExplorerAdapterHelpers.SelectItemInExplorerLater(path, explorerHwnd);
            }

            return true;
        }
        catch
        {
            return false;
        }
        finally
        {
            ReleaseComObject(window);
        }
    }

    private static void ReleaseComObject(object? comObject)
    {
        try
        {
            if (comObject != null && Marshal.IsComObject(comObject))
                Marshal.ReleaseComObject(comObject);
        }
        catch
        {
            // Best-effort cleanup; the RCW will still be reclaimed by the GC finalizer.
        }
    }
}
