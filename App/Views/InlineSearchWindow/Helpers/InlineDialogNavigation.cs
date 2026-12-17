using System.IO;
using System.Windows.Input;
using Lertaro.Core;
using Lertaro.Core.Hook.Commands;
using Lertaro.Core.Services;
using Lertaro.Core.Services.Network;
using Lertaro.Core.Wire;

namespace Lertaro.App.Views.InlineSearchWindow.Helpers;

public static class InlineDialogNavigation
{
    public static RoutedCommand JumpToFolder { get; } = new();

    internal static string? FolderTarget(AppSearchResult? result)
    {
        if (result == null || result.ResultKind is not ("File" or "Directory" or "MatchingFileFolder" or "OpenedFolder" or "JumpToExplorerPath")
            || !Path.IsPathFullyQualified(result.FullPath)) return null;

        return TargetPath(result.FullPath, result.IsDir, folderOnly: true);
    }

    internal static string? TargetPath(string path, bool isDir, bool folderOnly)
    {
        if (!isDir && !folderOnly) return path;
        var folder = isDir ? path : Path.GetDirectoryName(path);
        if (string.IsNullOrEmpty(folder)) return null;
        // The elevated Hook may not see the user's drive mapping. Keep the directory marker
        // even for dotted folder names, without rewriting virtual shell targets.
        return Path.IsPathFullyQualified(folder) && !Path.EndsInDirectorySeparator(folder) ? folder + '\\' : folder;
    }

    internal static void Jump(Lertaro.App.InlineSearchWindow window, AppSearchResult? result)
    {
        if (FolderTarget(result) is { } folder)
            Navigate(window, folder);
    }

    // Keep the user's drive letter when the dialog can be driven in this session.
    // An elevated dialog may have no such mapping, so give the Hook the full share path.
    internal static (string Path, bool InApp) FileRoute(string path, Func<string, string> uncRoot, Func<bool> needsHook)
    {
        if (!Path.IsPathFullyQualified(path) || path[1] != ':') return (path, false);
        var root = uncRoot(path[..1]);
        if (!root.StartsWith(@"\\", StringComparison.Ordinal)) return (path, false);
        return needsHook() ? (root.TrimEnd('\\') + path[2..], false) : (path, true);
    }

    private static bool NeedsHook(nint hwnd)
    {
        InlineSearchWindowNativeMethods.GetWindowThreadProcessId(hwnd, out var pid);
        return ElevationManager.TryGetIntegrityRid((int)pid) is not { } rid || ElevationManager.IsHighRid(rid);
    }

    internal static void Navigate(Lertaro.App.InlineSearchWindow window, string target, bool existingFile = false)
    {
        var tracker = window.Manager.ExplorerTracker;
        var hwnd = tracker.ActiveHwnd;
        if (!tracker.IsActiveWindowDialog || hwnd == 0 || App.HookClient is not { IsConnected: true } hook) return;

        if (existingFile)
        {
            var route = FileRoute(target, NetworkDriveResolver.GetUncPath, () => NeedsHook(hwnd));
            if (route.InApp)
            {
                window.UpdateSearchDisplay(string.Empty);
                FileDialogCommandHandler.NavigateOffThread(tracker, hwnd, target, restoreFocus: true);
                return;
            }
            target = route.Path;
        }

        // Keep the card visible. Restore focus and navigate in the same work item.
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
