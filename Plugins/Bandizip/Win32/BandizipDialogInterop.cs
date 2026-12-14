using System.Runtime.InteropServices;
using System.Text;

namespace Lertaro.Plugins.Bandizip.Win32;

// Bandizip dialog control IDs vary by release, but not by display language.
internal static class BandizipDialogInterop
{
    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern int GetDlgCtrlID(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    private static extern IntPtr GetParent(IntPtr hWnd);

    // SendMessageTimeout (not plain SendMessageTimeout-less GetWindowText) for the same reason as
    // WindowSwitcher's WindowEnumerator.cs and WinRAR's own WinRARDialogInterop.cs: a cross-process
    // GetWindowText/GetWindowTextLength can intermittently return empty when the target's message queue is
    // momentarily busy, with no exception or hang to signal it. CharSet.Unicode is required, not cosmetic --
    // without it this binds to the ANSI entry point and mangles non-ASCII path characters.
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, uint flags, uint timeoutMs, out IntPtr result);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam, StringBuilder lParam, uint flags, uint timeoutMs, out IntPtr result);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out RECT pvAttribute, int cbAttribute);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr SetFocus(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll")]
    private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, string lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    private const uint GW_CHILD = 5;
    private const uint GW_HWNDNEXT = 2;
    private const uint EM_SETSEL = 0x00B1;
    private const uint WM_SETTEXT = 0x000C;
    private const uint WM_GETTEXT = 0x000D;
    private const uint WM_GETTEXTLENGTH = 0x000E;
    private const uint WM_COMMAND = 0x0111;
    private const uint CBN_EDITCHANGE = 0x0005;
    private const uint SMTO_ABORTIFHUNG = 0x0002;
    private const uint GetTextTimeoutMs = 150;
    private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
    private const int SW_HIDE = 0;

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    private static string GetClassNameOf(IntPtr hWnd)
    {
        var sb = new StringBuilder(64);
        GetClassName(hWnd, sb, sb.Capacity);
        return sb.ToString();
    }

    // Walks every descendant (children, and their children) of hWnd via GetWindow(GW_CHILD)/(GW_HWNDNEXT)
    // rather than EnumChildWindows -- matches the approach already proven reliable for WinRARDialogInterop.
    private static IEnumerable<IntPtr> Descendants(IntPtr hWnd)
    {
        var child = GetWindow(hWnd, GW_CHILD);
        while (child != IntPtr.Zero)
        {
            yield return child;
            foreach (var grandchild in Descendants(child))
                yield return grandchild;
            child = GetWindow(child, GW_HWNDNEXT);
        }
    }

    // Keep the IDs of each dialog template together. Bandizip 8 renumbered both dialogs.
    public static (IntPtr Combo, IntPtr Edit) FindExtractControls(IntPtr dialog)
    {
        var combo = FindCombo(1026, 1032); // 8
        if (combo == IntPtr.Zero) combo = FindCombo(1021, 1024); // 7
        if (combo == IntPtr.Zero) return default;

        // 1001 is shared by editable combo boxes. Only the path combo's own edit is safe to write.
        var edit = FindById(combo, 1001, "Edit");
        return edit == IntPtr.Zero ? default : (combo, edit);

        IntPtr FindCombo(int comboId, int treeId)
        {
            var field = FindById(dialog, comboId, "ComboBox");
            return field != IntPtr.Zero && FindById(dialog, treeId, "SysTreeView32") != IntPtr.Zero
                ? field : IntPtr.Zero;
        }
    }

    public static IntPtr FindAddFilesPathEdit(IntPtr dialog)
    {
        var edit = FindEdit(1476, 1032, 1141, 1418); // 8
        return edit != IntPtr.Zero ? edit : FindEdit(1339, 1024, 1094, 1293); // 7

        IntPtr FindEdit(int editId, int treeId, int listId, int openId)
        {
            var field = FindById(dialog, editId, "Edit");
            return field != IntPtr.Zero && FindById(dialog, treeId, "SysTreeView32") != IntPtr.Zero
                && FindById(dialog, listId, "SysListView32") != IntPtr.Zero
                && FindById(dialog, openId, "Button") != IntPtr.Zero ? field : IntPtr.Zero;
        }
    }

    private static IntPtr FindById(IntPtr dialogHwnd, int id, string expectedClass)
    {
        foreach (var d in Descendants(dialogHwnd))
        {
            if (GetDlgCtrlID(d) == id && GetClassNameOf(d).Equals(expectedClass, StringComparison.OrdinalIgnoreCase))
                return d;
        }
        return IntPtr.Zero;
    }

    public static string GetText(IntPtr hWnd)
    {
        if (hWnd == IntPtr.Zero) return string.Empty;

        if (SendMessageTimeout(hWnd, WM_GETTEXTLENGTH, IntPtr.Zero, IntPtr.Zero, SMTO_ABORTIFHUNG, GetTextTimeoutMs, out var lengthResult) == IntPtr.Zero)
            return string.Empty;

        var len = lengthResult.ToInt32();
        if (len <= 0) return string.Empty;

        var sb = new StringBuilder(len + 1);
        if (SendMessageTimeout(hWnd, WM_GETTEXT, new IntPtr(sb.Capacity), sb, SMTO_ABORTIFHUNG, GetTextTimeoutMs, out _) == IntPtr.Zero)
            return string.Empty;

        return sb.ToString();
    }

    public static bool SetText(IntPtr hWnd, string text) => hWnd != IntPtr.Zero && SendMessage(hWnd, WM_SETTEXT, IntPtr.Zero, text) != IntPtr.Zero;

    // The combo's parent (not necessarily the outer dialog itself, though it is one and the same for this
    // particular dialog's flat layout) is what actually needs to see the notification -- WM_COMMAND
    // notifications always target the sending control's immediate parent, per standard Win32 dialog
    // routing, so this asks GetParent instead of assuming the caller's own hwnd is always correct.
    public static void NotifyEditChanged(IntPtr comboHwnd)
    {
        var parent = GetParent(comboHwnd);
        if (parent == IntPtr.Zero) return;
        var wParam = new IntPtr(GetDlgCtrlID(comboHwnd) | (int)(CBN_EDITCHANGE << 16));
        SendMessage(parent, WM_COMMAND, wParam, comboHwnd);
    }

    // Simulating a real text edit (see NotifyEditChanged) also wakes up Windows' own shell autocomplete
    // engine, which is separately attached to this Edit for path history -- it shows an "AutoCompleteWindow"
    // (plus a "SysShadow" drop-shadow window) as its own top-level popup, confirmed live. Neither is part of
    // the dialog's own window tree (autocomplete popups are always separate top-level windows, never
    // children), so they have to be found by scanning the dialog's OWNING PROCESS's other top-level windows
    // rather than by descending from dialogHwnd, and hidden rather than left to flash on screen for
    // something the user never actually typed.
    public static void SuppressAutoComplete(IntPtr dialogHwnd)
    {
        GetWindowThreadProcessId(dialogHwnd, out var processId);
        if (processId == 0) return;

        EnumWindows((hWnd, _) =>
        {
            GetWindowThreadProcessId(hWnd, out var candidateProcessId);
            if (candidateProcessId == processId && IsWindowVisible(hWnd))
            {
                var cls = GetClassNameOf(hWnd);
                if (cls.Equals("AutoCompleteWindow", StringComparison.OrdinalIgnoreCase) || cls.Equals("SysShadow", StringComparison.OrdinalIgnoreCase))
                    ShowWindow(hWnd, SW_HIDE);
            }
            return true;
        }, IntPtr.Zero);
    }

    // DWM's extended frame bounds (excludes the drop shadow) first, falling back to the plain window
    // rect -- same two-step ClassicFileDialogAdapter/WinRARDialogInterop already use for docking over
    // other apps' common dialogs.
    public static bool TryGetDialogRect(IntPtr dialogHwnd, out RECT rect)
    {
        if (DwmGetWindowAttribute(dialogHwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out rect, Marshal.SizeOf<RECT>()) == 0)
            return true;
        return GetWindowRect(dialogHwnd, out rect);
    }

    // Cross-thread/cross-process focus needs the AttachThreadInput dance -- SetFocus alone silently no-ops
    // when the calling thread isn't already attached to the target window's input queue. Same shape
    // ClassicFileDialogAdapter.RestoreFocus/WinRARDialogInterop.SetForegroundAndFocus already use. Also
    // selects the full text (EM_SETSEL) so the user can immediately overtype instead of clearing it first.
    public static bool SetForegroundAndFocus(IntPtr dialogHwnd, IntPtr controlHwnd)
    {
        var targetThread = GetWindowThreadProcessId(controlHwnd, out _);
        var currentThread = GetCurrentThreadId();
        var attached = false;
        try
        {
            if (targetThread != 0 && targetThread != currentThread)
                attached = AttachThreadInput(currentThread, targetThread, true);

            SetForegroundWindow(dialogHwnd);
            SetFocus(controlHwnd);
            SendMessage(controlHwnd, EM_SETSEL, IntPtr.Zero, (IntPtr)(-1));
            return true;
        }
        finally
        {
            if (attached) AttachThreadInput(currentThread, targetThread, false);
        }
    }
}
