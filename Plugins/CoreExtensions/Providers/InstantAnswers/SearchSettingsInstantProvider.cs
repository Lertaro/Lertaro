using Lertaro.PluginSdk.Abstractions.Plugins;
using Lertaro.PluginSdk.Services;

namespace Lertaro.Plugins.CoreExtensions.Providers.InstantAnswers;

// Lets the main search box jump straight to a specific setting (section + tab + row, highlighted),
// without opening Settings first and using its own internal search box. SettingsSearchService exposes
// the host's SettingsSearchIndex.Entries -- this plugin can't reference App directly, so it has no
// other way to see what settings exist. The SDK sends the selected entry directly to the host.
public class SearchSettingsInstantProvider : IInstantResultProvider
{
    private const string PluginId = "Lertaro.Plugins.CoreExtensions";
    private const string DefaultTriggerWord = "set";

    // Browse-all mode ("set ") used to emit every settings entry, including all plugin components and
    // config fields. With a large installed plugin set that can be hundreds/thousands of rows; the
    // quick search window itself caps ordinary results at roughly this same display budget. Capping here
    // keeps one "set " keystroke cheap instead of mapping every settings row and handing all of them to
    // the UI list.
    private const int MaxBrowseAllResults = 50;

    static SearchSettingsInstantProvider() =>
        // Invalidate the cached trigger word as soon as the host reports this plugin's settings were
        // saved, so a changed trigger applies to the very next keystroke instead of requiring a restart.
        PluginSettingsService.SettingChanged += (pluginId, key) =>
        {
            if (string.Equals(pluginId, PluginId, StringComparison.OrdinalIgnoreCase))
                _cachedTrigger = null;
        };

    private static string? _cachedTrigger;

    private static string GetTriggerKeyword()
    {
        _cachedTrigger ??= TriggerWord.Normalize(PluginSettingsService.GetSetting(PluginId, "SearchSettingsTrigger", DefaultTriggerWord));
        return _cachedTrigger.Length > 0 ? _cachedTrigger : DefaultTriggerWord;
    }

    public string Name => TranslationService.Get("SearchSettings_Name");
    // The configured word, published so the host strips it before matching file names.
    public IReadOnlyList<string> QueryTriggerKeywords => [GetTriggerKeyword()];

    public IEnumerable<InstantResultItem> GetInstantResults(string query)
    {
        // "set" with nothing after it is still a legitimate search for the text "set" -- the browse-all
        // view needs the separator typed first, which is also where this stops fighting the host's rule
        // that a bare word is never stripped off the file search.
        if (!TriggerWord.TryMatchInvoked(query, GetTriggerKeyword(), out var term))
            yield break;

        var browseAll = term.Length == 0;

        IEnumerable<SettingsSearchEntryInfo> entries;
        if (!browseAll)
        {
            entries = SettingsSearchService.SearchFunc != null
                ? SettingsSearchService.Search(term)
                : RankEntries(SettingsSearchService.GetEntries(), term);
        }
        else
        {
            entries = SettingsSearchService.GetEntries().Take(MaxBrowseAllResults);
        }

        foreach (var entry in entries)
        {
            var description = !string.IsNullOrEmpty(entry.MatchedAlias)
                ? $"{entry.Breadcrumb} · {entry.MatchedAlias}"
                : entry.Breadcrumb;

            yield return new InstantResultItem
            {
                Title = entry.Label,
                Description = description,
                IconData = "M19.14 12.94c.04-.3.06-.61.06-.94 0-.32-.02-.64-.07-.94l2.03-1.58c.18-.14.23-.41.12-.61l-1.92-3.32c-.12-.22-.37-.29-.59-.22l-2.39.96c-.5-.38-1.03-.7-1.62-.94l-.36-2.54c-.04-.24-.24-.41-.48-.41h-3.84c-.24 0-.43.17-.47.41l-.36 2.54c-.59.24-1.13.57-1.62.94l-2.39-.96c-.22-.08-.47 0-.59.22L2.74 8.87c-.12.21-.08.47.12.61l2.03 1.58c-.05.3-.09.63-.09.94s.02.64.07.94l-2.03 1.58c-.18.14-.23.41-.12.61l1.92 3.32c.12.22.37.29.59.22l2.39-.96c.5.38 1.03.7 1.62.94l.36 2.54c.05.24.24.41.48.41h3.84c.24 0 .44-.17.47-.41l.36-2.54c.59-.24 1.13-.56 1.62-.94l2.39.96c.22.08.47 0 .59-.22l1.92-3.32c.12-.22.07-.47-.12-.61l-2.01-1.58zM12 15.6c-1.98 0-3.6-1.62-3.6-3.6s1.62-3.6 3.6-3.6 3.6 1.62 3.6 3.6-1.62 3.6-3.6 3.6z",
                IconColor = "DefaultPluginIconColor",
                ActionType = "None",
                OnExecute = () => SettingsWindowService.ShowEntry(entry),
                TabCompletion = $"{GetTriggerKeyword()} {entry.Label}"
            };
        }
    }

    public bool[]? GetHighlightMask(string text, string query)
    {
        // Null when the word isn't on the front: that is this contract's way of declining, and the host
        // then masks the row with its own matcher.
        if (!TriggerWord.TryMatchInvoked(query, GetTriggerKeyword(), out var term))
            return null;

        var mask = new bool[text.Length];
        if (term.Length == 0)
            return mask;

        return FuzzyMatchService.GetHighlightMask(text, term) ?? mask;
    }

    // Mirrors App's SettingsSearchRanker tier order (Label > Aliases > Breadcrumb+Label > Description)
    // using only PluginSdk's FuzzyMatchService seam so "set <query>" matches colloquial phrases too.
    private static List<SettingsSearchEntryInfo> RankEntries(IEnumerable<SettingsSearchEntryInfo> entries, string term)
    {
        var scored = new List<(SettingsSearchEntryInfo Entry, int Tier, double Score, int Order)>();
        var order = 0;

        foreach (var entry in entries)
        {
            if (TryScore(entry, term, out var tier, out var score))
                scored.Add((entry, tier, score, order));
            order++;
        }

        return scored
            .OrderByDescending(c => c.Tier)
            .ThenByDescending(c => c.Score)
            .ThenBy(c => c.Order)
            .Select(c => c.Entry)
            .ToList();
    }

    private static bool TryScore(SettingsSearchEntryInfo entry, string term, out int tier, out double score)
    {
        if (!string.IsNullOrEmpty(entry.Label) && FuzzyMatchService.IsMatch(term, entry.Label))
        {
            tier = 4;
            score = FuzzyMatchService.GetMatchScore(entry.Label, term);
            return true;
        }

        if (!string.IsNullOrEmpty(entry.Aliases) && FuzzyMatchService.IsMatch(term, entry.Aliases))
        {
            tier = 3;
            score = FuzzyMatchService.GetMatchScore(entry.Aliases, term);
            return true;
        }

        if (!string.IsNullOrEmpty(entry.Breadcrumb))
        {
            var combined = $"{entry.Breadcrumb} {entry.Label}";
            if (FuzzyMatchService.IsMatch(term, combined))
            {
                tier = 2;
                score = FuzzyMatchService.GetMatchScore(combined, term);
                return true;
            }
        }

        if (!string.IsNullOrEmpty(entry.Description) && FuzzyMatchService.IsMatch(term, entry.Description))
        {
            tier = 1;
            score = FuzzyMatchService.GetMatchScore(entry.Description, term);
            return true;
        }

        tier = 0;
        score = 0;
        return false;
    }
}
