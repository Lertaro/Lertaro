using Lertaro.Core.SearchIndex;
using Lertaro.PluginSdk.Services;

namespace Lertaro.App.Helpers;

// Ranks settings search entries across four fields so users can search by formal title, colloquial
// alias/symptom, section+title path (e.g. "内容 文件夹"), or short description, while preserving
// strict tier priority: Label > Alias > Breadcrumb+Label > Description.
// Parses the query once with Core's FuzzyQuery so repeated per-candidate matching never re-parses
// FzfPattern or re-invokes alias providers (e.g. PinyinAlias) per field.
internal static class SettingsSearchRanker
{
    private const int TierLabel = 4;
    private const int TierAlias = 3;
    private const int TierBreadcrumb = 2;
    private const int TierDescription = 1;

    private static readonly char[] AliasSeparators = [' ', ',', ';', '、', '，', '；', '\t', '\r', '\n'];
    private static readonly char[] QueryTermSeparators = [' ', '\t', '\u3000'];

    internal static List<SettingsSearchResultItem> Rank(
        string query,
        IEnumerable<SettingsSearchResultItem> entries) =>
        Rank(query, entries, out _);

    internal static List<SettingsSearchResultItem> Rank(
        string query,
        IEnumerable<SettingsSearchResultItem> entries,
        out bool timedOut)
    {
        timedOut = false;
        var parsed = ParseTerms(query);
        if (parsed.Full.IsEmpty)
            return [];

        var scored = new List<(SettingsSearchResultItem Item, int Tier, MatchRank Rank, int Index)>();
        var index = 0;

        try
        {
            foreach (var entry in entries)
            {
                if (TryScore(parsed, entry.Label, entry.SectionLabel, entry.Description, entry.Aliases,
                    out var tier, out var rank, out var matchedAlias))
                {
                    var item = matchedAlias != null ? entry with { MatchedAlias = matchedAlias } : entry;
                    scored.Add((item, tier, rank, index));
                }
                index++;
            }
        }
        catch (SearchRegexTimeoutException)
        {
            timedOut = true;
            return [];
        }

        scored.Sort(static (left, right) => CompareCandidates(left.Tier, left.Rank, left.Index, right.Tier, right.Rank, right.Index));
        return scored.Select(static c => c.Item).ToList();
    }

    internal static List<SettingsSearchEntryInfo> RankSdkEntries(
        string query,
        IReadOnlyList<SettingsSearchEntryInfo> entries)
    {
        var parsed = ParseTerms(query);
        if (parsed.Full.IsEmpty)
            return [];

        var scored = new List<(SettingsSearchEntryInfo Entry, int Tier, MatchRank Rank, int Index)>();
        try
        {
            for (var i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                if (TryScore(parsed, entry.Label, entry.Breadcrumb, entry.Description, entry.Aliases,
                    out var tier, out var rank, out var matchedAlias))
                {
                    var item = matchedAlias != null ? entry with { MatchedAlias = matchedAlias } : entry;
                    scored.Add((item, tier, rank, i));
                }
            }
        }
        catch (SearchRegexTimeoutException)
        {
            return [];
        }

        scored.Sort(static (left, right) => CompareCandidates(left.Tier, left.Rank, left.Index, right.Tier, right.Rank, right.Index));
        return scored.Select(static c => c.Entry).ToList();
    }

    private readonly record struct ParsedQuery(FuzzyQuery Full, FuzzyQuery[] Terms);

    private static ParsedQuery ParseTerms(string? query)
    {
        var trimmed = query?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
            return default;

        var full = FuzzyQuery.Parse(trimmed);
        if (full.IsEmpty)
            return default;

        var rawTerms = trimmed.Split(QueryTermSeparators, StringSplitOptions.RemoveEmptyEntries);
        if (rawTerms.Length <= 1)
            return new ParsedQuery(full, []);

        var parsedTerms = new List<FuzzyQuery>(rawTerms.Length);
        foreach (var raw in rawTerms)
        {
            var termQuery = FuzzyQuery.Parse(raw);
            if (!termQuery.IsEmpty)
                parsedTerms.Add(termQuery);
        }

        return new ParsedQuery(full, parsedTerms.Count > 1 ? parsedTerms.ToArray() : []);
    }

    private static int CompareCandidates(int leftTier, MatchRank leftRank, int leftIndex, int rightTier, MatchRank rightRank, int rightIndex)
    {
        var tierCompare = rightTier.CompareTo(leftTier);
        if (tierCompare != 0)
            return tierCompare;

        var rankCompare = MatchRank.CompareQuality(leftRank, rightRank);
        if (rankCompare != 0)
            return rankCompare;

        return leftIndex.CompareTo(rightIndex);
    }

    private static bool TryScore(
        in ParsedQuery parsed,
        string label,
        string breadcrumb,
        string description,
        string aliases,
        out int tier,
        out MatchRank rank,
        out string? matchedAlias)
    {
        matchedAlias = null;

        if (!string.IsNullOrEmpty(label))
        {
            var labelRank = parsed.Full.Rank(label);
            if (labelRank.IsMatch)
            {
                tier = TierLabel;
                rank = labelRank;
                return true;
            }
        }

        if (!string.IsNullOrEmpty(aliases) && TryMatchAliases(parsed.Full, aliases, out rank, out matchedAlias))
        {
            tier = TierAlias;
            return true;
        }

        if (!string.IsNullOrEmpty(breadcrumb))
        {
            var combined = $"{breadcrumb} {label}";
            var breadcrumbRank = parsed.Full.Rank(combined);
            if (breadcrumbRank.IsMatch)
            {
                tier = TierBreadcrumb;
                rank = breadcrumbRank;
                return true;
            }
        }

        if (!string.IsNullOrEmpty(description))
        {
            var descRank = parsed.Full.Rank(description);
            if (descRank.IsMatch)
            {
                tier = TierDescription;
                rank = descRank;
                return true;
            }
        }

        // Cross-field multi-term fallback: every query term may match a different field (e.g.
        // breadcrumb + alias or alias + label), scored at the lowest matched field tier.
        if (parsed.Terms.Length > 1 && TryMatchCrossField(parsed.Terms, label, breadcrumb, description, aliases, out tier, out rank, out matchedAlias))
            return true;

        tier = 0;
        rank = MatchRank.NoMatch;
        return false;
    }

    // Checks individual alias tokens first so the UI can surface the exact matched phrase (e.g.
    // "便携软件"), then falls back to the full alias string for multi-term queries spanning tokens.
    private static bool TryMatchAliases(FuzzyQuery query, string aliases, out MatchRank bestRank, out string? bestToken)
    {
        bestRank = MatchRank.NoMatch;
        bestToken = null;

        foreach (var rawToken in aliases.Split(AliasSeparators, StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = query.Rank(rawToken);
            if (!candidate.IsMatch)
                continue;

            if (!bestRank.IsMatch || MatchRank.CompareQuality(candidate, bestRank) < 0)
            {
                bestRank = candidate;
                bestToken = rawToken;
            }
        }

        if (bestToken != null)
            return true;

        var fullRank = query.Rank(aliases);
        if (fullRank.IsMatch)
        {
            bestRank = fullRank;
            return true;
        }

        return false;
    }

    private static bool TryMatchCrossField(
        FuzzyQuery[] terms,
        string label,
        string breadcrumb,
        string description,
        string aliases,
        out int lowestTier,
        out MatchRank worstRank,
        out string? matchedAlias)
    {
        lowestTier = TierLabel;
        worstRank = MatchRank.NoMatch;
        matchedAlias = null;

        foreach (var term in terms)
        {
            int termTier;
            MatchRank termRank;

            if (!string.IsNullOrEmpty(label) && (termRank = term.Rank(label)).IsMatch)
            {
                termTier = TierLabel;
            }
            else if (!string.IsNullOrEmpty(aliases) && TryMatchAliases(term, aliases, out termRank, out var token))
            {
                termTier = TierAlias;
                matchedAlias ??= token;
            }
            else if (!string.IsNullOrEmpty(breadcrumb) && (termRank = term.Rank(breadcrumb)).IsMatch)
            {
                termTier = TierBreadcrumb;
            }
            else if (!string.IsNullOrEmpty(description) && (termRank = term.Rank(description)).IsMatch)
            {
                termTier = TierDescription;
            }
            else
            {
                lowestTier = 0;
                worstRank = MatchRank.NoMatch;
                matchedAlias = null;
                return false;
            }

            if (termTier < lowestTier)
                lowestTier = termTier;

            if (!worstRank.IsMatch || MatchRank.CompareQuality(termRank, worstRank) > 0)
                worstRank = termRank;
        }

        return worstRank.IsMatch;
    }
}
