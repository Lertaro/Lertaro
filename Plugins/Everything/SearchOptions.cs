using System.IO;
using Lertaro.Core;
using Lertaro.PluginSdk.Services;

namespace Lertaro.Plugins.Everything;

internal sealed record SearchOptions
{
    internal const string Id = "Lertaro.Plugins.Everything";
    internal static bool Enabled => PluginSettingsService.GetSetting(Id, "EnableSearch", false);
    internal static string? SelectedInstance =>
        PluginSettingsService.GetSetting(Id, "Instance", "Default") == "Alpha" ? "1.5a" : null;

    public string? Instance { get; init; }
    public int QuickLimit { get; init; } = EverythingPlugin.QuickLimit;
    public int FullLimit { get; init; } = EverythingPlugin.FullLimit;
    public bool ByUsage { get; init; } = true;
    public bool Fuzzy { get; init; }
    public bool MatchPath { get; init; }
    public bool MatchCase { get; init; }
    public bool FoldersFirst { get; init; }
    public bool Prioritize { get; init; } = true;
    public string Kind { get; init; } = "Both";
    public string[] Roots { get; init; } = [];
    public ExclusionRuleSet Rules { get; init; } = ExclusionRuleSet.Empty;

    // The host invalidates its compiled rules when Settings is applied. Never use its
    // local-drive checkboxes as a search allowlist: an empty list is intentional.
    internal static SearchOptions Read(UserSettings settings)
    {
        static T Get<T>(string key, T fallback) =>
            PluginSettingsService.GetSetting(Id, key, fallback) ?? fallback;

        var paths = Get("MatchPath", "Off");
        var casing = Get("MatchCase", "Everything");
        var instance = SelectedInstance;
        var saved = paths == "Everything" || casing == "Everything" ? EverythingProfile.Read(instance) : null;
        var order = settings.ResultTypeOrder;
        var folders = order.IndexOf("__builtin::Folders");
        var files = order.IndexOf("__builtin::Files");
        return new()
        {
            Instance = instance,
            Rules = ExclusionRuleSet.From(settings),
            Prioritize = Get("Prioritize", true),
            FoldersFirst = folders >= 0 && (files < 0 || folders < files),
            ByUsage = Get("ByUsage", true) && settings.EnableHistory,
            Fuzzy = Get("Fuzzy", true) && settings.EnableFuzzyMatch,
            MatchPath = paths == "On" || (paths == "Everything" && saved?.Flag("match_path") == true),
            MatchCase = casing == "On" || (casing == "Everything" && saved?.Flag("match_case") == true),
            QuickLimit = Math.Clamp(Get("QuickLimit", EverythingPlugin.QuickLimit), 1, 50),
            FullLimit = Math.Clamp(Get("FullLimit", EverythingPlugin.FullLimit), 1, EverythingPlugin.FullLimit),
            Kind = Get("Kind", "Both"),
            Roots = Get<List<string>>("Roots", []).Where(s => !string.IsNullOrWhiteSpace(s))
                .Select(NormalizeRoot).Distinct(StringComparer.OrdinalIgnoreCase).ToArray()
        };
    }

    internal static string NormalizeRoot(string text)
    {
        var path = Environment.ExpandEnvironmentVariables(text.Trim().Trim('"')).Replace('/', '\\');
        if (path.Length == 1 && char.IsAsciiLetter(path[0])) path += ":";
        if (path.Length == 2 && char.IsAsciiLetter(path[0]) && path[1] == ':') path += "\\";
        if (!Path.IsPathFullyQualified(path) || path[0] == '\\' || path.IndexOfAny(['"', '|', '<', '>', '?', '*', '\0']) >= 0)
            return ""; // Keep an invalid-only allowlist restrictive.
        try { return Path.GetFullPath(path).TrimEnd('\\') + "\\"; }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or IOException) { return ""; }
    }

    internal string Scope(string query)
    {
        var type = Kind switch { "File" => "file: ", "Directory" => "folder: ", _ => "" };
        if (Roots.Length == 0) return type.Length == 0 ? query : $"{type}<{query}>";
        var valid = Roots.Where(root => root.Length > 0).Select(root => $"\"{root}\"").ToArray();
        return valid.Length == 0 ? "" : $"{type}<{string.Join('|', valid)}> <{query}>";
    }

    internal bool Allows(string path, bool directory)
    {
        if ((Kind == "File" && directory) || (Kind == "Directory" && !directory)) return false;
        if (Roots.Length != 0 && !Roots.Any(root => root.Length > 0 &&
            path.StartsWith(root, StringComparison.OrdinalIgnoreCase))) return false;
        return !Rules.IsExcluded(new SearchResult { Path = path, IsDir = directory });
    }
}
