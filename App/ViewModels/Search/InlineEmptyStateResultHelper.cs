using Lertaro.App.Helpers;

namespace Lertaro.App.ViewModels.Search;

// Builds the synthetic rows shown by an empty inline search box. Kept separate so the dispatch
// controller only coordinates the search flow and this path-deduplication logic remains testable.
internal static class InlineEmptyStateResultHelper
{
    public static List<AppSearchResult> Build(
        AppSearchResult? recentSuggestion,
        IEnumerable<string> openedFolderPaths,
        string recentFoldersHeader,
        string openedFoldersHeader,
        IEnumerable<string>? history = null,
        string historyHeader = "",
        string? currentFolder = null)
    {
        var results = new List<AppSearchResult>();
        if (recentSuggestion != null)
        {
            SearchResultHelper.AddSectionHeader(results, recentFoldersHeader, string.Empty);
            results.Add(recentSuggestion);
        }

        // Every folder the file manager reports as open is listed, in the order it reports them, and that
        // deliberately includes the folder the user is in right now. Nothing is filtered out here: the list
        // is what the file manager itself calls open, and its own order already puts the folder being looked
        // at (the tab Directory Opus marks active_tab) first -- dropping that one as "the folder you are
        // already in" removed exactly the entry this list gets scanned for. It can be the same folder the
        // recent-directory row above points at; the two sections answer different questions (where you were
        // vs. what is open), so both rows stay.
        var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        AddFolders(openedFolderPaths, openedFoldersHeader);
        if (history != null)
        {
            if (recentSuggestion != null) seenPaths.Add(FavoritePathResolver.NormalizeForComparison(recentSuggestion.FullPath));
            if (!string.IsNullOrWhiteSpace(currentFolder)) seenPaths.Add(FavoritePathResolver.NormalizeForComparison(currentFolder));
            AddFolders(history, historyHeader);
        }

        for (var index = 0; index < results.Count; index++)
            results[index].Index = index;
        return results;

        void AddFolders(IEnumerable<string> paths, string header)
        {
            var first = true;
            foreach (var rawPath in paths)
            {
                var path = rawPath.Trim();
                if (path.Length == 0 || !seenPaths.Add(FavoritePathResolver.NormalizeForComparison(path))) continue;

                if (first) SearchResultHelper.AddSectionHeader(results, header, string.Empty);
                first = false;
                results.Add(new AppSearchResult
                {
                    Name = path,
                    FullPath = path,
                    IsDir = true,
                    ResultKind = "OpenedFolder"
                });
            }
        }
    }
}
