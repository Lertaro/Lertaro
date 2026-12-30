using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Lertaro.PluginSdk.Abstractions.Plugins.WindowAdapters;
using Lertaro.PluginSdk.Helpers;

namespace Lertaro.Plugins.Tessoa;

internal sealed record TessoaWindow(nint Handle, int Pid, string Image, bool IsPicker = false)
{
    internal const string PickerClass = "tessoa.picker";

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out int processId);

    [DllImport("user32.dll")]
    private static extern nint GetAncestor(nint window, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetClassNameW")]
    private static extern int GetClassName(nint window, StringBuilder className, int maxCount);

    [DllImport("user32.dll")]
    private static extern bool IsWindow(nint window);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(nint window);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(nint window);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(nint window, out Rect rect);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(nint window, int attribute, out Rect rect, int size);

    private const int DwmwaExtendedFrameBounds = 9;

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    internal static bool IsPickerClass(string? className) =>
        string.Equals(className, PickerClass, StringComparison.Ordinal);

    internal static TessoaWindow? From(nint hwnd)
    {
        if (hwnd == 0 || GetAncestor(hwnd, 2) != hwnd || GetWindowThreadProcessId(hwnd, out var pid) == 0)
            return null;
        try
        {
            using var process = Process.GetProcessById(pid);
            if (!process.ProcessName.Equals("tessoa", StringComparison.OrdinalIgnoreCase)) return null;
            var image = process.MainModule?.FileName;
            if (image == null || !Path.GetFileName(image).Equals("tessoa.exe", StringComparison.OrdinalIgnoreCase)) return null;
            var className = new StringBuilder(64);
            GetClassName(hwnd, className, className.Capacity);
            return new(hwnd, pid, image, IsPickerClass(className.ToString()));
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or ArgumentException) { return null; }
    }

    internal static IEnumerable<TessoaWindow> Visible() => OpenFolderWindowEnumerator.FindVisibleWindows(
        hwnd => OpenFolderWindowEnumerator.GetProcessName(hwnd).Equals("tessoa", StringComparison.OrdinalIgnoreCase))
        .Select(From).OfType<TessoaWindow>();

    internal static bool Exists(nint hwnd) => hwnd != 0 && IsWindow(hwnd);

    internal static bool IsLiveAndVisible(nint hwnd) => Exists(hwnd) && IsWindowVisible(hwnd);

    internal static bool Activate(nint hwnd) => Exists(hwnd) && SetForegroundWindow(hwnd);

    internal static bool TryGetBounds(nint hwnd, out AdapterRect rect)
    {
        rect = default;
        if (!Exists(hwnd)) return false;
        if (DwmGetWindowAttribute(hwnd, DwmwaExtendedFrameBounds, out var bounds, Marshal.SizeOf<Rect>()) != 0
            && !GetWindowRect(hwnd, out bounds)) return false;
        rect = new() { Left = bounds.Left, Top = bounds.Top, Right = bounds.Right, Bottom = bounds.Bottom };
        return true;
    }
}
