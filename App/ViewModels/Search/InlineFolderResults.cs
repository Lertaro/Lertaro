using System.IO;
using Lertaro.App.Services;
using Lertaro.App.ViewModels.Search.Dispatch;

namespace Lertaro.App.ViewModels.Search;

// Project ranked, token-filtered filenames into navigation targets only at the folder picker's boundary.
internal static class InlineFolderResults
{
    internal const int FileCandidateLimit = 100;
    private const int GroupLimit = QueryTokenResultComposer.DisplayLimit;

    internal static List<AppSearchResult> Compose(IReadOnlyList<AppSearchResult> rows, string query, bool final)
    {
        var results = new List<AppSearchResult>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var directCount = 0;
        var more = false;
        AppSearchResult? header = null;
        foreach (var row in rows)
        {
            // Keep shortcut commands and their own headers. Local/global headers no longer describe
            // the groups after projection, but the local-first order within each group still applies.
            if (row.IsSearchSectionHeader)
                header = row;
            else if (row.IsInstantResult || row.IsPluginSearchAction || row.IsListItem)
            {
                if (header != null) results.Add(header);
                header = null;
                results.Add(row);
            }
            else if (row.IsDir && Path.IsPathFullyQualified(row.FullPath))
            {
                if (directCount == GroupLimit)
                {
                    more = true;
                    continue;
                }
                if (!seen.Add(Key(row.FullPath))) continue;
                if (directCount++ == 0)
                    SearchResultHelper.AddSectionHeader(results, TranslationManager.Instance["General_ResultTypeFolders"], query);
                results.Add(row);
            }
        }

        // Claim direct hits first even if a file ranked ahead of its parent. The first surviving
        // file per directory is the best one according to the active sort and filters.
        var parentCount = 0;
        foreach (var row in rows)
        {
            if (row.IsDir || row.ResultKind != "File" || row.SourceProvider != null ||
                !Path.IsPathFullyQualified(row.FullPath) || Path.EndsInDirectorySeparator(row.FullPath))
                continue;

            var folder = Path.GetDirectoryName(row.FullPath);
            if (string.IsNullOrEmpty(folder) || !seen.Add(Key(folder))) continue;
            if (parentCount == GroupLimit)
            {
                more = true;
                break;
            }
            if (parentCount++ == 0)
                SearchResultHelper.AddSectionHeader(results, TranslationManager.Instance["Inline_MatchingFileFolders"], query);
            results.Add(new AppSearchResult
            {
                ResultKind = "MatchingFileFolder",
                IsDir = true,
                FullPath = folder,
                ContextDirectory = folder,
                Name = SearchResultHelper.FormatWslPath(folder),
                ParentDir = Path.GetFileName(row.FullPath),
                SearchQuery = row.SearchQuery,
                Drive = row.Drive
            });
        }

        if (more) SearchResultHelper.AddShowMoreResult(results, query);
        if (final && results.Count == 0) results.Add(SearchResultHelper.CreateNoResultsResult(query));
        for (var i = 0; i < results.Count; i++) results[i].Index = i;
        return results;
    }

    // Keep the key lexical so a UI refresh never needs to resolve a remote path.
    private static string Key(string path) => path.Replace('/', '\\').TrimEnd('\\');
}
