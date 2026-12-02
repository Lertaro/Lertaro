using System.Windows.Threading;

using Lertaro.App.Services.ShellMenu.QuickNav;
namespace Lertaro.App.Views.InlineSearchWindow.Helpers;

// Opens Quick Navigation from the inline search-box icon.
internal static class InlineSearchWindowQuickNavWiring
{
    public static void Attach(Lertaro.App.InlineSearchWindow window)
    {
        window.SearchBox.IconMiddleClicked += window.Manager.DismissFromLogo;
        // The card can be parked and reused on a different host.
        window.SearchBox.IconLeftClicked += (x, y) =>
        {
            if (window.Manager.ExplorerTracker.IsActiveWindowDialog)
            {
                window.ResetInlineSearchAndFocusDialog();
                ShowQuickNavWhenDialogForeground(window, window.Manager.ExplorerTracker.ActiveHwnd, x, y);
            }
        };
    }

    // Mirrors QuickSearchWindowFocusHelper.FocusWhenForeground's own polling pattern for the
    // identical problem: a requested SetForegroundWindow (here, ResetInlineSearchAndFocusDialog's) doesn't
    // land synchronously with the call that asked for it. Same 10ms/200ms cadence -- if the deadline is
    // hit without the dialog ever reporting foreground (something else is holding it), still shows the
    // menu rather than silently doing nothing.
    private static void ShowQuickNavWhenDialogForeground(Lertaro.App.InlineSearchWindow window, IntPtr dialogHwnd, int x, int y)
    {
        var deadline = Environment.TickCount64 + 200;
        var timer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(10) };
        timer.Tick += (s, e) =>
        {
            var isForeground = dialogHwnd == IntPtr.Zero || InlineSearchWindowNativeMethods.GetForegroundWindow() == dialogHwnd;
            if (!isForeground && Environment.TickCount64 < deadline)
                return;

            timer.Stop();
            QuickNavigationMenu.Show(x, y);
        };
        timer.Start();
    }
}
