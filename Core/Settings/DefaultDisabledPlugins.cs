namespace Lertaro.Core;

/// <summary>Non-core plugins that start disabled by default on fresh installs only. Existing profiles
/// keep whatever state they already have. Core plugins are listed in <see cref="CorePlugins"/>.</summary>
public static class DefaultDisabledPlugins
{
    public static readonly IReadOnlyList<string> Assemblies =
    [
        "Lertaro.Plugins.FlowLauncherBridge.dll",
        "Lertaro.Plugins.Arke.dll",
        "Lertaro.Plugins.AudioDeviceSelector.dll",
        "Lertaro.Plugins.AutoCAD.dll",
        "Lertaro.Plugins.Bandizip.dll",
        "Lertaro.Plugins.BulkRenameUtility.dll",
        "Lertaro.Plugins.DirectoryOpus.dll",
        "Lertaro.Plugins.Files.dll",
        "Lertaro.Plugins.FileUnlocker.dll",
        "Lertaro.Plugins.OneCommander.dll",
        "Lertaro.Plugins.ProcessManager.dll",
        "Lertaro.Plugins.QuickLookBridge.dll",
        "Lertaro.Plugins.SpanishAlias.dll",
        "Lertaro.Plugins.Tessoa.dll",
        "Lertaro.Plugins.TotalCommander.dll",
        "Lertaro.Plugins.Translator.dll",
        "Lertaro.Plugins.WindowSwitcher.dll",
        "Lertaro.Plugins.Xplorer2.dll",
        "Lertaro.Plugins.Xyplorer.dll",
    ];
}
