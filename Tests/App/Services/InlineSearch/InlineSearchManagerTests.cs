using Lertaro.App.Services;
using System.Windows;
using System.Windows.Interop;

namespace Lertaro.App.Tests.Services.InlineSearch;

// The hook flags are the only inline-search state that lives outside this process: they tell the elevated hook
// which keystrokes to forward instead of letting them through. Win32 destroys the card together with the dialog
// that owns it, so the reset has to survive a manager with no cached window -- otherwise the flags stay true and
// every Enter/Backspace/IME key is swallowed in windows the hook does not recognize as text inputs.
[TestClass]
[DoNotParallelize] // InlineSearchManager is a process-wide singleton.
public sealed class InlineSearchManagerTests
{
    [StaTestMethod]
    public void Deactivation_OnlyClosesWhenFocusLeavesTheDockedDialogAndItsWindows()
    {
        var dialog = new Window();
        var popup = new Window();
        var other = new Window();
        try
        {
            var host = new WindowInteropHelper(dialog).EnsureHandle();
            var owned = new WindowInteropHelper(popup) { Owner = host }.EnsureHandle();
            var unrelated = new WindowInteropHelper(other).EnsureHandle();
            bool ShouldClose(nint foreground, bool active = false) =>
                InlineSearchManager.ShouldCloseAfterDeactivation((host, true), foreground, 123, active);

            Assert.IsFalse(ShouldClose(host));
            Assert.IsFalse(ShouldClose(owned));
            Assert.IsFalse(ShouldClose(123));
            Assert.IsFalse(ShouldClose(unrelated, active: true));
            Assert.IsTrue(ShouldClose(unrelated));
            Assert.IsTrue(ShouldClose(0));
        }
        finally
        {
            popup.Close();
            dialog.Close();
            other.Close();
        }
    }

    [TestMethod]
    public void CloseInlineSearch_WithNoCachedCard_ClearsTheHookFlags()
    {
        var manager = InlineSearchManager.Instance;
        manager.Window = null;
        manager.KeyboardHook.IsInlineSearchVisible = true;
        manager.KeyboardHook.IsInlineWindowOnScreen = true;

        manager.CloseInlineSearch("test: card destroyed by its host");

        Assert.IsFalse(manager.KeyboardHook.IsInlineSearchVisible,
            "a destroyed card must not leave the hook forwarding keystrokes to it");
        Assert.IsFalse(manager.KeyboardHook.IsInlineWindowOnScreen,
            "a destroyed card must not leave the hook treating it as on screen");
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(200)]
    public void LogoDismissal_BlocksAutomaticRefreshUntilLeavingTheHost(int nextHost)
    {
        var summon = new InlineSearchWindowSummonSupport(InlineSearchManager.Instance);
        summon.DismissForHost(100);
        summon.ObserveHost(100);
        Assert.IsFalse(summon.AllowsAutomaticSummon(100));
        summon.ObserveHost(nextHost);
        Assert.AreEqual(nextHost != 0, summon.AllowsAutomaticSummon(nextHost));
        summon.ObserveHost(100);
        Assert.IsTrue(summon.AllowsAutomaticSummon(100));
    }

    // Hiding a foreground window makes the OS hand the foreground to whatever comes next in z-order, which
    // is how dismissing the card left some other app's window in front of Explorer.
    [TestMethod]
    public void ShouldRestoreHostForeground_WhenTheCardHeldIt_HandsItBackToTheHost() => Assert.IsTrue(InlineSearchManager.ShouldRestoreHostForeground(
            new IntPtr(0x100), foregroundAtHide: new IntPtr(0x200), ownHwnd: new IntPtr(0x200)));

    [TestMethod]
    public void ShouldRestoreHostForeground_WhenSomethingElseTookIt_LeavesItAlone() =>
        // Closing because the user left Explorer, or clicked into another app: the card no longer holds the
        // foreground, so restoring would drag them back to where they were typing.
        Assert.IsFalse(InlineSearchManager.ShouldRestoreHostForeground(
            new IntPtr(0x100), foregroundAtHide: new IntPtr(0x300), ownHwnd: new IntPtr(0x200)));

    [TestMethod]
    public void ShouldRestoreHostForeground_WithNoKnownHost_DoesNotRestore()
    {
        Assert.IsFalse(InlineSearchManager.ShouldRestoreHostForeground(
            IntPtr.Zero, foregroundAtHide: new IntPtr(0x200), ownHwnd: new IntPtr(0x200)));
        // A host that is the card itself has nothing to hand the foreground back to.
        Assert.IsFalse(InlineSearchManager.ShouldRestoreHostForeground(
            new IntPtr(0x200), foregroundAtHide: new IntPtr(0x200), ownHwnd: new IntPtr(0x200)));
    }
}
