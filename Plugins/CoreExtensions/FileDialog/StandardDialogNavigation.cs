using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Lertaro.PluginSdk;

namespace Lertaro.Plugins.CoreExtensions.FileDialog;

internal static class StandardDialogNavigation
{
    internal static bool Navigate(nint dialog, nint name, string path, bool folder, Action waitForEdit,
        Func<nint> foreground, Func<nint, string?> currentPath)
    {
        var original = name == 0 ? null : DialogEditVerifier.ReadText(name);
        if (name != 0 && original == null) return false;

        bool Active() => DialogEditVerifier.IsDialogForeground(dialog, foreground);
        bool Arrived() => DialogEditVerifier.Matches(currentPath(dialog), path);
        bool NamePreserved() => name == 0 || IsChild(dialog, name) && DialogEditVerifier.ReadText(name) == original;

        if (folder)
        {
            var band = StandardFileDialogAdapter.FindDescendantByClass(dialog, "Address Band Root");
            if (band != 0)
            {
                nint AddressEdit() => StandardFileDialogAdapter.FindDescendantByClass(band, "Edit");
                if (!IsWindowVisible(AddressEdit()))
                {
                    if (!Active() || !PostKey(dialog, 0x73)) return false; // F4 opens the address box.
                    if (!WaitFor(() => IsWindowVisible(AddressEdit()), Active, 500)) return false;
                }
                var edit = AddressEdit();
                if (edit == 0 || !IsChild(dialog, edit) || !Active() || !NamePreserved()) return false;
                // Keep directory intent even if a network path disappears before the dialog reads it.
                var address = Path.EndsInDirectorySeparator(path) ? path : path + '\\';
                if (!SetText(edit, address) || !DialogEditVerifier.CanSubmit(dialog, edit, address, foreground)
                    || !IsWindowVisible(edit) || !PostKey(edit, 13)) return false;
                return WaitFor(Arrived, Active, 2500) && NamePreserved();
            }
        }

        if (name == 0 || original == null || !Active() || !NamePreserved()) return false;
        var value = folder && !Path.EndsInDirectorySeparator(path) ? path + '\\' : path;
        if (!Send(name, 0x00B0, 0, 0, out var selection)) return false; // EM_GETSEL
        if (!SetText(name, value)) return false;
        var restore = folder;
        try
        {
            waitForEdit();
            if (!DialogEditVerifier.CanSubmit(dialog, name, value, foreground)) return false;
            if (!folder)
            {
                // The modal dialog routes Return through its focused control.
                if (!Send(dialog, 0x0028, name, 1, out _)) return false; // WM_NEXTDLGCTL
                return DialogEditVerifier.CanSubmit(dialog, name, value, foreground) && PostKey(name, 13);
            }

            // Deliver the directory submission synchronously. A queued Enter could arrive after
            // cleanup and submit the restored document name. A timed-out delivery is indeterminate.
            restore = false;
            if (!Send(dialog, 0x0111, 1, 0, out _)) return false; // WM_COMMAND, IDOK
            restore = true;
            if (!WaitFor(Arrived, Active, 2500)) return false;
        }
        finally
        {
            if (restore)
                RestoreName(dialog, name, value, original, selection);
        }
        return NamePreserved();
    }

    private static void RestoreName(nint dialog, nint name, string temporaryPath, string original, nint selection)
    {
        for (var attempt = 0; attempt < 2; attempt++)
        {
            // A user edit or a closed dialog ends our ownership of the field, including between attempts.
            if (!IsChild(dialog, name) || DialogEditVerifier.ReadText(name) != temporaryPath) return;
            SetText(name, original);
            if (IsChild(dialog, name) && DialogEditVerifier.ReadText(name) == original)
            {
                Send(name, 0x00B1, (int)selection & 0xffff, ((int)selection >> 16) & 0xffff, out _);
                return;
            }
        }
    }

    private static bool WaitFor(Func<bool> completed, Func<bool> active, int timeoutMs)
    {
        var timer = Stopwatch.StartNew();
        do
        {
            if (!active()) return false;
            if (completed()) return true;
            Thread.Sleep(25);
        } while (timer.ElapsedMilliseconds < timeoutMs);
        Logger.Log("[StandardFileDialogAdapter] Timed out waiting for folder navigation.", LogLevel.Debug);
        return false;
    }

    private static bool PostKey(nint window, int key) =>
        PostMessageW(window, 0x100, key, 1) && PostMessageW(window, 0x101, key, unchecked((int)0xc0000001));

    private static bool SetText(nint edit, string value) =>
        SendMessageTimeoutW(edit, 0x000C, 0, value, 2, 300, out var accepted) != 0 && accepted != 0;

    private static bool Send(nint window, uint msg, nint wp, nint lp, out nint result) =>
        SendMessageTimeoutW(window, msg, wp, lp, 2, 500, out result) != 0;

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool IsChild(nint parent, nint child);
    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool PostMessageW(nint window, uint msg, nint wp, nint lp);
    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern nint SendMessageTimeoutW(nint window, uint msg, nint wp, nint lp, uint flags, uint timeout, out nint result);
    [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern nint SendMessageTimeoutW(nint window, uint msg, nint wp, string text, uint flags, uint timeout, out nint result);
}
