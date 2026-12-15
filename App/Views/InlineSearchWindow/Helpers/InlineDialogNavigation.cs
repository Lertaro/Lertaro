using System.IO;
using System.Windows.Input;
using Lertaro.Core;
using Lertaro.Core.Wire;

namespace Lertaro.App.Views.InlineSearchWindow.Helpers;

public static class InlineDialogNavigation
{
    public static RoutedCommand JumpToFolder { get; } = new();

    internal static string? FolderTarget(AppSearchResult? result)
    {
        if (result == null || result.ResultKind is not ("File" or "Directory" or "MatchingFileFolder")
            || !Path.IsPathFullyQualified(result.FullPath)) return null;

        var folder = result.IsDir ? result.FullPath : Path.GetDirectoryName(result.FullPath);
        if (string.IsNullOrEmpty(folder)) return null;
        // Keep directory intent even when the elevated Hook cannot see a user's mapped drive.
        return Path.EndsInDirectorySeparator(folder) ? folder : folder + '\\';
    }

    internal static void Jump(Lertaro.App.InlineSearchWindow window, AppSearchResult? result)
    {
        if (FolderTarget(result) is { } folder)
            Navigate(window, folder);
    }

    internal static void Navigate(Lertaro.App.InlineSearchWindow window, string target)
    {
        var tracker = window.Manager.ExplorerTracker;
        var hwnd = tracker.ActiveHwnd;
        if (!tracker.IsActiveWindowDialog || hwnd == 0 || App.HookClient is not { IsConnected: true } hook) return;

        // Keep the card visible. The Hook restores focus and navigates in the same work item.
        window.PrepareDialogHandoff();
        Logger.Log($"[InlineSearchNavigator] NavigateDialog 0x{hwnd:x} -> '{target}'"
            + $" (folderOnly={tracker.ActiveAdapter?.TargetIsFolderOnly == true}, restoreFocus=True).", LogLevel.Debug);
        hook.SendMessage(new IpcMessage
        {
            Id = IpcMessageId.NavigateDialog,
            Hwnd = hwnd.ToInt64(),
            StringVal1 = target,
            BoolVal = true
        });
    }
}
