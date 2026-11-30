using Lertaro.App.Services.ShellMenu.Presenter;
using Lertaro.App.ViewModels.Search;
using Lertaro.App.ViewModels.Search.Mapping;
using Lertaro.Core;
using Lertaro.Core.SearchIndex;

namespace Lertaro.App.Tests.ViewModels.Search.Mapping;

[TestClass]
[DoNotParallelize]
public sealed class QuickSearchRankingTraceTests
{
    [TestMethod]
    public void RecordDisplayedPage_StampsFinalRanksIncludingPrefix()
    {
        var first = Candidate(@"D:\first.txt", "first");
        var dropped = Candidate(@"D:\dropped.txt", "dropped");
        var ordered = RankedCandidateOrdering.OrderWithTrace([first, dropped], null, out var pass);
        var prefix = new AppSearchResult
        {
            Name = "Run",
            FullPath = "__PLUGIN_ACTION__:7",
            ResultKind = "PluginAction",
            SearchQuery = "raw"
        };
        var instant = new AppSearchResult
        {
            Name = "Answer",
            FullPath = "__INSTANT__:8",
            ResultKind = "InstantResult",
            SearchQuery = "raw"
        };
        var mapperOutput = new List<AppSearchResult> { prefix, instant };
        mapperOutput.AddRange(ordered.Select(candidate => candidate.Result));

        var trace = new QuickSearchRankingTrace("raw", "raw");
        trace.RegisterMapperOutput(mapperOutput, new MapperTraceSnapshot(
            pass,
            new RankingPageCounts(2, 2, 2, 2, 2, 1, 4, 0),
            Array.Empty<RankingDroppedCandidate>(),
            Array.Empty<RankingProviderTrace>(),
            Array.Empty<string>(),
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ordered[0].NormalizedPath }));

        // Keep both prefix kinds and one kernel row.
        var displayed = new List<AppSearchResult> { prefix, instant, ordered[0].Result };
        trace.RecordDisplayedPage(mapperOutput, displayed, isFinal: true);

        Assert.IsNotNull(prefix.RankingExplanation);
        Assert.AreEqual(1, prefix.RankingExplanation!.Row.FinalDisplayedRank);
        Assert.AreEqual(RankingSelectionStage.PluginPrefix, prefix.RankingExplanation!.Row.SelectionStage);
        Assert.AreEqual(RankingCandidateSource.PluginAction, prefix.RankingExplanation!.Row.Source);

        Assert.IsNotNull(instant.RankingExplanation);
        Assert.AreEqual(2, instant.RankingExplanation!.Row.FinalDisplayedRank);
        Assert.AreEqual(RankingSelectionStage.PluginPrefix, instant.RankingExplanation!.Row.SelectionStage);
        Assert.AreEqual(RankingCandidateSource.InstantProvider, instant.RankingExplanation!.Row.Source);

        Assert.IsNotNull(ordered[0].Result.RankingExplanation);
        Assert.AreEqual(3, ordered[0].Result.RankingExplanation!.Row.FinalDisplayedRank);
        Assert.AreEqual(RankingSelectionStage.TypeCoverage, ordered[0].Result.RankingExplanation!.Row.SelectionStage);
        Assert.AreEqual(prefix.RankingExplanation!.Page.PageId, ordered[0].Result.RankingExplanation!.Page.PageId);
    }

    [TestMethod]
    public void RecordDisplayedPage_TokenPageKeepsOnlyDisplayedExplanation()
    {
        var app = Candidate(@"D:\app.lnk", "app", "Application", RankingCandidateSource.SearchableProvider);
        var filtered = Candidate(@"D:\filtered.txt", "filtered");
        var capped = Candidate(@"D:\capped.txt", "capped");
        var shown = Candidate(@"D:\shown.txt", "shown");
        var ordered = RankedCandidateOrdering.OrderWithTrace([app, filtered, capped, shown], null, out var pass);
        var mapperOutput = ordered.Select(candidate => candidate.Result).ToList();
        AppSearchResult ByPath(string path) => mapperOutput.Single(result => result.FullPath == path);

        var trace = new QuickSearchRankingTrace("raw :token", "raw");
        trace.RegisterMapperOutput(mapperOutput, new MapperTraceSnapshot(
            pass,
            new RankingPageCounts(4, 4, 4, 4, 0, 0, 4, 0),
            Array.Empty<RankingDroppedCandidate>(),
            Array.Empty<RankingProviderTrace>(),
            Array.Empty<string>(),
            new HashSet<string>(StringComparer.OrdinalIgnoreCase)));

        var tokenInput = new[] { ByPath(filtered.NormalizedPath), ByPath(capped.NormalizedPath), ByPath(shown.NormalizedPath) };
        var tokenOutput = new[] { ByPath(capped.NormalizedPath), ByPath(shown.NormalizedPath) };
        trace.RecordDisplayedPage(
            mapperOutput,
            [ByPath(shown.NormalizedPath)],
            isFinal: true,
            tokenInputRows: tokenInput,
            tokenOutputRows: tokenOutput);

        Assert.IsNotNull(ByPath(shown.NormalizedPath).RankingExplanation);
        Assert.AreEqual(RankingSelectionStage.TokenOrder, ByPath(shown.NormalizedPath).RankingExplanation!.Row.SelectionStage);
        Assert.IsNull(ByPath(capped.NormalizedPath).RankingExplanation);
        Assert.IsNull(ByPath(filtered.NormalizedPath).RankingExplanation);
        Assert.IsNull(ByPath(app.NormalizedPath).RankingExplanation);
    }

    [TestMethod]
    public void BuildText_IncludesEveryDisplayedExplanation()
    {
        var first = Candidate(@"D:\first.txt", "first");
        var second = Candidate(@"D:\second.txt", "second");
        var ordered = RankedCandidateOrdering.OrderWithTrace([first, second], null, out var pass);
        var mapperOutput = ordered.Select(candidate => candidate.Result).ToList();
        var trace = new QuickSearchRankingTrace("raw", "raw");
        trace.RegisterMapperOutput(mapperOutput, new MapperTraceSnapshot(
            pass,
            new RankingPageCounts(2, 2, 2, 2, 2, 0, 2, 0),
            Array.Empty<RankingDroppedCandidate>(),
            Array.Empty<RankingProviderTrace>(),
            Array.Empty<string>(),
            new HashSet<string>(StringComparer.OrdinalIgnoreCase)));

        trace.RecordDisplayedPage(mapperOutput, mapperOutput, isFinal: true);

        var text = RankingExplanationExport.BuildText(mapperOutput, "raw");

        StringAssert.Contains(text, "resultCount=2");
        StringAssert.Contains(text, "result.path=\"D:\\\\first.txt\"");
        StringAssert.Contains(text, "result.path=\"D:\\\\second.txt\"");
        Assert.AreEqual(3, text.Split("---").Length, "header plus one block per result");
    }

    // A pasted report has to say which comparer sorted the page: the same two rows can come out in either
    // order depending on it. The quick window sets DemotedFilesTypeRank when a type other than Folders sits
    // above Files, and only then sorts with RankKeyComparer.TypeBeforeStart.
    [TestMethod]
    [DataRow(1, "rank.typeBeforeStart=true")]
    [DataRow(null, "rank.typeBeforeStart=false")]
    public void BuildText_NamesTheComparerThatSortedThePage(int? demotedFilesTypeRank, string expected)
    {
        var context = new RankContext(null, demotedFilesTypeRank: demotedFilesTypeRank);
        var ordered = RankedCandidateOrdering.OrderWithTrace([Candidate(@"D:\first.txt", "first")], context, out var pass);
        var mapperOutput = ordered.Select(candidate => candidate.Result).ToList();
        var trace = new QuickSearchRankingTrace("raw", "raw");
        trace.RegisterMapperOutput(mapperOutput, new MapperTraceSnapshot(
            pass,
            new RankingPageCounts(1, 1, 1, 1, 0, 0, 1, 0),
            Array.Empty<RankingDroppedCandidate>(),
            Array.Empty<RankingProviderTrace>(),
            Array.Empty<string>(),
            new HashSet<string>(StringComparer.OrdinalIgnoreCase)));

        trace.RecordDisplayedPage(mapperOutput, mapperOutput, isFinal: true);

        StringAssert.Contains(RankingExplanationExport.BuildText(mapperOutput, "raw"), expected + "\n");
    }

    // The dispatcher reads the type order once per query and passes it to every paint, the same list its caps
    // came from. The mapper must rank with that list, not re-read the settings: the file row's exported type
    // rank is its position in the order it was handed.
    [TestMethod]
    [DataRow(1, new[] { "apps", SearchResultTypePriority.FilesTypeId, SearchResultTypePriority.FoldersTypeId })]
    [DataRow(0, new[] { SearchResultTypePriority.FilesTypeId, SearchResultTypePriority.FoldersTypeId, "apps" })]
    public void BuildQuickResults_RanksWithTheTypeOrderTheDispatcherPassed(int expectedFilesRank, string[] order)
    {
        var trace = new QuickSearchRankingTrace("zqxtypeorderq", "zqxtypeorderq");
        var rows = SearchResultMapper.BuildQuickResults(
            [new SearchResult { Path = @"C:\Notes\zqxtypeorderq.txt", Name = "zqxtypeorderq.txt" }],
            "zqxtypeorderq", scope: null, contextDirectory: null, isInlineWindow: false,
            rankingTrace: trace, typeOrder: [.. order]);
        trace.RecordDisplayedPage(rows, rows, isFinal: true);

        StringAssert.Contains(RankingExplanationExport.BuildText(rows, "zqxtypeorderq"), $"rank.type={expectedFilesRank}\n");
    }

    // The rank an index shortcut borrows from Applications is resolved by the dispatcher with the order, once
    // per query. Here no Applications provider is loaded, so a re-read would fall back to the best listed
    // non-file type ("apps", rank 0); the passed int.MaxValue (nothing to borrow) must win, and so must a passed 0.
    [TestMethod]
    [DataRow(int.MaxValue, 1)]
    [DataRow(0, 0)]
    public void BuildQuickResults_ShortcutsBorrowTheApplicationsRankTheDispatcherPassed(int applicationTypeRank, int expectedShortcutRank)
    {
        var trace = new QuickSearchRankingTrace("zqxshortcutq", "zqxshortcutq");
        var rows = SearchResultMapper.BuildQuickResults(
            [new SearchResult { Path = @"C:\Notes\zqxshortcutq.lnk", Name = "zqxshortcutq.lnk" }],
            "zqxshortcutq", scope: null, contextDirectory: null, isInlineWindow: false, rankingTrace: trace,
            typeOrder: ["apps", SearchResultTypePriority.FilesTypeId, SearchResultTypePriority.FoldersTypeId],
            applicationTypeRank: applicationTypeRank);
        trace.RecordDisplayedPage(rows, rows, isFinal: true);

        StringAssert.Contains(RankingExplanationExport.BuildText(rows, "zqxshortcutq"), $"rank.type={expectedShortcutRank}\n");
    }

    // Under a file-only category tab (Documents, Images, ...) or a query token the dispatcher passes fileRowsOnly,
    // and a shortcut keeps the Files rank even though Applications (rank 0) is above Files: it is one of the files
    // the list keeps.
    [TestMethod]
    public void BuildQuickResults_WhenOnlyFileRowsAreKept_AShortcutKeepsTheFilesRank()
    {
        var trace = new QuickSearchRankingTrace("zqxtabq", "zqxtabq");
        var rows = SearchResultMapper.BuildQuickResults(
            [new SearchResult { Path = @"C:\Notes\zqxtabq.lnk", Name = "zqxtabq.lnk" }],
            "zqxtabq", scope: null, contextDirectory: null, isInlineWindow: false, rankingTrace: trace,
            typeOrder: ["apps", SearchResultTypePriority.FilesTypeId, SearchResultTypePriority.FoldersTypeId],
            applicationTypeRank: 0, fileRowsOnly: true);
        trace.RecordDisplayedPage(rows, rows, isFinal: true);

        StringAssert.Contains(RankingExplanationExport.BuildText(rows, "zqxtabq"), "rank.type=1\n");
    }

    // A query token keeps only File and Directory rows, so the list has no Applications row. With Applications
    // above Files and TypeBeforeStart, a borrowed rank let "Desktop zqxtokq.lnk" (whole word at 8) lead
    // "zqxtokq notes.zip" (whole word at 0) in it. With fileRowsOnly the shortcut ranks as a file and the earlier
    // start wins; without it the shortcut still borrows, so the flag is what decides.
    [TestMethod]
    [DataRow(true, new[] { @"C:\Data\zqxtokq notes.zip", @"C:\Links\Desktop zqxtokq.lnk" })]
    [DataRow(false, new[] { @"C:\Links\Desktop zqxtokq.lnk", @"C:\Data\zqxtokq notes.zip" })]
    public void BuildQuickResults_WhenOnlyFileRowsAreKept_AnIndexShortcutDoesNotLeadAnEarlierWholeWordFile(bool fileRowsOnly, string[] expected)
    {
        var rows = SearchResultMapper.BuildQuickResults(
            [new SearchResult { Path = @"C:\Links\Desktop zqxtokq.lnk", Name = "Desktop zqxtokq.lnk" },
             new SearchResult { Path = @"C:\Data\zqxtokq notes.zip", Name = "zqxtokq notes.zip" }],
            "zqxtokq", scope: null, contextDirectory: null, isInlineWindow: false, skipDisplayCap: true,
            rankContext: new RankContext(null, demotedFilesTypeRank: 1),
            typeOrder: ["apps", SearchResultTypePriority.FilesTypeId, SearchResultTypePriority.FoldersTypeId],
            applicationTypeRank: 0, fileRowsOnly: fileRowsOnly);

        var fileRows = rows.Where(r => r.ResultKind is "File" or "Directory").Select(r => r.FullPath).ToArray();
        CollectionAssert.AreEqual(expected, fileRows, string.Join(" | ", fileRows));
    }

    private static SearchResultMapper.RankedCandidate Candidate(
        string path,
        string name,
        string kind = "File",
        RankingCandidateSource source = RankingCandidateSource.FileIndex)
    {
        var result = new AppSearchResult
        {
            Name = name,
            FullPath = path,
            ParentDir = @"D:\",
            Drive = "D",
            ResultKind = kind,
            SearchQuery = "raw"
        };
        return new SearchResultMapper.RankedCandidate(
            result,
            false,
            0,
            0,
            new MatchRank(MatchRank.TierName, 0, 1, 1),
            path,
            Source: source);
    }
}
