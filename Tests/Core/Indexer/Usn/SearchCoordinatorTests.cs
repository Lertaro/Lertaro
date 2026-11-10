using System.Collections.Concurrent;
using Lertaro.Core.Indexer.Usn;
using Lertaro.Core.IndexV2;
using Lertaro.Core.IndexV2.Persistence;

namespace Lertaro.Core.Tests.Indexer.Usn;

// One drive being unavailable must never stop the others being searched. Reported as "files can't be
// found while a local drive is indexing, even on a drive that isn't the one being indexed" -- which came
// from a single GLOBAL "is the index ready" check in SearchEngine, since removed. This pins the layer
// that decides what actually gets searched: every LiveIndex currently loaded, and nothing else.
[TestClass]
public sealed class SearchCoordinatorTests
{
    [TestMethod]
    [DataRow(10)]
    [DataRow(int.MaxValue)]
    public void RegexTimeout_FailsEntireMultiDriveQuery(int limit)
    {
        using var dir = new TempDirectory();
        using var c = Load(dir, "C", new string('a', 30) + "!");
        using var d = Load(dir, "D", "a");
        var drives = new Dictionary<string, LiveIndex> { ["C"] = c, ["D"] = d };
        var error = Assert.Throws<Exception>(() => SearchCoordinator.SearchStreaming(drives, new object(),
            @"/^(?=(a+)+$)/", limit, _ => { }, CancellationToken.None, null));
        Assert.IsTrue(Core.SearchIndex.SearchRegexTimeoutException.IsTimeout(error));
    }
    [TestMethod]
    public void EveryLoadedDrive_IsSearched()
    {
        using var dir = new TempDirectory();
        using var c = Load(dir, "C", "report.txt");
        using var d = Load(dir, "D", "report.md");
        var drives = new Dictionary<string, LiveIndex> { ["C"] = c, ["D"] = d };

        var hits = Search(drives, "report");

        Assert.HasCount(2, hits);
        CollectionAssert.AreEquivalent(new[] { "report.txt", "report.md" }, hits.Select(h => h.Name).ToList());
    }

    [TestMethod]
    public void ADriveMissingItsIndex_DoesNotSuppressTheOthers()
    {
        // What a rebuild actually looks like from here: for the brief window inside OnDriveCompleted the
        // rebuilt drive has no LiveIndex, and every other drive still has its own. The others must still
        // answer -- that is the whole of the reported bug.
        using var dir = new TempDirectory();
        using var d = Load(dir, "D", "report.md");
        var drives = new Dictionary<string, LiveIndex> { ["D"] = d };

        var hits = Search(drives, "report");

        Assert.HasCount(1, hits);
        Assert.AreEqual("report.md", hits[0].Name);
    }

    [TestMethod]
    public void NoDrivesLoadedAtAll_YieldsNothingRatherThanThrowing()
    {
        // A from-scratch first build really does have nothing to offer, and that has to be a quiet empty
        // result rather than an error.
        var hits = Search(new Dictionary<string, LiveIndex>(), "report");

        Assert.IsEmpty(hits);
    }

    [TestMethod]
    public void ASingleLoadedDrive_IsStillSearched()
    {
        // The coordinator has a separate one-drive path that skips the parallel fan-out.
        using var dir = new TempDirectory();
        using var c = Load(dir, "C", "notes.txt");
        var drives = new Dictionary<string, LiveIndex> { ["C"] = c };

        Assert.HasCount(1, Search(drives, "notes"));
    }

    [TestMethod]
    public void TheLimit_IsSharedByTheWholeFanOut()
    {
        // Two drives with ten matches each and a limit of fifteen: the budget used to be handed to every
        // drive separately, so this streamed twenty rows and the total moved with the number of drives
        // attached rather than staying at what the caller asked for.
        using var dir = new TempDirectory();
        using var c = LoadMany(dir, "C", 10);
        using var d = LoadMany(dir, "D", 10);
        var drives = new Dictionary<string, LiveIndex> { ["C"] = c, ["D"] = d };

        var hits = Search(drives, "report", limit: 15);

        Assert.HasCount(15, hits);
    }

    [TestMethod]
    public void ARequestAlreadySpent_ReachesNoDriveAtAll()
    {
        using var dir = new TempDirectory();
        using var c = LoadMany(dir, "C", 10);
        using var d = LoadMany(dir, "D", 10);
        var drives = new Dictionary<string, LiveIndex> { ["C"] = c, ["D"] = d };

        Assert.HasCount(0, Search(drives, "report", limit: 0));
    }

    [TestMethod]
    public void ASlowClient_DoesNotLockTheOtherDrivesOutOfEmission()
    {
        // onResult used to be called inside one lock shared by the whole fan-out. The production callback
        // writes to a BOUNDED channel, so a client that stops draining parked that write -- and with it
        // every other drive's, for as long as it took.
        //
        // So: the first row of each thread holds the callback open until another thread is inside it too.
        // Under a serialising lock nothing can ever get inside concurrently, both waits expire, and the
        // deepest observed overlap stays at 1. Unbounded limit: that is the streaming path. A bounded one
        // finishes every drive's search before emitting, so a slow client cannot hold a drive up there.
        using var dir = new TempDirectory();
        using var c = LoadMany(dir, "C", 6);
        using var d = LoadMany(dir, "D", 6);
        var drives = new Dictionary<string, LiveIndex> { ["C"] = c, ["D"] = d };

        var inside = 0;
        var maxInside = 0;
        var hits = new List<SearchResult>();
        var gate = new object();
        using var twoInside = new ManualResetEventSlim(false);
        var firstPerThread = new ConcurrentDictionary<int, byte>();

        SearchCoordinator.SearchStreaming(drives, new object(), "report", int.MaxValue, r =>
        {
            var depth = Interlocked.Increment(ref inside);
            lock (gate)
            {
                if (depth > maxInside) maxInside = depth;
                hits.Add(r);
            }

            if (depth >= 2)
                twoInside.Set();
            if (firstPerThread.TryAdd(Environment.CurrentManagedThreadId, 0))
                twoInside.Wait(TimeSpan.FromSeconds(5));

            Interlocked.Decrement(ref inside);
        }, CancellationToken.None, null);

        Assert.HasCount(12, hits);
        Assert.IsTrue(maxInside >= 2, $"no two threads were ever inside onResult at the same time (max depth {maxInside})");
    }

    [TestMethod]
    public void ABoundedLimit_KeepsTheBestRowsAcrossDrives_NotTheFirstToArrive()
    {
        // Reported: "code-atlas" (on D:) missing for "atlas" while names that merely contain a-t-l-a-s
        // scattered (on C:) filled the page. The budget used to go to whichever drive emitted first.
        using var dir = new TempDirectory();
        using var c = LoadNames(dir, "C", Enumerable.Range(0, 10).Select(i => $"AutofillStates{i}").ToArray());
        using var d = LoadNames(dir, "D", "code-atlas");
        var drives = new Dictionary<string, LiveIndex> { ["C"] = c, ["D"] = d };

        var hits = Search(drives, "atlas", limit: 3);

        Assert.HasCount(3, hits);
        Assert.AreEqual("code-atlas", hits[0].Name);
    }

    [TestMethod]
    public void ShortcutFileNameFilter_PreservesCrossDriveShortcutsUnderBoundedLimit()
    {
        using var dir = new TempDirectory();
        using var c = LoadNames(dir, "C", Enumerable.Range(0, 20).Select(i => $"cfwj_{i:00}.cache").ToArray());
        using var d = LoadNames(dir, "D", "cfwj-compare.lnk", "cfwj-clean.lnk", "cfwj-find.url");
        var drives = new Dictionary<string, LiveIndex> { ["C"] = c, ["D"] = d };

        var shortcutHits = new List<SearchResult>();
        SearchCoordinator.SearchStreaming(
            drives,
            new object(),
            "cfwj",
            limit: 5,
            shortcutHits.Add,
            CancellationToken.None,
            directoryFilter: null,
            fileNameFilter: "*.lnk;*.url");

        Assert.HasCount(3, shortcutHits);
        CollectionAssert.AreEquivalent(
            new[] { "cfwj-compare.lnk", "cfwj-clean.lnk", "cfwj-find.url" },
            shortcutHits.Select(h => h.Name).ToList());
    }

    [TestMethod]
    [DataRow(10)]
    [DataRow(int.MaxValue)]
    public void ABrokenDrive_DoesNotTakeTheOtherDrivesRowsWithIt(int limit)
    {
        // A rebuild can dispose an index after the coordinator copies the drive list. Both bounded and
        // unbounded searches must still emit the healthy drive's rows.
        using var dir = new TempDirectory();
        using var c = Load(dir, "C", "report.txt");
        var broken = Load(dir, "D", "report.md");
        var drives = new Dictionary<string, LiveIndex> { ["C"] = c, ["D"] = broken };
        broken.Dispose();

        var hits = Search(drives, "report", limit);

        Assert.HasCount(1, hits);
        Assert.AreEqual("report.txt", hits[0].Name);
    }

    [TestMethod]
    [DataRow(1, 10)]
    [DataRow(1, int.MaxValue)]
    [DataRow(2, 10)]
    [DataRow(2, int.MaxValue)]
    public void SearchStreaming_CallbackCancels_PropagatesCancellation(int driveCount, int limit)
    {
        using var dir = new TempDirectory();
        using var c = Load(dir, "C", "report.txt");
        using var d = Load(dir, "D", "report.md");
        var drives = new Dictionary<string, LiveIndex> { ["C"] = c };
        if (driveCount == 2) drives.Add("D", d);
        using var cancellation = new CancellationTokenSource();

        Assert.Throws<OperationCanceledException>(() => SearchCoordinator.SearchStreaming(
            drives, new object(), "report", limit, _ =>
            {
                cancellation.Cancel();
                cancellation.Token.ThrowIfCancellationRequested();
            }, cancellation.Token, null));
    }

    private static List<SearchResult> Search(Dictionary<string, LiveIndex> drives, string query, int limit = 100)
    {
        var hits = new List<SearchResult>();
        var gate = new object();
        SearchCoordinator.SearchStreaming(drives, new object(), query, limit,
            r => { lock (gate) hits.Add(r); }, CancellationToken.None, null);
        return hits;
    }

    private static LiveIndex Load(TempDirectory dir, string drive, string fileName)
    {
        var path = Path.Combine(dir.Path, $"{drive}.idx");
        SnapshotWriter.Write(BuildStore(drive, fileName), path);
        return new LiveIndex(Snapshot.Open(path));
    }

    private static LiveIndex LoadMany(TempDirectory dir, string drive, int count)
    {
        var path = Path.Combine(dir.Path, $"{drive}many.idx");
        var store = BuildStore(drive, "unused.txt");
        for (var i = 0; i < count; i++)
            store.Records.Add(new FileRecord((ulong)(i + 3), 1, $"report{i}.txt", FileRecordFlags.None));
        SnapshotWriter.Write(store, path);
        return new LiveIndex(Snapshot.Open(path));
    }

    private static LiveIndex LoadNames(TempDirectory dir, string drive, params string[] names)
    {
        var path = Path.Combine(dir.Path, $"{drive}names.idx");
        var store = BuildStore(drive, names[0]);
        for (var i = 1; i < names.Length; i++)
            store.Records.Add(new FileRecord((ulong)(i + 2), 1, names[i], FileRecordFlags.None));
        SnapshotWriter.Write(store, path);
        return new LiveIndex(Snapshot.Open(path));
    }

    private static FileRecordStore BuildStore(string drive, string fileName)
    {
        var store = new FileRecordStore
        {
            SourceKey = drive,
            SourceKind = FileRecordSourceKind.LocalMft,
            IdKind = FileRecordIdKind.MftFrn,
            RootId = 1,
        };
        store.Records.Add(new FileRecord(1, 1, string.Empty, FileRecordFlags.Directory | FileRecordFlags.SourceRoot));
        store.Records.Add(new FileRecord(2, 1, fileName, FileRecordFlags.None));
        return store;
    }

    private sealed class TempDirectory : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("lertaro-tests-").FullName;

        public void Dispose()
        {
            try { Directory.Delete(Path, recursive: true); } catch { }
        }
    }
}
