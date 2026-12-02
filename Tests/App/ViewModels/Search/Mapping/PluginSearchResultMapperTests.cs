using System.IO;
using Lertaro.App.ViewModels.Search.Mapping;
using Lertaro.PluginSdk.Abstractions;
using Lertaro.PluginSdk.Abstractions.Plugins;
using Lertaro.Plugins.CoreExtensions.Providers.Filters;

namespace Lertaro.App.Tests.ViewModels.Search.Mapping;

[TestClass]
public sealed class PluginSearchResultMapperTests
{
    [TestMethod]
    public void AddInstantResultItems_PreservesAsyncExecutionAndSuppressedPreview()
    {
        Func<ValueTask<bool>> execute = () => ValueTask.FromResult(false);
        var item = new InstantResultItem { Title = "Flow", ActionArgument = "flow-preview:test", OnExecuteAsync = execute, SuppressPreview = true };
        var rows = new List<AppSearchResult>();

        PluginSearchResultMapper.AddInstantResultItems(rows, [item], "query", new FakeComponent());

        var row = Assert.ContainsSingle(rows);
        Assert.AreSame(execute, row.InstantResultOnExecuteAsync);
        Assert.IsFalse(row.CanPreview);
    }

    [TestMethod]
    public void AddInstantResultItems_RealFile_MapsAsFileResult()
    {
        var tempFile = Path.Combine(Path.GetTempPath(), $"mapper_test_{Guid.NewGuid():N}.txt");
        File.WriteAllText(tempFile, "x");
        try
        {
            var item = new InstantResultItem
            {
                Title = "mapper-test",
                ActionType = "Execute",
                ActionArgument = tempFile,
                Description = Path.GetDirectoryName(tempFile) ?? string.Empty
            };

            var rows = new List<AppSearchResult>();
            PluginSearchResultMapper.AddInstantResultItems(rows, new[] { item }, "query", new FakeComponent());

            Assert.HasCount(1, rows);
            Assert.AreEqual("File", rows[0].ResultKind);
            Assert.AreEqual(tempFile, rows[0].FullPath);
            Assert.IsTrue(rows[0].IsFullSearchFileResult, "full-window file rows must be marked so the type filter can exclude them");
        }
        finally
        {
            if (File.Exists(tempFile))
            {
                try { File.Delete(tempFile); } catch { }
            }
        }
    }

    private sealed class FakeComponent : IPluginComponent
    {
    }

    // ContentSearchInstantProvider's shape: one class that answers both the quick window's instant pass and the
    // full window's file results.
    private sealed class ContentSearchLike(params InstantResultItem[] items) : IInstantResultProvider, IFullSearchFileResultProvider
    {
        public string Name => "Content Search";
        public IEnumerable<InstantResultItem> GetInstantResults(string query) => items;
        public IReadOnlyList<InstantResultItem> GetFileResults(string query, int limit) => items;
    }

    private static Func<ISearchResult, bool> TypeTab(string id) =>
        new TypeFilterProvider().GetFilterGroups().Single().Items.Single(item => item.Id == id).MatchPredicate;

    // What ContentSearchResultBuilder.CreateResultItem builds for a hit.
    private static InstantResultItem ContentHit(string path) =>
        new() { Title = Path.GetFileName(path), Description = "snippet", ActionType = "Execute", ActionArgument = path, ResultKind = "File" };

    private static AppSearchResult MapThroughQuickWindow(IInstantResultProvider provider)
    {
        var rows = new List<AppSearchResult>();
        PluginSearchResultMapper.AddInstantResults(rows, "cs report", "report", false, null, [provider]);
        return Assert.ContainsSingle(rows);
    }

    private static AppSearchResult MapThroughFullWindow(InstantResultItem item, IPluginComponent provider)
    {
        var rows = new List<AppSearchResult>();
        PluginSearchResultMapper.AddInstantResultItems(rows, [item], "report", provider);
        return Assert.ContainsSingle(rows);
    }

    // The rows below go through the real mapper and the real type tabs, which is the only place the two halves
    // of "is this row a file" meet: the mapper decides the kind, the tab reads it.
    [TestMethod]
    [DoNotParallelize]
    [DataRow(true)]
    [DataRow(false)]
    public void UncContentHit_MatchesFileAndDocumentPredicates(bool quickWindow)
    {
        var hit = ContentHit(@"\\nas\share\report.pdf");
        var row = quickWindow ? MapThroughQuickWindow(new ContentSearchLike(hit)) : MapThroughFullWindow(hit, new ContentSearchLike());

        Assert.AreEqual("File", row.ResultKind);
        Assert.AreEqual(@"\\nas\share\report.pdf", row.FullPath);
        Assert.IsTrue(TypeTab("Type_File")(row));
        Assert.IsTrue(TypeTab("Type_Doc")(row));
    }

    [TestMethod]
    [DoNotParallelize]
    public void LocalContentHit_IsListedUnderFilesAndDocuments()
    {
        var path = Path.Combine(Path.GetTempPath(), $"type_tab_{Guid.NewGuid():N}.pdf");
        File.WriteAllText(path, "x");
        try
        {
            var row = MapThroughFullWindow(ContentHit(path), new ContentSearchLike());

            Assert.IsTrue(TypeTab("Type_File")(row));
            Assert.IsTrue(TypeTab("Type_Doc")(row));
        }
        finally { File.Delete(path); }
    }

    [TestMethod]
    [DoNotParallelize]
    [DataRow(@"\\nas\share\photos", "Directory", true)]
    [DataRow(@"\\wsl.localhost\Example\home", "Directory", false)]
    [DataRow("//nas/share/photos", "Directory", false)]
    [DataRow(@"\\nas\share\unknown.pdf", null, true)]
    [DataRow(@"\\nas\share\unknown.pdf", null, false)]
    public void RemoteExecuteRow_UsesTheIndividualItemsDeclaredKind(string path, string? kind, bool quick)
    {
        var item = new InstantResultItem { Title = "row", ActionType = "Execute", ActionArgument = path, ResultKind = kind };
        var provider = new ContentSearchLike(item);
        var row = quick ? MapThroughQuickWindow(provider) : MapThroughFullWindow(item, provider);

        Assert.AreEqual(kind ?? "InstantResult", row.ResultKind);
        Assert.AreEqual(kind == "Directory", TypeTab("Type_Folder")(row));
        Assert.IsFalse(TypeTab("Type_File")(row));
        Assert.IsFalse(TypeTab("Type_Doc")(row));
    }

    [TestMethod]
    [DoNotParallelize]
    [DataRow("4", "Copy", "4")]
    [DataRow("Search with Google: notes.txt", "Execute", "https://www.google.com/search?q=notes.txt")]
    public void NonFileInstantRow_IsUnderNoFileTab(string title, string actionType, string argument)
    {
        var row = MapThroughFullWindow(new InstantResultItem { Title = title, ActionType = actionType, ActionArgument = argument }, new FakeComponent());

        Assert.IsFalse(TypeTab("Type_File")(row));
        Assert.IsFalse(TypeTab("Type_Doc")(row));
    }

    [TestMethod]
    public void SanitizeSingleLine_NullOrEmpty_ReturnsEmpty()
    {
        Assert.AreEqual(string.Empty, PluginSearchResultMapper.SanitizeSingleLine(null));
        Assert.AreEqual(string.Empty, PluginSearchResultMapper.SanitizeSingleLine(string.Empty));
    }

    [TestMethod]
    public void SanitizeSingleLine_ReplacesNewlinesWithSpaces()
    {
        var input = "Line1\r\nLine2\nLine3\rLine4";
        var result = PluginSearchResultMapper.SanitizeSingleLine(input);

        Assert.AreEqual("Line1 Line2 Line3 Line4", result);
    }

    [TestMethod]
    public void SanitizeSingleLine_NoNewlines_ReturnsOriginal()
    {
        var input = "Single Line Text";
        var result = PluginSearchResultMapper.SanitizeSingleLine(input);

        Assert.AreEqual("Single Line Text", result);
    }
}
