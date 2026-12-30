namespace Lertaro.Core.SearchIndex.Query;

// Extracts query tokens from ANYWHERE in a raw search query -- not just a trailing ":a,b,c" segment.
//
// A token is a whitespace-separated word whose first character is a token trigger:
//
//   \audio       a plugin token ("\" + the plugin's own key)
//   <s  <s>20m   sort/filter token ("<" or ">" + key [+ threshold])
//
// The triggers are characters that are illegal in a Windows file name, so a token can never be
// confused with text the user wants to search for. Everything that is not a token is left in place,
// in order, as the search text.
//
// The one carve-out is a word that opens with the plugin prefix TWICE: that is a UNC path
// ("\\server\share"), which a separator DOES build, and no keyword can start with '\' either.
//
// Deliberately dumb: it has no idea what a token MEANS -- that is up to whichever IQueryTokenProvider
// plugin claims it (see QueryTokenDispatcher). It only decides the trigger characters, which is what
// lets a provider be added without touching this file.
//
// Nothing else here is syntax. Quoting came from the trailing-segment parser this replaces and went with
// the rest of that grammar, so '"' and '\'' are ordinary characters now.
//
// Only plugin/sort tokens support escaped whitespace. Ordinary text preserves backslashes, including
// the final separator in "D:\abc\ /xxx/". Quotes never group ordinary words.
public static class QueryTokenScanner
{
    // The characters that start a token. '\' is the plugin-token prefix (GlobalTokenPrefix); '<' and
    // '>' are the sort/filter triggers. A word starting with any of these is pulled out; a word that
    // merely CONTAINS one is ordinary search text -- as is a UNC path, which starts with two of them.
    public static ScanResult Scan(string query, char pluginPrefix = '\\')
    {
        if (string.IsNullOrWhiteSpace(query))
            return new ScanResult(query, Array.Empty<string>());

        var words = SplitWords(query, pluginPrefix);
        var tokens = new List<string>();
        var kept = new System.Text.StringBuilder();
        var previousEnd = 0;
        var tokenBetweenWords = false;

        foreach (var (word, start, end) in words)
        {
            if (IsToken(word, pluginPrefix))
            {
                tokens.Add(word);
                tokenBetweenWords = true;
            }
            else
            {
                if (kept.Length > 0)
                {
                    if (tokenBetweenWords) kept.Append(' ');
                    else kept.Append(query.AsSpan(previousEnd, start - previousEnd));
                }
                kept.Append(word);
                previousEnd = end;
                tokenBetweenWords = false;
            }
        }

        return new ScanResult(kept.ToString().Trim(), tokens);
    }

    private static bool IsToken(string word, char pluginPrefix)
    {
        if (word.Length < 2)
            return false;

        var first = word[0];
        if (first == pluginPrefix)
            // "\\" is how a UNC path opens. A token is the prefix + a keyword, and '\' cannot start a
            // keyword (it is illegal in a Windows file name), so a doubled prefix is never one.
            return word[1] != pluginPrefix;

        return first == '<' || first == '>';
    }

    // Whitespace separates ordinary words. Only a recognized token can carry escaped whitespace.
    private static List<(string Text, int Start, int End)> SplitWords(string query, char pluginPrefix)
    {
        var words = new List<(string, int, int)>();
        var current = new System.Text.StringBuilder();
        var start = 0;

        for (var i = 0; i < query.Length; i++)
        {
            var c = query[i];

            if (char.IsWhiteSpace(c))
            {
                if (current.Length > 0)
                {
                    words.Add((current.ToString(), start, i));
                    current.Clear();
                }
                continue;
            }

            if (current.Length == 0) start = i;

            // An escaped space is text, not a separator -- drop the backslash and keep the space.
            if (c == '\\' && i + 1 < query.Length && char.IsWhiteSpace(query[i + 1])
                && current.Length > 1
                && (current[0] is '<' or '>' || current[0] == pluginPrefix && current[1] != pluginPrefix))
            {
                current.Append(query[i + 1]);
                i++;
                continue;
            }

            current.Append(c);
        }

        if (current.Length > 0)
            words.Add((current.ToString(), start, query.Length));
        return words;
    }

    // Strips a leading "*" -- the marker that opts one search out of the user's own exclusion rules
    // (see SearchService.SearchStreamingAsync's bypassExclusions parameter). Callers must run this
    // BEFORE the query is used for anything else (the actual search call, AND whatever gets stored as
    // an AppSearchResult's SearchQuery for highlighting) -- the character itself is never part of the
    // match/highlight text, only a query-string-level signal.
    //
    // That includes running it before Scan: the scanner reads a token trigger from a word's FIRST
    // character, so a marker glued to one ("*\audio") would leave the word looking like ordinary text and
    // the token would never be dispatched at all.
    //
    // It lives here, next to the token scan, because both are the same job: reducing raw typed text to
    // (search text + query-level signals). Unlike a token, "*" is a whole-query switch rather than a
    // term, so it is read from the first character only, not from anywhere in the string.
    public static string StripExclusionBypass(string query, out bool bypassExclusions)
    {
        bypassExclusions = query.Length > 0 && query[0] == '*';
        return bypassExclusions ? query[1..] : query;
    }

    // The built-in modifier that opts this one search out of the always-on hidden/system result filter
    // (see SearchService.SearchStreamingAsync's includeHidden parameter). It uses the plugin-token prefix
    // so it reads like the other query modifiers, but the host owns it: callers strip it before Scan so
    // it is never handed to a provider or treated as ordinary search text. It may sit anywhere in the
    // query; a doubled prefix ("\\hidden") stays path/UNC text, and a path fragment such as "C:\hidden"
    // is not a standalone word and is left alone.
    public const string HiddenToken = @"\hidden";

    // Removes every standalone "\hidden" word (case-insensitive) and reports whether one was present.
    // Returns the original query untouched when there is none, so ordinary queries keep their exact
    // whitespace. One separator is collapsed where the word was removed so the surrounding terms stay
    // separate. Must run after StripExclusionBypass: "*\hidden" only becomes the modifier once the
    // leading bypass marker is gone.
    public static string StripHidden(string query, out bool includeHidden)
    {
        includeHidden = false;
        if (string.IsNullOrEmpty(query) || query.IndexOf('\\') < 0)
            return query;

        var words = SplitWords(query, '\\');
        var kept = new System.Text.StringBuilder(query.Length);
        var previousEnd = 0;
        var removedBetween = false;
        foreach (var (word, start, end) in words)
        {
            if (word.Equals(HiddenToken, StringComparison.OrdinalIgnoreCase))
            {
                includeHidden = true;
                removedBetween = true;
                continue;
            }

            if (kept.Length > 0)
            {
                if (removedBetween) kept.Append(' ');
                else kept.Append(query.AsSpan(previousEnd, start - previousEnd));
            }
            kept.Append(query.AsSpan(start, end - start));
            previousEnd = end;
            removedBetween = false;
        }

        return includeHidden ? kept.ToString() : query;
    }
}

// The search text that remains after the tokens were lifted out, plus the tokens in the order they
// appeared. An empty Text with non-empty Tokens is a token-only query ("\audio" with no keyword yet).
public readonly record struct ScanResult(string Text, IReadOnlyList<string> Tokens);
