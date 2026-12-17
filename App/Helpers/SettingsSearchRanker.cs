using Lertaro.Core.SearchIndex;

namespace Lertaro.App.Helpers;

// Ranks settings search entries across four fields so users can search by formal title, colloquial
// alias/symptom, section+title path (e.g. "内容 文件夹"), or short description, while preserving
// strict tier priority: Label > Alias > Breadcrumb+Label > Description.
internal static class SettingsSearchRanker
{
    private const int TierLabel = 4;
    private const int TierAlias = 3;
    private const int TierBreadcrumb = 2;
    private const int TierDescription = 1;

    private static readonly char[] AliasSeparators = [' ', ',', ';', '、', '，', '；', '\t', '\r', '\n'];

    internal static List<SettingsSearchResultItem> Rank(
        string query,
        IEnumerable<SettingsSearchResultItem> entries)
    {
        if (string.IsNullOrWhiteSpace(query))
            return [];

        var scored = new List<(SettingsSearchResultItem Item, int Tier, double Score, int Index)>();
        var index = 0;

        foreach (var entry in entries)
        {
            if (TryScore(query, entry, out var tier, out var score, out var matchedAlias))
            {
                var item = matchedAlias != null
                    ? entry with { MatchedAlias = matchedAlias }
                    : entry;
                scored.Add((item, tier, score, index));
            }
            index++;
        }

        return scored
            .OrderByDescending(c => c.Tier)
            .ThenByDescending(c => c.Score)
            .ThenBy(c => c.Index)
            .Select(c => c.Item)
            .ToList();
    }

    internal static bool TryScore(
        string query,
        SettingsSearchResultItem entry,
        out int tier,
        out double score,
        out string? matchedAlias)
    {
        matchedAlias = null;

        if (!string.IsNullOrEmpty(entry.Label) && FuzzyMatcher.IsMatch(query, entry.Label))
        {
            tier = TierLabel;
            score = FuzzyMatcher.ComputeMatchWeight(entry.Label, query);
            return true;
        }

        if (!string.IsNullOrEmpty(entry.Aliases) && TryMatchAliases(query, entry.Aliases, out score, out matchedAlias))
        {
            tier = TierAlias;
            return true;
        }

        if (!string.IsNullOrEmpty(entry.SectionLabel))
        {
            var combined = $"{entry.SectionLabel} {entry.Label}";
            if (FuzzyMatcher.IsMatch(query, combined))
            {
                tier = TierBreadcrumb;
                score = FuzzyMatcher.ComputeMatchWeight(combined, query);
                return true;
            }
        }

        if (!string.IsNullOrEmpty(entry.Description) && FuzzyMatcher.IsMatch(query, entry.Description))
        {
            tier = TierDescription;
            score = FuzzyMatcher.ComputeMatchWeight(entry.Description, query);
            return true;
        }

        tier = 0;
        score = 0;
        return false;
    }

    // Checks individual alias tokens first so the UI can surface the exact matched phrase (e.g.
    // "便携软件"), then falls back to the full alias string for multi-term queries spanning tokens.
    private static bool TryMatchAliases(string query, string aliases, out double bestScore, out string? bestToken)
    {
        bestScore = -1;
        bestToken = null;

        foreach (var rawToken in aliases.Split(AliasSeparators, StringSplitOptions.RemoveEmptyEntries))
        {
            if (!FuzzyMatcher.IsMatch(query, rawToken))
                continue;

            var weight = FuzzyMatcher.ComputeMatchWeight(rawToken, query);
            if (weight > bestScore)
            {
                bestScore = weight;
                bestToken = rawToken;
            }
        }

        if (bestToken != null)
            return true;

        if (FuzzyMatcher.IsMatch(query, aliases))
        {
            bestScore = FuzzyMatcher.ComputeMatchWeight(aliases, query);
            return true;
        }

        bestScore = 0;
        return false;
    }
}
