using System.Globalization;
using System.IO;
using Lertaro.PluginSdk.Abstractions.Plugins.WindowAdapters;

namespace Lertaro.Plugins.Arke;

public sealed class ArkePathCollector : IActivePathCollector
{
    public string Name => "Arke";
    public string TargetName => Name;
    public bool CanHandle(string className) => className == "ArkeWindow";

    public string? TryGetPath(nint activeHwnd, string activeClassName, nint windowHwnd, string windowClassName, string processName)
    {
        var hwnd = windowHwnd == 0 ? activeHwnd : windowHwnd;
        return ActiveFolder(hwnd);
    }

    internal static string? ActiveFolder(nint hwnd) =>
        Folders(ArkeApi.Read(hwnd), hwnd).FirstOrDefault().Path;

    public IReadOnlyList<OpenedFolder> GetOpenedFolders() =>
        Folders(ArkeApi.Read(ArkeApi.FindWindow("ArkeWindow", null)), 0).ToList();

    internal static IEnumerable<OpenedFolder> Folders(ArkeApi.State? state, nint activePaneOf)
    {
        if (state is not { V: 1, Windows: { } windows }) yield break;
        foreach (var window in windows)
        {
            if (window.Hwnd is not { } hex || !hex.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                || !nint.TryParse(hex.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var hwnd)
                || hwnd == 0 || (activePaneOf != 0 && activePaneOf != hwnd)) continue;
            // A window's tabs and panes share one HWND, so Quick Switch's window Z-order cannot tell
            // which of them is current. Keep the active tab and active pane first for each window;
            // the remaining folders stay available after it, just as other collectors do.
            foreach (var tab in (window.Tabs ?? []).OrderByDescending(tab => tab.Active))
            {
                if (activePaneOf != 0 && !tab.Active) continue;
                foreach (var pane in (tab.Panes ?? []).OrderByDescending(pane => pane.Active))
                    if ((activePaneOf == 0 || pane.Active) && pane.Location is { Kind: "folder", Path: { } path }
                        && Path.IsPathFullyQualified(path))
                        yield return new OpenedFolder(NormalizePath(path), hwnd);
            }
        }
    }

    // Arke reports a folder as it was opened: "C:/x" for a folder opened through the API, "C:\x"
    // from its own UI. Everything on Lertaro's side compares paths in Windows form.
    internal static string NormalizePath(string path)
    {
        var trimmed = Path.TrimEndingDirectorySeparator(path.Trim());
        if (!Path.IsPathFullyQualified(trimmed)) return trimmed;
        try
        {
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(trimmed));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException or System.Security.SecurityException)
        {
            return trimmed;
        }
    }
}
