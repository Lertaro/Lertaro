using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Media;
using Lertaro.App.Helpers.Visuals;

namespace Lertaro.App.Views.InlineSearchWindow.Helpers;

/// <summary>
/// Reads the inline card's monitor, DPI, work area, and available height for both sizing and positioning.
/// InlineCardMetrics holds the geometry calculations separately from desktop queries.
/// </summary>
internal static class InlineCardSpace
{
    private const int MdtEffectiveDpi = 0;
    private const uint MonitorDefaultToNearest = 2;

    [DllImport("Shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(POINT pt, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X; public int Y; }

    /// <summary>The monitor a window is on, for the DPI that window is being rendered at.</summary>
    internal static IntPtr MonitorForWindow(IntPtr hwnd) => MonitorFromWindow(hwnd, MonitorDefaultToNearest);

    /// <summary>The monitor a point is on, used before this window has a handle to ask about.</summary>
    internal static IntPtr MonitorForPoint(Point point) =>
        MonitorFromPoint(new POINT { X = point.X, Y = point.Y }, MonitorDefaultToNearest);

    /// <summary>The monitor's effective DPI as a scale factor, 1.0 when it cannot be read.</summary>
    internal static (double X, double Y) DpiScaleFor(IntPtr monitor)
    {
        if (monitor != IntPtr.Zero && GetDpiForMonitor(monitor, MdtEffectiveDpi, out var dpiX, out var dpiY) == 0 && dpiX > 0 && dpiY > 0)
            return (dpiX / 96.0, dpiY / 96.0);
        return (1.0, 1.0);
    }

    // Size and place against the same monitor. The desktop HWND can span multiple screens.
    internal static (Screen Screen, double X, double Y) TargetDisplayFor(Lertaro.App.InlineSearchWindow window)
    {
        var tracker = window.Manager.ExplorerTracker;
        var hwnd = tracker.IsDesktop ? new WindowInteropHelper(window).Handle : tracker.ActiveHwnd;
        if (tracker.IsDesktop && (!window.IsVisible || hwnd == IntPtr.Zero || WindowParking.IsParked(window)))
        {
            var mouse = Control.MousePosition;
            var scale = DpiScaleFor(MonitorForPoint(mouse));
            return (Screen.FromPoint(mouse), scale.X, scale.Y);
        }

        var dpi = DpiScaleFor(MonitorForWindow(hwnd));
        return (Screen.FromHandle(hwnd), dpi.X, dpi.Y);
    }

    // Center the fully expanded card so the input stays put as results grow downwards.
    internal static (double Left, double Top) DesktopAnchor(
        Rectangle work, double width, double fullCardHeight, double cardHeight = 0)
    {
        // All dimensions here are already in physical pixels.
        var height = Math.Min(fullCardHeight, work.Height * InlineCardMetrics.WorkingAreaHeightShare);
        var (left, top) = WindowCentering.CenterInWork(work.Left, work.Top, work.Width, work.Height, width, height, 1, 1);
        // Even the minimum row count or a long path banner may overrun a small screen.
        return (left, Math.Min(top, Math.Max(work.Top, work.Bottom - cardHeight)));
    }

    internal static bool TryGetDock(Core.Hook.ExplorerTracker tracker, out Core.Hook.ExplorerTracker.RECT rect)
    {
        rect = default;
        if (tracker.IsDesktop || !tracker.TryGetActiveWindowRect(out rect)) return false;
        // A shallow browser pane can still provide an exact corner. The minimum size is for inferred docks.
        var minimum = tracker.ActiveInlineAdapter is PluginSdk.Abstractions.Plugins.WindowAdapters.IInlineSearchDockAnchor ? 0 : 100;
        return rect.Right - rect.Left > minimum && rect.Bottom - rect.Top > minimum;
    }

    /// <summary>How much vertical room the card has right now, in DIP.</summary>
    /// <remarks>
    /// The monitor is the ANCHORED window's when there is one -- that is the screen this card has to share
    /// with it -- and this window's own otherwise. This window's DPI converts the physical working area back
    /// to DIP: the positioner places the card on the anchored window's monitor, so the two agree once it has
    /// settled, and a single wrong pass before that only re-sizes the card once.
    /// <paramref name="fullCardHeight"/> is what the caller counts as a card worth hanging outside at all,
    /// which only the caller can price: it is the card's own chrome and row budget.
    /// </remarks>
    internal static double AvailableHeight(Lertaro.App.InlineSearchWindow window, double fullCardHeight)
    {
        var tracker = window.Manager.ExplorerTracker;
        if (tracker.IsDesktop)
        {
            var (display, _, scaleY) = TargetDisplayFor(window);
            var work = display.WorkingArea;
            var anchor = DesktopAnchor(work, 0, fullCardHeight * scaleY);
            return Math.Min(work.Height * InlineCardMetrics.WorkingAreaHeightShare, work.Bottom - anchor.Top) / scaleY;
        }

        var dpiScaleY = VisualTreeHelper.GetDpi(window).DpiScaleY;
        if (dpiScaleY <= 0) dpiScaleY = 1.0;

        var hwnd = new WindowInteropHelper(window).Handle;
        var screen = tracker.ActiveHwnd != IntPtr.Zero
            ? Screen.FromHandle(tracker.ActiveHwnd)
            : hwnd != IntPtr.Zero
                ? Screen.FromHandle(hwnd)
                : Screen.FromPoint(Control.MousePosition);

        double activeWindowHeight = 0;
        double spaceBelow = 0;
        var spaceBelowAnchorTop = double.MaxValue;
        if (TryGetDock(tracker, out var rect))
        {
            if (window.Positioner.PlacedDockTopRight is { } corner)
                return Math.Min(screen.WorkingArea.Height * InlineCardMetrics.WorkingAreaHeightShare,
                    Math.Max(0, screen.WorkingArea.Bottom - corner.Y)) / dpiScaleY;
            activeWindowHeight = (rect.Bottom - rect.Top) / dpiScaleY;
            // To the MONITOR's bottom edge, taskbar included: the placement's room-below question is answered
            // the same way, and a budget measured from one line with the card hung from another is what made
            // a card sized to sit outside a window get drawn over it.
            spaceBelow = (screen.Bounds.Bottom - rect.Bottom) / dpiScaleY;

            // The edge the card's own top is anchored to when it has to lie over the window -- the same
            // choice CalculatePhysTop makes, so the height decided here is the height that placement can
            // actually keep on screen. Read from the positioner's last applied placement rather than asked of
            // the dialog again: this runs on the WPF UI thread, and a dialog whose widgets carry no window
            // handles answers that question through a synchronous call into its own process. No file list
            // remembered yet means the window's own top edge, which is what the placement falls back to too.
            var anchorTop = window.Positioner.PlacedFileList is { } fileList ? fileList.Top : rect.Top;
            spaceBelowAnchorTop = Math.Max(0, screen.WorkingArea.Bottom - anchorTop) / dpiScaleY;
        }

        return InlineCardMetrics.AvailableCardHeight(
            screen.WorkingArea.Height / dpiScaleY, activeWindowHeight, spaceBelow, spaceBelowAnchorTop, fullCardHeight);
    }
}
