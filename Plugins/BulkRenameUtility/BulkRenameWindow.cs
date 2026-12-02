using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Accessibility;
using Lertaro.PluginSdk.Abstractions.Plugins.WindowAdapters;

namespace Lertaro.Plugins.BulkRenameUtility;

internal static class BulkRenameWindow
{
    private const int TreeId = 1000, ListId = 1001, AddressId = 1288;
    private const uint AbortIfHung = 2;

    internal static bool Matches(nint hwnd, string className, string processName) =>
        className == "#32770" && string.Equals(processName, "Bulk Rename Utility", StringComparison.OrdinalIgnoreCase)
        && IsMainWindow(hwnd);

    internal static bool IsMainWindow(nint hwnd) =>
        hwnd != 0 && Control(hwnd, AddressId, "MFCEditBrowse") != 0 && Control(hwnd, TreeId, "SysTreeView32") != 0
        && Control(hwnd, ListId, "SysListView32") != 0;

    private static nint Control(nint window, int id, string className)
    {
        var control = GetDlgItem(window, id);
        var buffer = new StringBuilder(64);
        return control != 0 && GetClassNameW(control, buffer, buffer.Capacity) > 0 && buffer.ToString() == className
            ? control : 0;
    }

    internal static bool IsBrowserPane(nint hwnd, string className) => hwnd != 0 && className switch
    {
        "SysTreeView32" => GetDlgCtrlID(hwnd) == TreeId,
        "SysListView32" => GetDlgCtrlID(hwnd) == ListId,
        _ => false
    };

    internal static bool GetPaneBounds(nint hwnd, out AdapterRect rect) =>
        GetWindowRect(Control(hwnd, ListId, "SysListView32"), out rect) && rect.Right > rect.Left && rect.Bottom > rect.Top;

    internal static Point? GetDockTopRight(nint hwnd)
    {
        if (!GetPaneBounds(hwnd, out var list)) return null;
        var header = Control(GetDlgItem(hwnd, ListId), 0, "SysHeader32");
        AdapterRect? visibleHeader = IsWindowVisible(header) && GetWindowRect(header, out var rect) ? rect : null;
        return DockTopRight(list, visibleHeader);
    }

    internal static Point DockTopRight(AdapterRect list, AdapterRect? header)
    {
        // A horizontally scrolled header can extend past the visible list viewport.
        if (header is { } h && h.Top >= list.Top && h.Top < list.Bottom && h.Bottom > h.Top
            && Math.Min(h.Right, list.Right) > Math.Max(h.Left, list.Left))
        {
            // The header can stop before a vertical scrollbar. Mirror its top border inset on the
            // list's right edge so the card stays flush with the pane even when the columns scroll.
            return new(list.Right - (h.Top - list.Top), h.Top);
        }
        return new(list.Right, list.Bottom);
    }

    internal static string? Folder(nint hwnd)
    {
        var address = Control(hwnd, AddressId, "MFCEditBrowse");
        var value = new StringBuilder(32768);
        if (address == 0 || SendMessageTimeoutW(address, 0x000D, value.Capacity, value, AbortIfHung, 200, out var length) == 0
            || length == 0 || length >= value.Capacity - 1) return null;
        var path = value.ToString();
        return Path.IsPathFullyQualified(path) ? Path.TrimEndingDirectorySeparator(path) : null;
    }

    internal static bool GoTo(nint hwnd, string path, string? selectName)
    {
        if (!Path.IsPathFullyQualified(path) || !IsMainWindow(hwnd) || !IsWindowEnabled(hwnd)) return false;
        var folder = Path.TrimEndingDirectorySeparator(path);
        var address = GetDlgItem(hwnd, AddressId);
        var tree = GetDlgItem(hwnd, TreeId);
        var list = GetDlgItem(hwnd, ListId);
        if (GetForegroundWindow() != hwnd && !SetForegroundWindow(hwnd)) return false;
        if (!string.Equals(Folder(hwnd), folder, StringComparison.OrdinalIgnoreCase))
        {
            var previous = SelectedTreeItem(tree);
            // BRU commits Return only while its own address control holds keyboard focus.
            // WM_SETTEXT alone changes the displayed path while the tree and file list stay put.
            if (!FocusControl(hwnd, address) || SendMessageTimeoutW(address, 0x000C, 0, folder,
                AbortIfHung, 300, out var written) == 0 || written == 0
                || !string.Equals(Folder(hwnd), folder, StringComparison.OrdinalIgnoreCase)
                || GetForegroundWindow() != hwnd || FocusedControl(hwnd) != address) return false;
            if (!PostMessageW(address, 0x100, 13, 1) || !PostMessageW(address, 0x101, 13, unchecked((int)0xc0000001)))
                return false;
            var wait = Stopwatch.StartNew();
            while (true)
            {
                var selected = SelectedTreeItem(tree);
                if (selected != 0 && selected != previous && string.Equals(Folder(hwnd), folder, StringComparison.OrdinalIgnoreCase))
                    break;
                if (wait.ElapsedMilliseconds >= 1500 || GetForegroundWindow() != hwnd || !IsWindowEnabled(hwnd)) return false;
                Thread.Sleep(25);
            }
        }
        if (GetForegroundWindow() != hwnd || !IsWindowEnabled(hwnd)) return false;
        FocusControl(hwnd, list);
        if (selectName != null)
        {
            var timer = Stopwatch.StartNew();
            while (GetForegroundWindow() == hwnd && string.Equals(Folder(hwnd), folder, StringComparison.OrdinalIgnoreCase))
            {
                if (TrySelectListedItem(list, selectName, timer) || timer.ElapsedMilliseconds >= 1000) break;
                Thread.Sleep(40);
            }
        }
        return true;
    }

    private static nint SelectedTreeItem(nint tree) =>
        SendMessageTimeoutW(tree, 0x110A, 9, 0, AbortIfHung, 200, out var item) != 0 ? item : 0; // TVGN_CARET

    private static bool FocusControl(nint dialog, nint control) =>
        SendMessageTimeoutW(dialog, 0x0028, control, 1, AbortIfHung, 300, out _) != 0 && FocusedControl(dialog) == control;

    private static nint FocusedControl(nint window)
    {
        var info = new GuiThreadInfo { Size = Marshal.SizeOf<GuiThreadInfo>() };
        var thread = GetWindowThreadProcessId(window, out _);
        return thread != 0 && GetGUIThreadInfo(thread, ref info) ? info.Focus : 0;
    }

    // File filters can hide the requested item. The containing folder is still the user's destination.
    private static bool TrySelectListedItem(nint list, string name, Stopwatch timer)
    {
        var iid = typeof(IAccessible).GUID;
        if (AccessibleObjectFromWindow(list, 0xfffffffc, ref iid, out var items) != 0 || items == null) return false;
        try
        {
            var count = items.accChildCount;
            for (var id = 1; id <= count && timer.ElapsedMilliseconds < 1000; id++)
                if (string.Equals(items.get_accName(id), name, StringComparison.OrdinalIgnoreCase))
                {
                    items.accSelect(3, id); // SELFLAG_TAKEFOCUS | SELFLAG_TAKESELECTION
                    return (Convert.ToInt32(items.get_accState(id)) & 2) != 0
                        && string.Equals(items.get_accName(id), name, StringComparison.OrdinalIgnoreCase);
                }
        }
        // BRU rebuilds the list asynchronously after moving the tree caret. A child ID from
        // the old listing can disappear between accChildCount, accName and accSelect.
        catch (ArgumentException) { }
        catch (COMException) { }
        finally { Marshal.ReleaseComObject(items); }
        return false;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GuiThreadInfo
    {
        public int Size, Flags;
        public nint Active, Focus, Capture, Menu, Move, Caret;
        public AdapterRect CaretRect;
    }

    [DllImport("user32.dll")] private static extern nint GetDlgItem(nint hwnd, int id);
    [DllImport("user32.dll")] private static extern int GetDlgCtrlID(nint hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetClassNameW(nint hwnd, StringBuilder value, int length);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint hwnd, out AdapterRect rect);
    [DllImport("user32.dll")] private static extern bool IsWindowEnabled(nint hwnd);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool GetGUIThreadInfo(uint thread, ref GuiThreadInfo info);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, out uint process);
    [DllImport("user32.dll", ExactSpelling = true)] private static extern bool PostMessageW(nint hwnd, uint msg, nint wp, nint lp);
    [DllImport("user32.dll", ExactSpelling = true)] private static extern nint SendMessageTimeoutW(nint hwnd, uint msg, nint wp, nint lp, uint flags, uint timeout, out nint result);
    [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)] private static extern nint SendMessageTimeoutW(nint hwnd, uint msg, nint wp, StringBuilder lp, uint flags, uint timeout, out nint result);
    [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)] private static extern nint SendMessageTimeoutW(nint hwnd, uint msg, nint wp, string lp, uint flags, uint timeout, out nint result);
    [DllImport("oleacc.dll")] private static extern int AccessibleObjectFromWindow(nint hwnd, uint id, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IAccessible? accessible);
}
