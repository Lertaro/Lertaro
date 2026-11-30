using System.Runtime.CompilerServices;
using Lertaro.Core.SearchIndex;

namespace Lertaro.Core.Tests.SearchRanking;

// With a type other than Folders above Files, the quick window sorts with RankKeyComparer.TypeBeforeStart: the type order
// outranks the left edge and start between two whole-word or two word-start hits. With Files first (the
// never-reordered default) it sorts with RankKeyComparer.Instance, as before. The reported "Telly" rows,
// matched by the live matcher and keyed by the live kernel.
[TestClass]
public sealed class TypeAboveFilesRankingTests
{
    private enum Bucket { App, Files, Folders }

    private sealed record Row(string Token, string Name, string Path, bool IsDir, Bucket Type, MatchEvidenceField Field);

    private static readonly Row[] TellyRows =
    [
        new("app", "Desktop Telly", @"C:\Users\u\AppData\Roaming\Microsoft\Windows\Start Menu\Programs\Desktop Telly.lnk", false, Bucket.App, MatchEvidenceField.DisplayTitle),
        new("telly-zip", "telly.zip", @"E:\Emulation\Fightcade\emulator\fbneo\ROMs\coleco\telly.zip", false, Bucket.Files, MatchEvidenceField.FileName),
        new("telly-turtle", "Telly Turtle (ColecoVision).uce", @"E:\FansOfSauce\getsauceywithColeco\ColecoVision\Telly Turtle (ColecoVision).uce", false, Bucket.Files, MatchEvidenceField.FileName),
        new("cv-telly-titles", "cv_telly.png", @"E:\Emulation\Fightcade\emulator\fbneo\titles\cv_telly.png", false, Bucket.Files, MatchEvidenceField.FileName),
        new("cv-telly-preview", "cv_telly.png", @"E:\Emulation\Fightcade\emulator\fbneo\preview\cv_telly.png", false, Bucket.Files, MatchEvidenceField.FileName),
        new("install-dir", "Desktop Telly", @"C:\Users\u\AppData\Local\Desktop Telly", true, Bucket.Folders, MatchEvidenceField.FileName),
        new("setup-exe", "Desktop Telly_2.0.7_x64-setup.exe", @"C:\Users\u\Downloads\Desktop Telly_2.0.7_x64-setup.exe", false, Bucket.Files, MatchEvidenceField.FileName),
        // "telly" inside the word "Jettelly": the inside-word hit no type order may lift.
        new("jettelly-pdf", "Jettelly Publishing - The Unity Shaders Bible.pdf", @"C:\Users\u\Documents\eBooks\Jettelly Publishing - The Unity Shaders Bible.pdf", false, Bucket.Files, MatchEvidenceField.FileName),
    ];

    // The quick window's inputs for one order: the type ranks it assigns, the exact-name cap a file on the
    // Files rank gets when another type leads (a folder's is on whenever anything but Files leads Folders),
    // and the comparer RankedCandidateOrdering picks from the same signal. The file signal is the replay
    // harness's mirror of the App helper (RankingCase.FilesRankBehindAnotherTypeIn).
    private static string[] RankTelly(Bucket[] order)
    {
        var filesRank = RankingCase.FilesRankBehindAnotherTypeIn(order.Select(type => type.ToString()).ToArray());
        var foldersRank = Array.IndexOf(order, Bucket.Folders);
        var foldersBehindAnotherType = order.Take(foldersRank).Any(type => type != Bucket.Files);
        var q = FuzzyQuery.Parse("Telly");
        var rows = TellyRows.Select(r =>
        {
            var m = q.RankWithEvidence(r.Name, r.Field, isDirectory: r.IsDir);
            var signals = new RankSignals(m.Rank, false, false, IndexRuleEffect.Normal, false, 0,
                Array.IndexOf(order, r.Type), r.IsDir, r.Name, r.Path, RankPolicy.DriveRank(r.Path),
                DemoteDirectoryIdentity: foldersBehindAnotherType,
                DemoteFileIdentity: filesRank is not null && r.Type == Bucket.Files);
            return (r.Token, Key: RankPolicy.BuildKey(signals, HistoryTier.None, m.Evidence));
        }).ToArray();
        var comparer = filesRank is int rank ? RankKeyComparer.TypeBeforeStart(rank) : RankKeyComparer.Instance;
        return rows.OrderBy(x => x.Key, comparer).Select(x => x.Token).ToArray();
    }

    [TestMethod]
    public void Telly_ApplicationsAboveFiles_PutsTheAppAboveEveryWholeWordFileAndFolder()
    {
        var ranked = RankTelly([Bucket.App, Bucket.Files, Bucket.Folders]);

        CollectionAssert.AreEqual(
            new[] { "app", "telly-zip", "telly-turtle", "cv-telly-titles", "cv-telly-preview", "setup-exe", "install-dir", "jettelly-pdf" },
            ranked,
            string.Join(", ", ranked));
    }

    // The never-reordered default: Files, Folders, then the providers. Placement decides first, as it always
    // has, so the app stays behind the files whose "telly" starts earlier.
    [TestMethod]
    public void Telly_FilesFirst_KeepsThePlacementFirstOrder()
    {
        var ranked = RankTelly([Bucket.Files, Bucket.Folders, Bucket.App]);

        CollectionAssert.AreEqual(
            new[] { "telly-zip", "telly-turtle", "cv-telly-titles", "cv-telly-preview", "setup-exe", "install-dir", "app", "jettelly-pdf" },
            ranked,
            string.Join(", ", ranked));
    }

    // An inside-word hit of the leading type: "ettelly" only occurs inside "Jettelly", and the type order must
    // not lift that app over a file whose name starts with the query.
    [TestMethod]
    public void TypeBeforeStart_DoesNotLiftAnInsideWordAppOverAWordStartFile()
    {
        var q = FuzzyQuery.Parse("ettelly");
        var app = q.RankWithEvidence("Jettelly Launcher", MatchEvidenceField.DisplayTitle, isDirectory: false);
        var file = q.RankWithEvidence("ettelly_notes.txt", MatchEvidenceField.FileName, isDirectory: false);
        Assert.AreEqual(MatchRank.ShapeInsideWord, app.Rank.Shape, "precondition: the app hit is inside a word");
        Assert.IsLessThan(MatchRank.ShapeInsideWord, file.Rank.Shape, "precondition: the file hit is not");

        var appKey = RankPolicy.BuildKey(new RankSignals(app.Rank, false, false, IndexRuleEffect.Normal, false, 0, 0,
            false, "Jettelly Launcher", @"C:\Start\Jettelly Launcher.lnk", 'C'), HistoryTier.None, app.Evidence);
        var fileKey = RankPolicy.BuildKey(new RankSignals(file.Rank, false, false, IndexRuleEffect.Normal, false, 0, 1,
            false, "ettelly_notes.txt", @"D:\ettelly_notes.txt", 'D', DemoteFileIdentity: true), HistoryTier.None, file.Evidence);

        Assert.IsGreaterThan(0, RankKeyComparer.TypeBeforeStart(1).Compare(appKey, fileKey));
    }

    private static string Fixture(string name, [CallerFilePath] string source = "") =>
        Path.Combine(Path.GetDirectoryName(source)!, "Fixtures", name);

    private static RankingCase ShadowCase(string id) =>
        RankingCaseFixtureLoader.LoadReplayCases(Fixture("ranking-shadow-v3-cases.v1.json")).Single(c => c.Id == id);

    // The same case with Files moved to the top, as a never-reordered list has it: every row keeps its type and
    // gets that type's rank in the new order, so only the order differs.
    private static RankingCase FilesFirst(RankingCase rankingCase)
    {
        string[] order = ["Files", "Folders", .. rankingCase.TypeOrder.Where(type => type is not ("Files" or "Folders"))];
        return rankingCase with
        {
            TypeOrder = order,
            Candidates = rankingCase.Candidates
                .Select(row => row with { TypeRank = Array.IndexOf(order, rankingCase.TypeOrder[row.TypeRank]) })
                .ToArray(),
        };
    }

    [TestMethod]
    public void TellyReplay_OnlyAnOrderWithAppsAboveFilesMovesTheApp()
    {
        var appsFirst = ShadowCase("telly-app-beats-earlier-placed-whole-word-files-when-apps-lead-files");
        Assert.AreEqual(1, appsFirst.FilesRankBehindAnotherType);
        var filesFirst = FilesFirst(appsFirst);
        Assert.IsNull(filesFirst.FilesRankBehindAnotherType);

        CollectionAssert.AreEqual(
            new[] { "telly-app", "telly-zip", "telly-turtle", "cv-telly-titles", "cv-telly-preview", "telly-install-dir" },
            V3OfflineRankingPolicy.Instance.Rank(appsFirst).Tokens.ToArray());
        CollectionAssert.AreEqual(
            new[] { "telly-zip", "telly-turtle", "cv-telly-titles", "cv-telly-preview", "telly-install-dir", "telly-app" },
            V3OfflineRankingPolicy.Instance.Rank(filesFirst).Tokens.ToArray());
    }

    // #437's shortcut has "ocr" as a whole word at 6, so with Applications above Files it now leads the file
    // named "ocr" (whole word at 0, its exact name capped because Applications lead Files). With Files first
    // the file keeps its complete-name lead, as on main.
    [TestMethod]
    public void OcrReplay_AppsAboveFilesLeadsWithTheWholeWordShortcut_FilesFirstKeepsTheFile()
    {
        var appsFirst = ShadowCase("ocr-whole-word-shortcut-beats-earlier-placed-file-when-apps-lead-files");
        // The recorded shapes are the live matcher's: both hits are whole words.
        var q = FuzzyQuery.Parse("ocr");
        var shortcut = q.RankWithEvidence("截图截屏标注ocr屏幕批注录屏", MatchEvidenceField.DisplayTitle, isDirectory: false).Rank;
        Assert.AreEqual(MatchRank.ShapeWholeWord, shortcut.Shape);
        Assert.AreEqual(6, shortcut.Start);
        Assert.AreEqual(MatchRank.ShapeWholeWord, q.RankWithEvidence("ocr", MatchEvidenceField.FileName, isDirectory: false).Rank.Shape);

        CollectionAssert.AreEqual(
            new[] { "ocr-long-lnk", "ocr-file" },
            V3OfflineRankingPolicy.Instance.Rank(appsFirst).Tokens.ToArray());
        CollectionAssert.AreEqual(
            new[] { "ocr-file", "ocr-long-lnk" },
            V3OfflineRankingPolicy.Instance.Rank(FilesFirst(appsFirst)).Tokens.ToArray());
    }
}
