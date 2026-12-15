using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Lertaro.PluginSdk;
using Lertaro.PluginSdk.Services;
using Lertaro.PluginSdk.Helpers;
using Lertaro.PluginSdk.Abstractions.Plugins.WindowAdapters;
using Lertaro.Plugins.CoreExtensions.InlineSearch;
namespace Lertaro.Plugins.CoreExtensions.FileDialog;

public class StandardFileDialogAdapter : IFileDialogAdapter
{
    public string Name => TranslationService.Get("Plugins_StandardFileDialogAdapterName");

    // Set by CanHandle for whichever hwnd it last matched -- read back by TargetIsFolderOnly below.
    // Safe as instance state (not per-hwnd) because this adapter, like every IFileDialogAdapter, is a
    // long-lived singleton tracking exactly one "currently active" dialog at a time (see
    // ExplorerTracker/InlineSearchNavigator), never two concurrently.
    private bool _lastMatchWasFolderOnly;

    public bool CanHandle(IntPtr hwnd, string className, string processName)
    {
        if (!className.Equals("#32770", StringComparison.OrdinalIgnoreCase))
            return false;
        // The address bar is the usual tell, but not the only one: a dialog whose address band is collapsed
        // or absent still carries the DirectUI shell view every IFileDialog frame draws its list in. Requiring
        // the bar alone made tssh's zenity folder picker fall to the legacy browse adapter, whose only lever
        // (BFFM_SETSELECTION) it ignores -- a navigation that returned true and did nothing.
        if (FindBreadcrumbParent(hwnd) == IntPtr.Zero && FindDescendantByClass(hwnd, "DUIViewWndClassName") == IntPtr.Zero)
            return false;
        _lastMatchWasFolderOnly = LooksLikeFolderOnlyPicker(hwnd);
        return true;
    }

    // True for a modern dialog opened via FOS_PICKFOLDERS (a "Browse For Folder"-style picker built on
    // the same IFileOpenDialog frame as a regular Open/Save dialog, as opposed to the legacy
    // SHBrowseForFolder dialog FolderBrowserDialogAdapter already covers). Determined empirically by
    // comparing a real modern file picker against a real modern folder picker: folder mode swaps out
    // the filename ComboBoxEx32 (control id 1148) for a plain Edit box (control id 1152) in the same
    // slot. Checking for id 1152's PRESENCE together with id 1148's ABSENCE (not either alone) is
    // deliberately conservative -- a single missing control could just mean an unrelated customization,
    // e.g. Office's Open dialog bolts extra panels (Recent/OneDrive/SharePoint) onto this same shell
    // frame via IFileDialogCustomize, but can't remove or renumber the shell's own built-in id-1148
    // combo since that part isn't Office's to customize, only add alongside.
    public bool TargetIsFolderOnly => _lastMatchWasFolderOnly;

    /// <summary>The dialog's own content region, found the same way Explorer's is.</summary>
    /// <remarks>
    /// The pane under the address bar first (<c>DUIViewWndClassName</c>), which is what the card is meant to
    /// cover and line its corner with; the shell view inside it (<c>SHELLDLL_DefView</c>) only when a dialog
    /// has no such pane. The two differ by the list's own column header: measured on a live Rimage "Add Folder"
    /// dialog, the pane is 370,550..1314,980 and the view 530,584..1314,980 -- the same right edge, a 34px lower
    /// top -- so anchoring on the view hung the card off the header row instead of off the dialog's content.
    /// WPS reports its equivalent as one widget already (KcfdContentWidget), so this is also what makes the
    /// two dialogs of this family corner-align the same way.
    /// </remarks>
    public bool TryGetFileListBounds(IntPtr hwnd, out AdapterRect bounds)
    {
        bounds = default;
        var content = FindWindowEx(hwnd, IntPtr.Zero, "DUIViewWndClassName", null);
        if (content == IntPtr.Zero) content = ExplorerAdapterHelpers.FindContentView(hwnd);
        if (content == IntPtr.Zero || !GetWindowRect(content, out var r)) return false;

        bounds = new AdapterRect { Left = r.Left, Top = r.Top, Right = r.Right, Bottom = r.Bottom };
        return true;
    }

    private static bool LooksLikeFolderOnlyPicker(IntPtr hwnd)
    {
        var hasFileNameCombo = FindDescendant(hwnd, "ComboBoxEx32", 1148) != IntPtr.Zero;
        var hasFolderEdit = FindDescendant(hwnd, "Edit", 1152) != IntPtr.Zero;
        return hasFolderEdit && !hasFileNameCombo;
    }

    public string? GetCurrentPath(IntPtr hwnd)
    {
        try
        {
            if (hwnd == IntPtr.Zero) return null;
            var breadcrumbParent = FindBreadcrumbParent(hwnd);
            if (breadcrumbParent != IntPtr.Zero)
            {
                var child = FindWindowEx(breadcrumbParent, IntPtr.Zero, "ToolbarWindow32", null);
                while (child != IntPtr.Zero)
                {
                    var textSb = new StringBuilder(1024);
                    // SendMessageTimeout, not SendMessage: this read runs on the hook process's
                    // polling thread, and a hung dialog would park that thread forever.
                    // SMTO_ABORTIFHUNG degrades a wedged dialog to an empty read instead.
                    if (SendMessageTimeout(child, WM_GETTEXT, (IntPtr)textSb.Capacity, textSb, SMTO_ABORTIFHUNG, GetTextTimeoutMs, out _) == IntPtr.Zero)
                        return null;
                    var text = textSb.ToString().Trim();
                    var potentialPath = text;
                    var colonIndex = text.IndexOf(':');
                    if (colonIndex >= 0)
                    {
                        var isDriveLetter = colonIndex == 1 && text.Length >= 2 &&
                            ((text[0] >= 'a' && text[0] <= 'z') || (text[0] >= 'A' && text[0] <= 'Z'));
                        if (!isDriveLetter && colonIndex + 1 < text.Length)
                            potentialPath = text.Substring(colonIndex + 1).Trim();
                    }

                    if (!string.IsNullOrEmpty(potentialPath))
                    {
                        var resolved = ShellPathHelper.ResolveSpecialFolder(potentialPath);
                        var isValid = Path.IsPathRooted(resolved);

                        if (isValid) return resolved;
                    }
                    child = FindWindowEx(breadcrumbParent, child, "ToolbarWindow32", null);
                }
            }
        }
        catch { }
        return null;
    }

    public bool NavigateTo(IntPtr hwnd, string targetPath) =>
        NavigateTo(hwnd, targetPath, static () => Thread.Sleep(300), GetForegroundWindow);

    // The hook calls navigation on a worker thread. Wait here so a refused/failed Enter returns false
    // to its caller, rather than reporting success before the delayed operation has even started.
    internal bool NavigateTo(IntPtr hwnd, string targetPath, Action waitForEdit, Func<IntPtr> foregroundWindow)
    {
        if (!Monitor.TryEnter(_navigationGate))
            return StandardDialogNavigation.Refuse(hwnd, targetPath, "another navigation already holds the navigation gate", foregroundWindow);
        try
        {
            var foreground = foregroundWindow();
            if (!DialogEditVerifier.IsDialogForeground(hwnd, () => foreground))
                return StandardDialogNavigation.Refuse(hwnd, targetPath, "dialog is not foreground", () => foreground);
            if (DialogEditVerifier.Matches(GetCurrentPath(hwnd), targetPath))
            {
                Logger.Log($"[StandardFileDialogAdapter] 0x{hwnd.ToInt64():x} is already at '{targetPath}'; nothing to navigate.", LogLevel.Debug);
                return true;
            }
            var name = FindNameEdit(hwnd);
            var folder = Path.EndsInDirectorySeparator(targetPath) || Directory.Exists(targetPath);
            if (!folder && !File.Exists(targetPath))
                return StandardDialogNavigation.Refuse(hwnd, targetPath, "target is neither an existing folder nor an existing file", () => foreground);
            return StandardDialogNavigation.Navigate(hwnd, name, targetPath, folder, waitForEdit,
                foregroundWindow, GetCurrentPath, folderPicker: folder && LooksLikeFolderOnlyPicker(hwnd));
        }
        finally { Monitor.Exit(_navigationGate); }
    }

    // Concurrent follow-folder and menu requests must not share the dialog's edit buffer.
    private readonly object _navigationGate = new();

    public bool GetDockBounds(IntPtr hwnd, out AdapterRect rect)
    {
        rect = default;
        if (hwnd == IntPtr.Zero) return false;
        var nativeRect = new RECT();
        var result = DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out nativeRect, Marshal.SizeOf<RECT>());
        if (result == 0)
        {
            rect = new AdapterRect { Left = nativeRect.Left, Top = nativeRect.Top, Right = nativeRect.Right, Bottom = nativeRect.Bottom };
            return true;
        }
        if (GetWindowRect(hwnd, out nativeRect))
        {
            rect = new AdapterRect { Left = nativeRect.Left, Top = nativeRect.Top, Right = nativeRect.Right, Bottom = nativeRect.Bottom };
            return true;
        }
        return false;
    }

    public bool RestoreFocus(IntPtr hwnd)
    {
        try
        {
            var targetEdit = FindNameEdit(hwnd);
            if (targetEdit == IntPtr.Zero) return false;
            var targetThread = GetWindowThreadProcessId(targetEdit, out var _);
            var currentThread = GetCurrentThreadId();
            var attached = false;
            try
            {
                if (targetThread != 0 && targetThread != currentThread)
                    attached = AttachThreadInput(currentThread, targetThread, true);

                SetForegroundWindow(hwnd);
                SetFocus(targetEdit);
                PostMessage(targetEdit, EM_SETSEL, IntPtr.Zero, (IntPtr)(-1));
                return true;
            }
            finally
            {
                if (attached) AttachThreadInput(currentThread, targetThread, false);
            }
        }
        catch { return false; }
    }

    #region Win32 API Helpers
    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
    private static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string? lpszClass, string? lpszWindow);
    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);
    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern int SendMessage(IntPtr hWnd, uint Msg, IntPtr wParam, StringBuilder lParam);
    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint Msg, IntPtr wParam, StringBuilder lParam, uint fuFlags, uint uTimeout, out IntPtr lpdwResult);
    private const uint SMTO_ABORTIFHUNG = 0x0002;
    private const uint GetTextTimeoutMs = 500;
    [DllImport("user32.dll")]
    private static extern int GetDlgCtrlID(IntPtr hWnd);
    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out RECT pvAttribute, int cbAttribute);
    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")]
    private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);
    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")]
    private static extern IntPtr SetFocus(IntPtr hWnd);
    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

    private const uint WM_GETTEXT = 0x000D;
    private const uint EM_SETSEL = 0x00B1;
    private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    private delegate bool EnumChildProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumChildWindows(IntPtr hwndParent, EnumChildProc lpEnumFunc, IntPtr lParam);

    private static IntPtr FindBreadcrumbParent(IntPtr parent) => FindDescendantByClass(parent, "Breadcrumb Parent");

    internal static IntPtr FindDescendantByClass(IntPtr parent, string className)
    {
        if (parent == IntPtr.Zero) return IntPtr.Zero;
        var result = IntPtr.Zero;
        EnumChildWindows(parent, (childHwnd, lParam) =>
        {
            var classNameSb = new StringBuilder(256);
            GetClassName(childHwnd, classNameSb, classNameSb.Capacity);
            if (classNameSb.ToString().Equals(className, StringComparison.OrdinalIgnoreCase))
            {
                result = childHwnd;
                return false;
            }
            return true;
        }, IntPtr.Zero);
        return result;
    }

    private static IntPtr FindDescendant(IntPtr parent, string className, int controlId)
    {
        if (parent == IntPtr.Zero) return IntPtr.Zero;
        var result = IntPtr.Zero;
        EnumChildWindows(parent, (childHwnd, lParam) =>
        {
            var classNameSb = new StringBuilder(256);
            GetClassName(childHwnd, classNameSb, classNameSb.Capacity);
            if (classNameSb.ToString().Equals(className, StringComparison.OrdinalIgnoreCase) && GetDlgCtrlID(childHwnd) == controlId)
            {
                result = childHwnd;
                return false;
            }
            return true;
        }, IntPtr.Zero);
        return result;
    }

    private static IntPtr FindNameEdit(IntPtr dialog)
    {
        var combo = FindDescendant(dialog, "ComboBoxEx32", 1148);
        if (combo != IntPtr.Zero) return FindDescendantByClass(combo, "Edit");
        var edit = FindDescendant(dialog, "Edit", 1152);
        if (edit != IntPtr.Zero) return edit;

        // The DirectUI Save As frame hosts the name in a FloatNotifySink combo. Its address edit
        // lives under Address Band Root and its search edit under the search box.
        var shellView = FindDescendantByClass(dialog, "DUIViewWndClassName");
        return shellView == IntPtr.Zero ? IntPtr.Zero : FindDescendant(shellView, "Edit", 1001);
    }
    #endregion
}
