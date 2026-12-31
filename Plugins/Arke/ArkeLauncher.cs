using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using Lertaro.PluginSdk.Abstractions;
using Lertaro.PluginSdk.Services;
using Microsoft.Win32;

namespace Lertaro.Plugins.Arke;

internal static class ArkeLauncher
{
    internal static nint FrontWindow => ArkeApi.FindWindow("ArkeWindow", null);
    internal static bool IsAvailable => FrontWindow != 0 || Executable() is not null;

    internal static string? Target(IReadOnlyList<ISearchResult> results)
    {
        if (results.Count != 1) return null;

        var result = results[0];
        if (result.IsInstantResult || !Path.IsPathFullyQualified(result.FullPath)) return null;

        return ArkePathCollector.NormalizePath(result.FullPath);
    }

    internal static bool Navigate(string folder)
    {
        if (!Path.IsPathFullyQualified(folder)) return false;

        folder = Path.TrimEndingDirectorySeparator(folder);
        return FrontWindow is var hwnd && hwnd != 0 ? ArkeApi.Open(hwnd, folder) : Start(folder);
    }

    // Arke's API has no select-only request: revealing means opening the parent with the item selected,
    // and before Arke runs, the command line can only carry the folder.
    internal static bool Reveal(string item)
    {
        item = Path.TrimEndingDirectorySeparator(item);
        if (Path.GetDirectoryName(item) is not { } parent) return false;

        var hwnd = FrontWindow;
        return hwnd != 0 ? ArkeApi.Open(hwnd, parent, [Path.GetFileName(item)]) : Start(parent);
    }

    // Shows the item selected in Arke; when Arke can't be reached, falls back to Lertaro's own folder
    // route, the same one a folder result takes.
    internal static void RevealOrOpen(string item)
    {
        if (!Reveal(item) && Path.GetDirectoryName(item) is { } parent)
            ExplorerService.OpenDirectory(parent, item);
    }

    private static bool Start(string folder)
    {
        if (Executable() is not { } exe) return false;

        try
        {
            Process.Start(new ProcessStartInfo { FileName = exe, ArgumentList = { folder }, UseShellExecute = false });
            return true;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            return false;
        }
    }

    // Arke is portable: a running process or the shell's App Paths is the only place its exe turns up.
    private static string? Executable()
    {
        foreach (var process in Process.GetProcessesByName("arke"))
        {
            using (process)
            {
                try
                {
                    if (process.MainModule?.FileName is { } path && File.Exists(path)) return path;
                }
                catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
                {
                }
            }
        }

        foreach (var root in new[] { Registry.CurrentUser, Registry.LocalMachine })
        {
            try
            {
                using var key = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\arke.exe");
                if (key?.GetValue(null) is string value && RegisteredPath(value) is { } path) return path;
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException) { }
        }

        return null;
    }

    internal static string? RegisteredPath(string value)
    {
        var path = value.Trim().Trim('"');
        return Path.IsPathFullyQualified(path) && File.Exists(path) ? path : null;
    }
}
