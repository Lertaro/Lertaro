using Lertaro.App.Helpers;
using Lertaro.App.ViewModels.Search;
using Lertaro.Core.SearchIndex;

namespace Lertaro.App.Tests.ViewModels.Search;

[TestClass]
public sealed class SearchResultsReconcilerTests
{
    [TestMethod]
    [DataRow(null, 4096L)]
    [DataRow(4096L, 8192L)]
    public void Replace_AllocationOnlyChangeRefreshesTheColumn(long? before, long after)
    {
        static AppSearchResult Row(long? size) => AppSearchResult.FromIndexResult(
            new Core.SearchResult
            {
                Name = "sparse.bin", Path = @"X:\sparse.bin", Drive = "X", AllocatedSize = size,
                Metadata = new(4194304, default, default, default)
            }, "sparse", 0, false, null);
        var rows = new ObservableRangeCollection<AppSearchResult> { Row(before) };

        SearchResultsReconciler.Replace(rows, [Row(after)], rows[0], _ => { });

        Assert.AreEqual(after, rows[0].AllocatedSize);
    }

    [TestMethod]
    public void Replace_RetainedRowRefreshesAsyncActionAndPreviewPolicy()
    {
        var original = Result("flow-preview:entry");
        var updated = Result("flow-preview:entry");
        Func<ValueTask<bool>> execute = () => ValueTask.FromResult(false);
        updated.InstantResultOnExecuteAsync = execute;
        updated.SuppressPreview = true;
        var rows = new ObservableRangeCollection<AppSearchResult> { original };

        SearchResultsReconciler.Replace(rows, [updated], original, _ => { });

        Assert.AreSame(original, rows[0]);
        Assert.AreSame(execute, rows[0].InstantResultOnExecuteAsync);
        Assert.IsFalse(rows[0].CanPreview);
    }

    [TestMethod]
    public void Replace_SelectedRowRemoved_SelectsTheRetainedLiveInstance()
    {
        var retained = Result(@"Z:\a", query: "r");
        var removed = Result(@"Z:\b", query: "r");
        var results = new ObservableRangeCollection<AppSearchResult> { retained, removed };
        var selected = removed;

        SearchResultsReconciler.Replace(results, [Result(@"Z:\a", query: "ra")], removed, row => selected = row);

        Assert.AreSame(retained, selected);
        Assert.Contains(selected, results);
        Assert.AreEqual("ra", retained.SearchQuery);
    }

    [TestMethod]
    public void Replace_UnchangedCollectionWithoutSelection_SelectsAnExistingRow()
    {
        var retained = Result(@"Z:\a");
        var results = new ObservableRangeCollection<AppSearchResult> { retained };
        AppSearchResult? selected = null;
        var changes = 0;
        results.CollectionChanged += (_, _) => changes++;

        SearchResultsReconciler.Replace(results, [Result(@"Z:\a")], null, row => selected = row);

        Assert.AreEqual(0, changes, "No collection event is available to repair selection later.");
        Assert.AreSame(retained, selected);
    }

    [TestMethod]
    public void Replace_LargeUnchangedIdentity_PreservesSelectionAndUpdatesHighlightAndAction()
    {
        var before = Enumerable.Range(0, 600).Select(i => Result($@"Z:\report{i}", query: "r")).ToArray();
        var after = Enumerable.Range(0, 600).Select(i => Result($@"Z:\report{i}", query: "report")).ToArray();
        after[300].InstantResultActionArgument = "new argument";
        var collection = new ObservableRangeCollection<AppSearchResult>();
        collection.ReplaceRange(before);
        var selectionChanged = false;
        SearchResultsReconciler.Replace(collection, after, before[300], _ => selectionChanged = true);
        Assert.IsFalse(selectionChanged);
        Assert.AreSame(before[300], collection[300]);
        Assert.AreEqual("report", collection[300].SearchQuery);
        Assert.AreEqual("new argument", collection[300].InstantResultActionArgument);
    }

    private static AppSearchResult Result(string path, string name = "n", string kind = "File", string query = "") =>
        new() { FullPath = path, Name = name, ResultKind = kind, SearchQuery = query };

    [TestMethod]
    public void Replace_ChangedMetadata_ReplacesTheRowSoCachedDateAndColumnsRefresh()
    {
        var previous = Result(@"Z:\report.txt");
        previous.Metadata = new(1, DateTime.MinValue, new DateTime(2026, 1, 1), DateTime.MinValue);
        _ = previous.DateModified;
        var current = Result(@"Z:\report.txt");
        current.Metadata = new(20, DateTime.MinValue, new DateTime(2026, 11, 10), DateTime.MinValue);
        var collection = new ObservableRangeCollection<AppSearchResult> { previous };
        SearchResultsReconciler.Replace(collection, [current], previous, _ => { });
        Assert.AreSame(current, collection[0]);
        Assert.AreEqual(20L, collection[0].Metadata.Size);
        Assert.AreEqual(new DateTime(2026, 11, 10), collection[0].DateModified);
    }

    [TestMethod]
    public void Replace_UpdatesCollectionToNewResults()
    {
        var results = new ObservableRangeCollection<AppSearchResult> { Result(@"C:\a") };
        AppSearchResult? selected = null;

        SearchResultsReconciler.Replace(results, new[] { Result(@"C:\b") }, null, s => selected = s);

        Assert.HasCount(1, results);
        Assert.AreEqual(@"C:\b", results[0].FullPath);
    }

    [TestMethod]
    public void Replace_CurrentSelectionStillPresentAndSelectable_KeepsSelectionUnchanged()
    {
        var current = Result(@"C:\a");
        var results = new ObservableRangeCollection<AppSearchResult> { current };
        var setSelectionCalled = false;

        // Passing an item that's ItemsEqual to `current` (same FullPath/Name/ResultKind/SearchQuery) so
        // ReconcileTo treats it as unchanged and `results.Contains(current)` still finds the original.
        SearchResultsReconciler.Replace(results, new[] { Result(@"C:\a") }, current, _ => setSelectionCalled = true);

        Assert.IsFalse(setSelectionCalled);
    }

    [TestMethod]
    public void Replace_CurrentSelectionGone_SelectsFirstSelectableResult()
    {
        var current = Result(@"C:\gone");
        var results = new ObservableRangeCollection<AppSearchResult> { current };
        AppSearchResult? selected = null;

        SearchResultsReconciler.Replace(results, new[] { Result(@"C:\new") }, current, s => selected = s);

        Assert.AreEqual(@"C:\new", selected?.FullPath);
    }

    [TestMethod]
    public void Replace_CurrentSelectionNowEmptyResult_SelectsFirstRealResultInstead()
    {
        var results = new ObservableRangeCollection<AppSearchResult>();
        AppSearchResult? selected = null;
        var header = Result("__SECTION_HEADER__", kind: "SectionHeader");
        var real = Result(@"C:\real");

        SearchResultsReconciler.Replace(results, new[] { header, real }, null, s => selected = s);

        Assert.AreSame(real, selected);
    }

    [TestMethod]
    public void Replace_NoSelectableResults_SelectsNull()
    {
        var results = new ObservableRangeCollection<AppSearchResult>();
        var selected = Result(@"C:\placeholder");

        SearchResultsReconciler.Replace(results, new[] { Result("__NO_RESULTS__", kind: "Empty") }, null, s => selected = s);

        Assert.IsNull(selected);
    }

    [TestMethod]
    public void Replace_NoCurrentSelection_SelectsFirstSelectableResult()
    {
        AppSearchResult? selected = null;
        var results = new ObservableRangeCollection<AppSearchResult>();

        SearchResultsReconciler.Replace(results, new[] { Result(@"C:\a"), Result(@"C:\b") }, null, s => selected = s);

        Assert.AreEqual(@"C:\a", selected?.FullPath);
    }

    // The point of excluding SearchQuery from row identity: typing another character changes every row's
    // query, so including it replaced every row instance -- and every realized row re-bound its icon,
    // rebuilt its highlight Runs and restarted its marquee, on the UI thread, per keystroke.

    [TestMethod]
    public void Replace_SameRowUnderANewQuery_KeepsTheExistingInstance()
    {
        var before = Result(@"C:\a", query: "a");
        var results = new ObservableRangeCollection<AppSearchResult> { before };

        SearchResultsReconciler.Replace(results, new[] { Result(@"C:\a", query: "ab") }, null, _ => { });

        Assert.AreSame(before, results[0], "a row that did not change should not be replaced");
    }

    [TestMethod]
    public void Replace_SameRowUnderANewQuery_MovesTheNewQueryOntoTheKeptRow()
    {
        var before = Result(@"C:\a", query: "a");
        var results = new ObservableRangeCollection<AppSearchResult> { before };

        SearchResultsReconciler.Replace(results, new[] { Result(@"C:\a", query: "ab") }, null, _ => { });

        Assert.AreEqual("ab", before.SearchQuery, "the kept row must carry the new query or its highlight freezes");
    }

    [TestMethod]
    public void Replace_SameInstantResultUnderANewQuery_UpdatesExecutionPayload()
    {
        var before = Result("__INSTANT_RESULT__:CustomCommands:Run", name: "Run", kind: "InstantResult", query: "run old");
        before.InstantResultActionArgument = "tool.exe old";
        var results = new ObservableRangeCollection<AppSearchResult> { before };
        var after = Result("__INSTANT_RESULT__:CustomCommands:Run", name: "Run", kind: "InstantResult", query: "run new");
        after.InstantResultActionArgument = "tool.exe new";

        SearchResultsReconciler.Replace(results, new[] { after }, null, _ => { });

        Assert.AreSame(before, results[0]);
        Assert.AreEqual("tool.exe new", before.InstantResultActionArgument,
            "a retained instant-result row must execute the latest provider payload");
    }

    [TestMethod]
    public void Replace_SameRowUnderANewQuery_NotifiesSoHighlightingRepaints()
    {
        var before = Result(@"C:\a", query: "a");
        var results = new ObservableRangeCollection<AppSearchResult> { before };
        var raised = new List<string>();
        before.PropertyChanged += (_, e) =>
        {
            // A null name means "every property changed", which is not what this test is watching for.
            if (e.PropertyName is not null)
                raised.Add(e.PropertyName);
        };

        SearchResultsReconciler.Replace(results, new[] { Result(@"C:\a", query: "ab") }, null, _ => { });

        // Bound (TextHighlighter.HighlightText), so a silent field write would leave the old highlight up.
        Assert.Contains(nameof(AppSearchResult.SearchQuery), raised);
    }

    [TestMethod]
    public void Replace_SameRowUnchangedQuery_DoesNotNotify()
    {
        var before = Result(@"C:\a", query: "a");
        var results = new ObservableRangeCollection<AppSearchResult> { before };
        var raised = 0;
        before.PropertyChanged += (_, _) => raised++;

        SearchResultsReconciler.Replace(results, new[] { Result(@"C:\a", query: "a") }, null, _ => { });

        Assert.AreEqual(0, raised, "an unchanged query must not cost a repaint");
    }

    // The frequent marker is recomputed per search, so it can flip on a row that is otherwise the same row:
    // the kept instance has to take the new value, or the badge never appears on a list being reused.
    [TestMethod]
    public void Replace_SameRowUnderANewSearch_CarriesTheFrequentMarker()
    {
        var before = Result(@"C:\a");
        var results = new ObservableRangeCollection<AppSearchResult> { before };
        var raised = new List<string>();
        before.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is not null)
                raised.Add(e.PropertyName);
        };

        var after = Result(@"C:\a");
        after.IsFrequent = true;

        SearchResultsReconciler.Replace(results, new[] { after }, null, _ => { });

        Assert.AreSame(before, results[0]);
        Assert.IsTrue(results[0].IsFrequent);
        Assert.Contains(nameof(AppSearchResult.IsFrequent), raised);
    }

    [TestMethod]
    public void Replace_StreamRepaint_CopiesTheLatestRankingExplanationOntoRetainedRow()
    {
        var before = Result(@"C:\a", query: "a");
        var results = new ObservableRangeCollection<AppSearchResult> { before };

        var after = Result(@"C:\a", query: "a");
        var page = new RankingPageStamp("session", "page-2", RankingTraceWindow.Quick, 1);
        var explanation = new RankingExplanation(
            new RankingLogSession("session", 1, RankingTraceWindow.Quick, "raw", "raw", 0),
            page,
            default,
            default);
        after.RankingExplanation = explanation;

        SearchResultsReconciler.Replace(results, new[] { after }, before, _ => { });

        Assert.AreSame(before, results[0]);
        Assert.AreSame(explanation, before.RankingExplanation);
    }

    [TestMethod]
    public void Replace_DifferentPath_StillReplacesTheRow()
    {
        // The other direction: retention must be limited to genuinely the same row.
        var before = Result(@"C:\a");
        var results = new ObservableRangeCollection<AppSearchResult> { before };

        SearchResultsReconciler.Replace(results, new[] { Result(@"C:\b") }, null, _ => { });

        Assert.AreNotSame(before, results[0]);
        Assert.AreEqual(@"C:\b", results[0].FullPath);
    }

    [TestMethod]
    public void Replace_KeepsPositionallyStableRowsAndReplacesReorderedOnes()
    {
        // Reconciliation is POSITIONAL: only live[i] == target[i] is retained. A row that moved is a
        // different row at that slot and is replaced, which is the existing, intended behaviour (a
        // re-sort invalidates position). What changed is only that an unmoved row now survives a query
        // change instead of being replaced along with everything else.
        var a = Result(@"C:\a", query: "x");
        var b = Result(@"C:\b", query: "x");
        var results = new ObservableRangeCollection<AppSearchResult> { a, b };

        SearchResultsReconciler.Replace(results, new[] { Result(@"C:\a", query: "xy"), Result(@"C:\b", query: "xy") }, null, _ => { });

        Assert.AreSame(a, results[0], "an unmoved row should survive");
        Assert.AreSame(b, results[1], "an unmoved row should survive");
        Assert.AreEqual("xy", a.SearchQuery);
    }

    [TestMethod]
    public void Replace_ReorderedRows_AreReplacedNotCarriedOver()
    {
        // The other side of the positional rule, so the retention above cannot silently turn into
        // identity-based set matching.
        var a = Result(@"C:\a");
        var b = Result(@"C:\b");
        var results = new ObservableRangeCollection<AppSearchResult> { a, b };

        SearchResultsReconciler.Replace(results, new[] { Result(@"C:\b"), Result(@"C:\a") }, null, _ => { });

        Assert.AreEqual(@"C:\b", results[0].FullPath);
        Assert.AreEqual(@"C:\a", results[1].FullPath);
        Assert.AreNotSame(a, results[0], "a row that moved must not be reported as the row that was there");
    }

    [TestMethod]
    public void SyncMutableDisplayState_SkipsReplacedInstances()
    {
        // A replaced row already carries the new values; copying onto it would be wasted work.
        var live = new List<AppSearchResult> { Result(@"C:\a", query: "old") };
        var target = new List<AppSearchResult> { Result(@"C:\a", query: "new") };

        SearchResultsReconciler.SyncMutableDisplayState(live, target);

        Assert.AreEqual("new", live[0].SearchQuery);
    }
}
