namespace Lertaro.Core;

/// <summary>Built-in core plugins, enabled by default. Every other plugin starts disabled until the
/// user turns it on (see <see cref="DefaultDisabledPlugins"/>).</summary>
public static class CorePlugins
{
    public static readonly IReadOnlyList<string> Assemblies =
    [
        "Lertaro.Plugins.AnimeThemes.dll",
        "Lertaro.Plugins.BrowserData.dll",
        "Lertaro.Plugins.Calendar.dll",
        "Lertaro.Plugins.ContentSearch.dll",
        "Lertaro.Plugins.CoreExtensions.dll",
        "Lertaro.Plugins.CuratedThemes.dll",
        "Lertaro.Plugins.CustomActions.dll",
        "Lertaro.Plugins.CustomCommands.dll",
        "Lertaro.Plugins.FileFilters.dll",
        "Lertaro.Plugins.FolderCascader.dll",
        "Lertaro.Plugins.PinyinAlias.dll",
        "Lertaro.Plugins.SystemSettings.dll",
        "Lertaro.Plugins.WebSearch.dll",
        "Lertaro.Plugins.WinRAR.dll",
        "Lertaro.Plugins.WPS.dll",
    ];

    public static bool IsCore(string dllFileName) =>
        Assemblies.Contains(dllFileName, StringComparer.OrdinalIgnoreCase);
}
