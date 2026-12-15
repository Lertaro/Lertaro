using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Lertaro.PluginSdk;

namespace Lertaro.Plugins.CoreExtensions.FileDialog;

internal static class StandardDialogNavigation
{
    internal static bool Navigate(nint dialog, nint name, string path, bool folder, Action waitForEdit,
        Func<nint> foreground, Func<nint, string?> currentPath, bool folderPicker = false)
    {
        var original = name == 0 ? null : DialogEditVerifier.ReadText(name);
        if (name != 0 && original == null)
            return Refuse(dialog, path, $"name field 0x{name.ToInt64():x} did not answer the text read", foreground);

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
                    if (!Active())
                        return Refuse(dialog, path, "dialog is not foreground before opening the address box", foreground);
                    if (!PostKey(dialog, 0x73)) // F4 opens the address box.
                        return Refuse(dialog, path, "failed to post F4 to open the address box", foreground);
                    if (!WaitFor(() => IsWindowVisible(AddressEdit()), Active, 500, dialog, path, foreground,
                        "the address box to become visible")) return false;
                }
                var edit = AddressEdit();
                if (edit == 0)
                    return Refuse(dialog, path, "address box edit was not found", foreground);
                if (!IsChild(dialog, edit))
                    return Refuse(dialog, path, "address box edit is not a child of the dialog", foreground);
                if (!Active())
                    return Refuse(dialog, path, "dialog is not foreground before filling the address box", foreground);
                if (!NamePreserved())
                    return Refuse(dialog, path, "name field changed while opening the address box", foreground);
                // Keep directory intent even if a network path disappears before the dialog reads it.
                var address = Path.EndsInDirectorySeparator(path) ? path : path + '\\';
                if (!SetText(edit, address))
                    return Refuse(dialog, path, "address box did not accept the path", foreground);
                if (!DialogEditVerifier.CanSubmit(dialog, edit, address, foreground))
                    return Refuse(dialog, path, "address box is not ready to submit (disabled dialog, text mismatch, or focus lost)", foreground);
                if (!IsWindowVisible(edit))
                    return Refuse(dialog, path, "address box edit is not visible", foreground);
                if (!PostKey(edit, 13))
                    return Refuse(dialog, path, "failed to post Enter to the address box", foreground);
                if (!WaitFor(Arrived, Active, 2500, dialog, path, foreground, "the dialog to arrive at the target folder")) return false;
                // FOS_PICKFOLDERS updates its selection to the folder we just entered.
                if (!folderPicker && !NamePreserved())
                    return Refuse(dialog, path, "name field was not preserved after arrival", foreground);
                return true;
            }
        }

        if (name == 0)
            return Refuse(dialog, path, "no name field or address band to navigate with", foreground);
        if (original == null)
            return Refuse(dialog, path, "name field text was not readable", foreground);
        if (!Active())
            return Refuse(dialog, path, "dialog is not foreground before filling the name field", foreground);
        if (!NamePreserved())
            return Refuse(dialog, path, "name field changed before it was filled", foreground);
        var value = folder && !Path.EndsInDirectorySeparator(path) ? path + '\\' : path;
        if (!Send(name, 0x00B0, 0, 0, out var selection)) // EM_GETSEL
            return Refuse(dialog, path, "name field did not answer EM_GETSEL", foreground);
        if (!SetText(name, value))
            return Refuse(dialog, path, "name field did not accept the path", foreground);
        var restore = folder;
        try
        {
            waitForEdit();
            if (!DialogEditVerifier.CanSubmit(dialog, name, value, foreground))
                return Refuse(dialog, path, "name field is not ready to submit (disabled dialog, text mismatch, or focus lost)", foreground);
            if (!folder)
            {
                // The modal dialog routes Return through its focused control.
                if (!Send(dialog, 0x0028, name, 1, out _)) // WM_NEXTDLGCTL
                    return Refuse(dialog, path, "failed to move focus to the name field", foreground);
                if (!DialogEditVerifier.CanSubmit(dialog, name, value, foreground))
                    return Refuse(dialog, path, "name field or foreground changed before Enter", foreground);
                if (!PostKey(name, 13))
                    return Refuse(dialog, path, "failed to post Enter to the name field", foreground);
                return true;
            }

            // Deliver the directory submission synchronously. A queued Enter could arrive after
            // cleanup and submit the restored document name. A timed-out delivery is indeterminate.
            restore = false;
            if (!Send(dialog, 0x0111, 1, 0, out _)) // WM_COMMAND, IDOK
                return Refuse(dialog, path, "failed to submit the folder with IDOK", foreground);
            restore = true;
            if (!WaitFor(Arrived, Active, 2500, dialog, path, foreground, "the dialog to arrive at the target folder")) return false;
            restore = !folderPicker;
        }
        finally
        {
            if (restore)
                RestoreName(dialog, name, value, original, selection);
        }
        if (!folderPicker && !NamePreserved())
            return Refuse(dialog, path, "name field was not preserved after arrival", foreground);
        return true;
    }

    internal static bool Refuse(nint dialog, string path, string reason, Func<nint>? foreground = null)
    {
        var detail = foreground == null ? string.Empty : $" (foreground=0x{foreground().ToInt64():x})";
        Logger.Log($"[StandardFileDialogAdapter] Declined navigation of 0x{dialog.ToInt64():x} to '{path}': {reason}{detail}.", LogLevel.Debug);
        return false;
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

    private static bool WaitFor(Func<bool> completed, Func<bool> active, int timeoutMs, nint dialog, string path,
        Func<nint> foreground, string what)
    {
        var timer = Stopwatch.StartNew();
        do
        {
            if (!active())
            {
                Logger.Log($"[StandardFileDialogAdapter] Declined navigation of 0x{dialog.ToInt64():x} to '{path}': "
                    + $"dialog lost foreground while waiting for {what} (foreground=0x{foreground().ToInt64():x}).", LogLevel.Debug);
                return false;
            }
            if (completed()) return true;
            Thread.Sleep(25);
        } while (timer.ElapsedMilliseconds < timeoutMs);
        Logger.Log($"[StandardFileDialogAdapter] Timed out waiting for folder navigation: {what} (0x{dialog.ToInt64():x} -> '{path}').", LogLevel.Debug);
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
