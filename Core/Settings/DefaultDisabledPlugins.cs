namespace Lertaro.Core;

/// <summary>Plugins that start disabled by default, seeded once into existing profiles.</summary>
public static class DefaultDisabledPlugins
{
    public const int CurrentVersion = 1;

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

    /// <summary>
    /// Seeds defaults once for profiles created before this list existed. In-memory only, like
    /// <see cref="IndexRuleMigration.Ensure"/>: startup never writes settings; the next save persists it.
    /// ponytail: version-gated one-time seed; bump <see cref="CurrentVersion"/> to add future defaults
    /// without re-disabling a plugin the user explicitly turned back on.
    /// </summary>
    public static void Ensure(UserSettings settings)
    {
        if (settings.DefaultDisabledPluginsVersion >= CurrentVersion) return;
        foreach (var dll in Assemblies)
            if (!settings.DisabledPluginAssemblies.Contains(dll, StringComparer.OrdinalIgnoreCase))
                settings.DisabledPluginAssemblies.Add(dll);
        settings.DefaultDisabledPluginsVersion = CurrentVersion;
    }
}
