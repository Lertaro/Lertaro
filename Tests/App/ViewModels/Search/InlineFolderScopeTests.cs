using System.IO;
using Lertaro.App.ViewModels.Search;
using Lertaro.App.ViewModels.Search.Mapping;
using Lertaro.App.Views.InlineSearchWindow.Helpers;
using Lertaro.Core;

namespace Lertaro.App.Tests.ViewModels.Search;

// The card offers folders only over a dialog whose target field takes nothing but a folder. Over an Open/Save
// dialog, where the name box wants a file, and typed into an Explorer window's own search box, where the card
// is that window's search, it keeps finding files -- so these cover both halves: what the scope filters out,
// and what everything else must still get.
[TestClass]
public sealed class InlineFolderScopeTests
{
    private static SearchResult Row(string path, bool isDir) =>
        new() { Path = path, Name = Path.GetFileName(path), IsDir = isDir };

    private static List<SearchResult> OneFileAndTwoFolders() =>
    [
        Row(@"C:\Notes\report.docx", isDir: false),
        Row(@"C:\Reports", isDir: true),
        Row(@"C:\Desktop\report-final", isDir: true),
    ];

    [TestMethod]
    public void FolderScope_DirectMatchesLeadAndFilesBecomeTheirContainingFolders()
    {
        var ranked = SearchResultMapper.BuildQuickResults(
            OneFileAndTwoFolders(), "report", scope: null, contextDirectory: null,
            isInlineWindow: true, folderScope: true);
        var result = InlineFolderResults.Compose(ranked, "report", final: true);
        Assert.HasCount(5, result);
        Assert.IsTrue(result[0].IsSearchSectionHeader && result[3].IsSearchSectionHeader);
        Assert.IsTrue(result.All(row => row.IsDir || row.IsSearchSectionHeader));
        CollectionAssert.AreEquivalent(
            new[] { @"C:\Desktop\report-final", @"C:\Reports" },
            result.Skip(1).Take(2).Select(row => row.FullPath).ToList());
        Assert.AreEqual(@"C:\Notes", result[4].FullPath);
        Assert.AreEqual("report.docx", result[4].ParentDir);
        Assert.AreEqual(@"C:\Notes\", InlineDialogNavigation.FolderTarget(result[4]));
    }

    private static AppSearchResult Hit(string path, bool directory = false) =>
        SearchResultHelper.CreateUiResult(Row(path, directory), "report", 0, false, null);

    [TestMethod]
    public void FolderScope_ClaimsDirectMatchesFirstAndKeepsTheHighestRankedFilePerParent()
    {
        var rows = InlineFolderResults.Compose([
            Hit(@"C:\Notes\report.pdf"), Hit(@"C:\Reports\report.pdf"), Hit(@"c:\NOTES\report.txt"),
            Hit(@"D:\Notes\report.pdf"), Hit(@"c:\REPORTS\", true)
        ], "report", final: true);
        CollectionAssert.AreEqual(new[] { @"c:\REPORTS\", @"C:\Notes", @"D:\Notes" },
            rows.Where(r => r.IsDir).Select(r => r.FullPath).ToArray());
        Assert.AreEqual("report.pdf", rows[3].ParentDir);
        Assert.AreEqual(@"D:\Notes", rows[4].Name);
        CollectionAssert.AreEqual(Enumerable.Range(0, rows.Count).ToArray(), rows.Select(r => r.Index).ToArray());
    }

    [TestMethod]
    [DataRow(@"C:\report.pdf", @"C:\")]
    [DataRow(@"\\server\share\report.pdf", @"\\server\share\")]
    [DataRow(@"\\server\share\Docs\report.pdf", @"\\server\share\Docs\")]
    public void FolderScope_FileOnlyMatchSelectsItsParent(string path, string target)
    {
        var rows = InlineFolderResults.Compose([Hit(path)], "report", final: true);
        Assert.HasCount(2, rows);
        var selected = InlineResultTargetResolver.ResolveEnterTarget(rows, -1);
        Assert.AreEqual(target, InlineDialogNavigation.FolderTarget(selected));
        Assert.AreSame(rows[1], selected);
        Assert.AreEqual(rows[1].FullPath, rows[1].ContextDirectory);
    }

    [TestMethod]
    public void FolderScope_LateFileInSameFolderRefreshesTheDisplayedName()
    {
        var before = InlineFolderResults.Compose([Hit(@"C:\Notes\report.pdf")], "report", false);
        var after = InlineFolderResults.Compose([Hit(@"C:\Notes\report.txt")], "report", true);
        Assert.IsFalse(SearchResultsReconciler.ItemsEqual(before[1], after[1]));
    }

    [TestMethod]
    public void FolderScope_BudgetsEachGroupAfterRankingAndDeduplication()
    {
        var candidates = Enumerable.Range(0, 60).Select(i => Row($@"C:\report{i}", true))
            .Concat(Enumerable.Range(0, 60).Select(i => Row($@"D:\{i}\report.pdf", false))).ToList();
        var ranked = SearchResultMapper.BuildQuickResults(candidates, "report", null, null, true, folderScope: true);
        var rows = InlineFolderResults.Compose(ranked, "report", true);
        Assert.HasCount(50, rows.Where(r => r.IsDir && r.FullPath.StartsWith(@"C:\", StringComparison.Ordinal)));
        Assert.HasCount(50, rows.Where(r => r.IsDir && r.FullPath.StartsWith(@"D:\", StringComparison.Ordinal)));
        Assert.AreEqual("__SHOW_MORE__", rows[^1].FullPath);
    }

    [TestMethod]
    public void DirectChildrenPickerBudgetsDoNotStarveEachOtherInEitherOrder()
    {
        DirectChildrenLocator.Entry[] entries = [
            new("report.txt", @"C:\report.txt", false, FileAttributes.Normal),
            new("report.pdf", @"C:\report.pdf", false, FileAttributes.Normal),
            new("reports", @"C:\reports", true, FileAttributes.Directory),
            new("reports2", @"C:\reports2", true, FileAttributes.Directory)
        ];
        foreach (var listing in new[] { entries, entries.Reverse().ToArray() })
        {
            var hits = new List<SearchResult>();
            var emitted = DirectChildrenLocator.MatchInto(listing, @"C:\", "report", 1, hits.Add,
                CancellationToken.None, separateFileLimit: 1);
            Assert.AreEqual(2, emitted);
            Assert.ContainsSingle(hits.Where(hit => hit.IsDir));
            Assert.ContainsSingle(hits.Where(hit => !hit.IsDir));

            hits.Clear();
            DirectChildrenLocator.MatchInto(listing, @"C:\", "report", 1, hits.Add, CancellationToken.None);
            Assert.AreEqual(listing[0].Path, Assert.ContainsSingle(hits).Path);
        }
    }

    [TestMethod]
    public void FolderScope_SkipsPlaceholdersAndVirtualFilesAndKeepsPluginActions()
    {
        List<AppSearchResult> rows = [Hit("relative.txt"), Hit("shell:example"), Hit("__SHOW_MORE__"),
            new() { ResultKind = "Application", FullPath = @"C:\Apps\report.exe" }];
        SearchResultHelper.AddSectionHeader(rows, "Commands", "report");
        Assert.IsEmpty(InlineFolderResults.Compose(rows, "report", false));
        Assert.IsTrue(Assert.ContainsSingle(InlineFolderResults.Compose(rows, "report", true)).IsEmptyResult);
        rows.Add(new() { ResultKind = "PluginAction", FullPath = "__PLUGIN_ACTION__:report" });
        CollectionAssert.AreEqual(rows.TakeLast(2).ToArray(), InlineFolderResults.Compose(rows, "report", true));
    }

    // The reported regression: an Explorer window's own search box lost files when the dialog scope was
    // applied to every inline search. isInlineWindow alone must not filter anything.
    [TestMethod]
    public void BuildQuickResults_ExplorerWindowSearch_KeepsFiles()
    {
        var result = SearchResultMapper.BuildQuickResults(
            OneFileAndTwoFolders(), "report", scope: null, contextDirectory: null,
            isInlineWindow: true, folderScope: false);

        Assert.HasCount(3, result);
        Assert.IsTrue(result.Any(row => row.FullPath == @"C:\Notes\report.docx"));
    }

    // The quick and full windows are deliberately untouched by the scope (decided 2026-09-22: whatever those
    // windows find is what they return).
    [TestMethod]
    public void BuildQuickResults_QuickWindow_KeepsFiles()
    {
        var result = SearchResultMapper.BuildQuickResults(
            OneFileAndTwoFolders(), "report", scope: null, contextDirectory: null, isInlineWindow: false);

        Assert.HasCount(3, result);
        Assert.IsTrue(result.Any(row => row.FullPath == @"C:\Notes\report.docx" && !row.IsDir));
    }

    // The "Current Folder" tier reads a real listing, so this is a real directory: a file and a folder
    // sharing the query's word must be treated differently by the two scopes and only by the dialog one.
    [TestMethod]
    public async Task LoadDirectChildren_FolderScope_UnindexedFileCanSuggestTheCurrentFolder()
    {
        var root = Directory.CreateTempSubdirectory("lertaro-inline-folder-scope-").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "reports-2026"));
            File.WriteAllText(Path.Combine(root, "reports-draft.docx"), string.Empty);

            var scoped = InlineFolderResults.Compose(await Locate(root, folderScope: true), "reports", true);
            CollectionAssert.AreEqual(new[] { Path.Combine(root, "reports-2026"), root },
                scoped.Where(row => row.IsDir).Select(row => row.FullPath).ToArray());
            Assert.AreEqual("reports-draft.docx", scoped[^1].ParentDir);

            var unscoped = await Locate(root, folderScope: false);
            CollectionAssert.AreEquivalent(
                new[] { "reports-2026", "reports-draft.docx" },
                unscoped.Select(row => row.Name).ToList());
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { }
        }
    }

    private static async Task<List<AppSearchResult>> Locate(string directory, bool folderScope)
    {
        var localMatches = new List<AppSearchResult>();
        await ExplorerSearchHelper.LoadDirectChildrenAsync(
            "reports", 50, directory, localMatches, CancellationToken.None, folderScope: folderScope).ConfigureAwait(false);
        return localMatches;
    }

    // The renderer needs a live search service and a WPF dispatcher. Both renderer paths must use the
    // target captured before debounce, including when the dialog cannot report its current directory.
    [TestMethod]
    public void TheFolderScopeIsAskedOfTheDialogTargetAndNotOfTheInlineWindow()
    {
        var engine = Source("App/ViewModels/Search/SearchExecutionEngine.cs");

        Assert.DoesNotContain("TargetIsFolderOnly", engine,
            "the engine must use the original query's scope even if another window gains focus");
        Assert.HasCount(2, LinesWith(engine, "foldersOnly: folderScope"),
            "and both renderer paths must take that answer rather than the bare inline flag");
        Assert.IsEmpty(LinesWith(engine, "foldersOnly: isInlineSearchContext"),
            "no path may fall back to scoping every inline search");

        var dispatch = Source("App/ViewModels/Search/Dispatch/SearchDispatchController.cs");

        Assert.Contains("isInlineContext && InlineSearchManager.Instance.ExplorerTracker.ActiveAdapter?.TargetIsFolderOnly == true", dispatch,
            "the dispatcher must require both inline search and a folder-only target");
        Assert.Contains("folderScope: folderScope", dispatch,
            "and hand it to the mapper, whose history and favorite rows bypass the engine filter");
        Assert.Contains("hasTokens || hasScope || folderScope", dispatch,
            "the widened budget belongs to the scope alone, so an Explorer search keeps its 51 rows");
    }

    private static List<string> LinesWith(string source, string needle) =>
        source.Split('\n').Where(line => line.Contains(needle, StringComparison.Ordinal)).Select(line => line.Trim()).ToList();

    private static string Source(string relativePath) =>
        File.ReadAllText(Path.Combine(RepoRoot(), relativePath.Replace('/', Path.DirectorySeparatorChar)))
            .Replace("\r\n", "\n");

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "AGENTS.md")))
            dir = dir.Parent;
        Assert.IsNotNull(dir, "could not locate the repository root");
        return dir!.FullName;
    }
}
