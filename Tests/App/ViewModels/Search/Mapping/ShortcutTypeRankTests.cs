using System.IO;

using Lertaro.App.ViewModels.Search;
using Lertaro.App.ViewModels.Search.Mapping;
using Lertaro.Core.SearchIndex;
using Lertaro.PluginSdk.Helpers;

namespace Lertaro.App.Tests.ViewModels.Search.Mapping;

// A .lnk is a file row and an application shortcut at once, and it ranks as whichever identity the user put
// first (SearchResultTypePriority.ShortcutRank). Before this, a shortcut the app provider never indexed kept
// only the Files rank, so "Shortcut" first in the settings did nothing for it. These cases pin the wiring in
// SearchResultMapper, which used to be reachable only through a real search.
[TestClass]
public sealed class ShortcutTypeRankTests
{
    private const int AppRank = 0;
    private const int FilesRank = 2;

    private static SearchResultMapper.RankedCandidate Candidate(string path, int typeRank, bool isDir = false, string resultKind = "") =>
        new(
            new AppSearchResult { FullPath = path, Name = Path.GetFileName(path), IsDir = isDir, ResultKind = resultKind },
            false,
            0,
            typeRank,
            new MatchRank(MatchRank.TierName, 0, 1.0),
            path);

    private static List<SearchResultMapper.RankedCandidate> Apply(params SearchResultMapper.RankedCandidate[] rows)
    {
        var candidates = rows.ToList();
        SearchResultMapper.ApplyShortcutTypeRank(candidates, FilesRank, AppRank, triggeredTypeId: null, inFileFilterScope: false);
        return candidates;
    }

    [TestMethod]
    public void AShortcutFileOnTheFilesRankTakesTheBetterRankNextToTheFolderItCompetedWith()
    {
        var rows = Apply(
            Candidate(@"D:\tools\smalltools\重复文件", FilesRank, isDir: true),
            Candidate(@"D:\tools\smalltools\Auslogics Duplicate File Finder.lnk", FilesRank));

        Assert.AreEqual(FilesRank, rows[0].TypeRank, "a folder keeps the Files rank");
        Assert.AreEqual(AppRank, rows[1].TypeRank, "the shortcut borrows the application rank");
    }

    [TestMethod]
    public void AnApplicationRowAnExecutableAndAWebShortcutKeepTheirOwnRanks()
    {
        var rows = Apply(
            Candidate(@"C:\ProgramData\Microsoft\Windows\Start Menu\Programs\Chrome.lnk", AppRank, resultKind: "Application"),
            Candidate(@"C:\Program Files\Notepad++\notepad++.exe", FilesRank),
            Candidate(@"D:\tools\GitHub.url", FilesRank));

        Assert.AreEqual(AppRank, rows[0].TypeRank, "an indexed .lnk already carries the app rank");
        Assert.AreEqual(FilesRank, rows[1].TypeRank, "an .exe is a file, not an application shortcut");
        Assert.AreEqual(FilesRank, rows[2].TypeRank, "a .url points at a page, so it stays a file row");
    }

    // The mirrored order must be a no-op: min(app, files) is never worse than the row's file identity, so
    // "Files" first cannot demote a shortcut the way an unconditional app-rank override would.
    [TestMethod]
    public void NothingMovesWhenFilesAreRankedFirst()
    {
        var candidates = new List<SearchResultMapper.RankedCandidate>
        {
            Candidate(@"D:\tools\a.lnk", AppRank),
            Candidate(@"D:\tools\b", FilesRank, isDir: true),
        };

        SearchResultMapper.ApplyShortcutTypeRank(candidates, FilesRank, FilesRank, triggeredTypeId: null, inFileFilterScope: false);

        Assert.AreEqual(AppRank, candidates[0].TypeRank);
        Assert.AreEqual(FilesRank, candidates[1].TypeRank);
    }

    // The Files trigger keeps an index shortcut as a file (the Applications trigger drops it as one), so a
    // Files-only list ranks it as one. Borrowing the Applications rank there let "ocr" list #437's long
    // shortcut (whole word at 6) above a file whose whole-word hit starts at 0, on type alone, under an
    // Applications-above-Files order. A file-filter scope is the same kind of file-only result set: it drops
    // every searchable item, Applications included. Without either, and under any other trigger, it still borrows.
    [TestMethod]
    public void UnderTheFilesTriggerOrAFileFilterScope_AShortcutKeepsTheFilesRank_SoAnEarlierWholeWordFileLeadsIt()
    {
        string[] Order(string? trigger, bool inFileFilterScope = false)
        {
            var candidates = new[] { (@"D:\tools\截图截屏标注ocr屏幕批注录屏.lnk", "截图截屏标注ocr屏幕批注录屏.lnk"), (@"D:\scans\ocr scan.pdf", "ocr scan.pdf") }
                .Select(row =>
                {
                    var match = FuzzyMatcher.ComputeMatchRank(row.Item2, "ocr");
                    return Candidate(row.Item1, FilesRank) with
                    {
                        Match = match,
                        Evidence = MatchEvidence.Accepted("ocr", row.Item2, MatchEvidenceField.FileName, match),
                    };
                })
                .ToList();
            SearchResultMapper.ApplyShortcutTypeRank(candidates, FilesRank, AppRank, trigger, inFileFilterScope);
            // Applications above Files: the quick window caps file rows on the Files rank and sorts with
            // RankKeyComparer.TypeBeforeStart.
            return RankedCandidateOrdering.Order(candidates, new RankContext(null, demotedFilesTypeRank: FilesRank))
                .Select(row => Path.GetFileName(row.NormalizedPath))
                .ToArray();
        }

        CollectionAssert.AreEqual(new[] { "ocr scan.pdf", "截图截屏标注ocr屏幕批注录屏.lnk" }, Order(SearchResultTypePriority.FilesTypeId));
        CollectionAssert.AreEqual(new[] { "ocr scan.pdf", "截图截屏标注ocr屏幕批注录屏.lnk" }, Order(null, inFileFilterScope: true));
        CollectionAssert.AreEqual(new[] { "截图截屏标注ocr屏幕批注录屏.lnk", "ocr scan.pdf" }, Order(null));
        CollectionAssert.AreEqual(new[] { "截图截屏标注ocr屏幕批注录屏.lnk", "ocr scan.pdf" }, Order("apps"),
            "only the Files trigger or a file-filter scope keeps the shortcut on the Files rank");
    }

    // The built-in tabs that keep only files. All, Applications, Folders, Settings and a custom rule tab (null)
    // keep the type order.
    [TestMethod]
    [DataRow(SearchCategoryFilter.File, true)]
    [DataRow(SearchCategoryFilter.Document, true)]
    [DataRow(SearchCategoryFilter.Image, true)]
    [DataRow(SearchCategoryFilter.Video, true)]
    [DataRow(SearchCategoryFilter.Audio, true)]
    [DataRow(SearchCategoryFilter.Archive, true)]
    [DataRow(SearchCategoryFilter.All, false)]
    [DataRow(SearchCategoryFilter.Application, false)]
    [DataRow(SearchCategoryFilter.Folder, false)]
    [DataRow(SearchCategoryFilter.Settings, false)]
    [DataRow(null, false)]
    public void IsFileOnlyTab_IsTrueOnlyForTheBuiltInFileTabs(SearchCategoryFilter? category, bool expected)
        => Assert.AreEqual(expected, SearchResultMapper.IsFileOnlyTab(category));

    // A query token keeps only file rows whatever the tab; without one, only a file-only tab does.
    [TestMethod]
    [DataRow(true, null, true)]
    [DataRow(true, SearchCategoryFilter.Application, true)]
    [DataRow(false, SearchCategoryFilter.Document, true)]
    [DataRow(false, SearchCategoryFilter.Application, false)]
    [DataRow(false, null, false)]
    public void KeepsOnlyFileRows_IsTrueForAQueryTokenOrAFileOnlyTab(bool hasTokens, SearchCategoryFilter? category, bool expected)
        => Assert.AreEqual(expected, SearchResultMapper.KeepsOnlyFileRows(hasTokens, category));

    // A tab classifies a shortcut by its target, so the Documents tab keeps a Start Menu shortcut to a PDF as an
    // Applications row. Under a file-only tab it ranks on the Files rank like the PDF itself; so does an index
    // shortcut. A folder keeps the Folders rank, and a row ranked below Files is not lifted to it: with the
    // default Files-first order it would tie the files on type and could win on coverage.
    [TestMethod]
    public void RankFileRowsAsFiles_PutsRowsAboveFilesOnTheFilesRank_AndLeavesFoldersAndRowsBelowFiles()
    {
        const int foldersRank = 3;
        const int belowFilesRank = 4;
        var candidates = new List<SearchResultMapper.RankedCandidate>
        {
            Candidate(@"C:\ProgramData\Microsoft\Windows\Start Menu\Programs\Contoso Manual.lnk", AppRank, resultKind: "Application"),
            Candidate(@"D:\docs\manual shortcut.lnk", AppRank),
            Candidate(@"D:\docs\manual.pdf", FilesRank),
            Candidate(@"D:\docs\manuals", foldersRank, isDir: true),
            Candidate(@"C:\ProgramData\Microsoft\Windows\Start Menu\Programs\Manual.lnk", belowFilesRank, resultKind: "Application"),
        };

        SearchResultMapper.RankFileRowsAsFiles(candidates, FilesRank);

        CollectionAssert.AreEqual(new[] { FilesRank, FilesRank, FilesRank, foldersRank, belowFilesRank }, candidates.Select(c => c.TypeRank).ToArray());
    }

    [TestMethod]
    public void NothingMovesWhenTheApplicationTypeIsNotListed()
    {
        var candidates = new List<SearchResultMapper.RankedCandidate> { Candidate(@"D:\tools\a.lnk", int.MaxValue) };

        SearchResultMapper.ApplyShortcutTypeRank(candidates, int.MaxValue, int.MaxValue, triggeredTypeId: null, inFileFilterScope: false);

        Assert.AreEqual(int.MaxValue, candidates[0].TypeRank);
    }
}
