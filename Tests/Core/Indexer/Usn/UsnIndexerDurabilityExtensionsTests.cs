using Lertaro.Core.Indexer.Usn;
using Lertaro.Core.IndexV2;
using Lertaro.Core.IndexV2.Delta;
using Lertaro.Core.IndexV2.Persistence;
using Lertaro.Core.Tests.IndexV2;

namespace Lertaro.Core.Tests.Indexer.Usn;

// The two things this guards, both of which are invisible from the outside when wrong: a watermark that
// advances past changes nothing applied (permanently un-replayable), and a delta that never reaches the
// cache file at all (so every restart replays the whole session, bounded by the volume's journal window).
[TestClass]
public sealed class UsnIndexerDurabilityExtensionsTests
{
    [TestMethod]
    [DataRow(false, "NTFS")]
    [DataRow(true, "NTFS")]
    [DataRow(false, "ReFS")]
    [DataRow(true, "ReFS")]
    public void FailedJournalSave_LaterWriteCannotStampPastLostChanges(bool catchUpSave, string fileSystemType)
    {
        using var tempDir = new TempDirectory();
        using var fixture = LiveIndexFixture.Build("C", new[] { LiveIndexFixture.Root() });
        var indexer = Loaded(fixture, fileSystemType);
        AddChurn(fixture.Index, UsnIndexerDurabilityExtensions.IdleCompactPendingThreshold);
        indexer.AdvanceJournalWatermark("C", JournalId, 4242);
        Assert.AreEqual(1, indexer.CompactIdleDeltas(tempDir.Path, null));
        AddChurn(fixture.Index, UsnIndexerDurabilityExtensions.IdleCompactPendingThreshold, first: 100_000);
        indexer.AdvanceJournalWatermark("C", JournalId, 9999);
        var recoveryRequests = new List<string>();
        File.SetAttributes(CachePath(tempDir.Path), FileAttributes.ReadOnly);
        try
        {
            if (catchUpSave)
                Assert.Throws<Exception>(() => indexer.SaveDrivesToCache(tempDir.Path, new() { ("C", JournalId, 9999) }, recoveryRequests.Add));
            else
                Assert.AreEqual(0, indexer.CompactIdleDeltas(tempDir.Path, recoveryRequests.Add));
        }
        finally { File.SetAttributes(CachePath(tempDir.Path), FileAttributes.Normal); }

        AddChurn(fixture.Index, UsnIndexerDurabilityExtensions.IdleCompactPendingThreshold, first: 200_000);
        indexer.AdvanceJournalWatermark("C", JournalId, 12000);
        indexer.SaveDrivesToCache(tempDir.Path, new() { ("C", JournalId, 12000) });

        var header = SnapshotFormat.TryReadHeaderFromFile(CachePath(tempDir.Path));
        Assert.IsNotNull(header);
        Assert.AreEqual(4242L, header.NextUsn, "The later write must leave the lost journal records replayable.");
        Assert.IsTrue(indexer.IsJournalWatermarkPinned("C"));
        Assert.AreEqual(4242L, indexer._driveMetadata["C"].NextUsn);
        CollectionAssert.AreEqual(new[] { "C" }, recoveryRequests);
        indexer._recordIndexes.Clear();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void FailedJournalSave_DuringStartup_DefersRecoveryUntilInitializationCompletes(bool catchUpSave)
    {
        using var tempDir = new TempDirectory();
        using var fixture = LiveIndexFixture.Build("C", new[] { LiveIndexFixture.Root() });
        var indexer = Loaded(fixture, "NTFS");
        AddChurn(fixture.Index, UsnIndexerDurabilityExtensions.IdleCompactPendingThreshold);
        Assert.AreEqual(1, indexer.CompactIdleDeltas(tempDir.Path, null));
        AddChurn(fixture.Index, UsnIndexerDurabilityExtensions.IdleCompactPendingThreshold, first: 100_000);
        var starting = true;
        var requests = new List<string>();
        var initializer = new SearchEngineInitializer(indexer, tempDir.Path, drive =>
        {
            Assert.IsFalse(starting);
            requests.Add(drive);
        });
        File.SetAttributes(CachePath(tempDir.Path), FileAttributes.ReadOnly);
        try
        {
            if (catchUpSave)
                Assert.Throws<Exception>(() => indexer.SaveDrivesToCache(tempDir.Path, new() { ("C", JournalId, 9999) }, initializer.RequestRebuild));
            else
                Assert.AreEqual(0, indexer.CompactIdleDeltas(tempDir.Path, initializer.RequestRebuild));
        }
        finally { File.SetAttributes(CachePath(tempDir.Path), FileAttributes.Normal); }
        Assert.IsEmpty(requests);
        indexer._recordIndexes.Clear();
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        initializer.Run(true, cts, rebuilding => starting = rebuilding, new MachineSettings());
        CollectionAssert.AreEqual(new[] { "C" }, requests);
    }

    private const ulong JournalId = 7;
    private const long StartUsn = 100;

    [TestMethod]
    public void AdvanceJournalWatermark_SameJournal_RecordsThePositionToStampWith()
    {
        var indexer = new UsnIndexer();
        indexer._driveMetadata["C"] = Metadata("NTFS");

        indexer.AdvanceJournalWatermark("C", JournalId, 500);

        Assert.AreEqual(500L, indexer._driveMetadata["C"].NextUsn);
        Assert.IsFalse(indexer.IsJournalWatermarkPinned("C"));
    }

    [TestMethod]
    public void AdvanceJournalWatermark_JournalRecreatedMidSession_PinsInsteadOfMoving()
    {
        var indexer = new UsnIndexer();
        indexer._driveMetadata["C"] = Metadata("NTFS");

        indexer.AdvanceJournalWatermark("C", JournalId + 1, 500);

        Assert.AreEqual(StartUsn, indexer._driveMetadata["C"].NextUsn);
        Assert.IsTrue(indexer.IsJournalWatermarkPinned("C"));
    }

    // The pin is what keeps a dropped batch replayable, so it has to outlast every later batch, which all
    // arrive with the SAME journal id the metadata already holds.
    [TestMethod]
    public void AdvanceJournalWatermark_AfterPinning_IgnoresLaterBatches()
    {
        var indexer = new UsnIndexer();
        indexer._driveMetadata["C"] = Metadata("NTFS");
        indexer.PinJournalWatermark("C");

        indexer.AdvanceJournalWatermark("C", JournalId, 500);

        Assert.AreEqual(StartUsn, indexer._driveMetadata["C"].NextUsn);
    }

    // A rebuild or cold-start catch-up installs a fresh metadata over a consistent index/watermark pair,
    // which clears the pin by itself -- no per-drive bookkeeping to forget to reset.
    [TestMethod]
    public void PinJournalWatermark_IsNotInheritedByTheNextMetadataInstance()
    {
        var indexer = new UsnIndexer();
        indexer.PinJournalWatermark("C");
        indexer._driveMetadata["C"] = Metadata("NTFS");

        indexer.AdvanceJournalWatermark("C", JournalId, 500);

        Assert.AreEqual(500L, indexer._driveMetadata["C"].NextUsn);
    }

    [TestMethod]
    public void AdvanceJournalWatermark_DriveNoLongerLoaded_IsIgnored()
    {
        var indexer = new UsnIndexer();

        indexer.AdvanceJournalWatermark("C", JournalId, 500);

        Assert.IsFalse(indexer.IsJournalWatermarkPinned("C"));
    }

    [TestMethod]
    public void CompactIdleDeltas_BelowThreshold_WritesNoCacheFile()
    {
        using var tempDir = new TempDirectory();
        using var fixture = LiveIndexFixture.Build("C", new[] { LiveIndexFixture.Root() });
        var indexer = Loaded(fixture, "NTFS");

        fixture.Index.Mutate((_, delta) => DeltaLinkOps.AddLink(delta, 2, 1, "one.txt", FileRecordFlags.None));

        Assert.AreEqual(0, indexer.CompactIdleDeltas(tempDir.Path, null));
        Assert.IsFalse(File.Exists(CachePath(tempDir.Path)));
    }

    [TestMethod]
    public void CompactIdleDeltas_AboveThreshold_FoldsTheDeltaAndStampsTheLiveWatermark()
    {
        using var tempDir = new TempDirectory();
        using var fixture = LiveIndexFixture.Build("C", new[] { LiveIndexFixture.Root() });
        var indexer = Loaded(fixture, "NTFS");
        AddChurn(fixture.Index, UsnIndexerDurabilityExtensions.IdleCompactPendingThreshold);
        indexer.AdvanceJournalWatermark("C", JournalId, 4242);

        Assert.AreEqual(1, indexer.CompactIdleDeltas(tempDir.Path, null));

        var header = SnapshotFormat.TryReadHeaderFromFile(CachePath(tempDir.Path));
        Assert.IsNotNull(header);
        Assert.AreEqual(4242L, header.NextUsn);
        Assert.AreEqual(JournalId, header.JournalId);
        // Root + the whole folded delta: the rows really made it into the file, not just the stamp.
        Assert.AreEqual(1 + UsnIndexerDurabilityExtensions.IdleCompactPendingThreshold, header.RowCount);
    }

    // The threshold is self-closing rather than timed: Compact swaps in an empty DeltaOverlay, so the same
    // idle tick can't immediately pay for another full rewrite.
    [TestMethod]
    public void CompactIdleDeltas_RunAgainRightAfter_WritesNothing()
    {
        using var tempDir = new TempDirectory();
        using var fixture = LiveIndexFixture.Build("C", new[] { LiveIndexFixture.Root() });
        var indexer = Loaded(fixture, "NTFS");
        AddChurn(fixture.Index, UsnIndexerDurabilityExtensions.IdleCompactPendingThreshold);

        Assert.AreEqual(1, indexer.CompactIdleDeltas(tempDir.Path, null));
        Assert.AreEqual(0, indexer.CompactIdleDeltas(tempDir.Path, null));
    }

    // A FAT32/exFAT drive no longer persists on every watcher change (#298); this threshold is now its
    // only in-session persist, so it must not be skipped.
    [TestMethod]
    public void CompactIdleDeltas_NonJournalFileSystem_AboveThreshold_IsWritten()
    {
        using var tempDir = new TempDirectory();
        using var fixture = LiveIndexFixture.Build("C", new[] { LiveIndexFixture.Root() });
        var indexer = Loaded(fixture, "exFAT");
        AddChurn(fixture.Index, UsnIndexerDurabilityExtensions.IdleCompactPendingThreshold);

        Assert.AreEqual(1, indexer.CompactIdleDeltas(tempDir.Path, null));
        Assert.IsTrue(File.Exists(CachePath(tempDir.Path)));
    }

    // Mid-rebuild, the rebuild's own write owns the cache path and this LiveIndex is about to be replaced.
    [TestMethod]
    public void CompactIdleDeltas_NonJournalFileSystemWhileRebuilding_IsSkipped()
    {
        using var tempDir = new TempDirectory();
        using var fixture = LiveIndexFixture.Build("C", new[] { LiveIndexFixture.Root() });
        var indexer = Loaded(fixture, "exFAT");
        indexer.Status.Drives.Add(new UsnIndexer.DriveIndexStatus { Drive = "C", State = "indexing" });
        AddChurn(fixture.Index, UsnIndexerDurabilityExtensions.IdleCompactPendingThreshold);

        Assert.AreEqual(0, indexer.CompactIdleDeltas(tempDir.Path, null));
        Assert.IsFalse(File.Exists(CachePath(tempDir.Path)));
    }

    // This runs on SearchEngine's idle Timer, where an escaping exception ends the process. A LiveIndex a
    // rebuild disposed must be skipped, not read.
    [TestMethod]
    [DataRow("NTFS")]
    [DataRow("exFAT")]
    public void CompactIdleDeltas_LiveIndexDisposed_SkipsItWithoutThrowing(string fileSystemType)
    {
        using var tempDir = new TempDirectory();
        var fixture = LiveIndexFixture.Build("C", new[] { LiveIndexFixture.Root() });
        var indexer = Loaded(fixture, fileSystemType);
        fixture.Index.Dispose();

        Assert.AreEqual(0, indexer.CompactIdleDeltas(tempDir.Path, null));
        Assert.IsFalse(File.Exists(CachePath(tempDir.Path)));
        try { fixture.Dispose(); } catch { }
    }

    // A write that fails and cannot even reopen the snapshot on disk leaves the LiveIndex unusable, and the
    // FAT32/exFAT drive serving nothing: it owes a re-walk, which starts from no baseline. Staged by putting a
    // directory where the cache file was, so the write cannot replace it and the reopen cannot open it.
    [TestMethod]
    public void CompactIdleDeltas_FolderDriveLeftUnusable_AsksForARewalkFromNoBaseline()
    {
        using var tempDir = new TempDirectory();
        var fixture = LiveIndexFixture.Build("C", new[] { LiveIndexFixture.Root() });
        var indexer = Loaded(fixture, "exFAT");
        var requested = new List<string>();

        LeaveUnusable(tempDir.Path, fixture.Index, () => indexer.CompactIdleDeltas(tempDir.Path, requested.Add));

        CollectionAssert.AreEqual(new[] { "C" }, requested);
        Assert.IsNull(indexer.GetWalkBaseline("C"));
        indexer._recordIndexes.Clear();
        try { fixture.Dispose(); } catch { }
    }

    // Two idle passes can both have selected a drive: the second selects it while the first is still busy
    // compacting another drive. Then the pass whose reopen failed and the pass that finds the index it left
    // unusable both fail on it, and only the first owes the re-walk. Pass A is parked on D's Compact by a
    // reader holding D's index, after it selected [D, C]; pass B (D now rebuilding, so skipped) leaves C
    // unusable; then pass A reaches C.
    [TestMethod]
    public void CompactIdleDeltas_TwoPassesSelectedTheSameDrive_OneUnusableIndexAsksForOneRewalk()
    {
        using var tempDir = new TempDirectory();
        var c = LiveIndexFixture.Build("C", new[] { LiveIndexFixture.Root() });
        using var d = LiveIndexFixture.Build("D", new[] { LiveIndexFixture.Root() });
        var indexer = new UsnIndexer();
        var requests = new List<string>();
        void Request(string drive) { lock (requests) requests.Add(drive); }
        using var release = new ManualResetEventSlim();
        using var holding = new ManualResetEventSlim();
        Thread? holder = null, passA = null;
        try
        {
            // Inserted D first so a pass compacts D before C.
            indexer._recordIndexes["D"] = d.Index;
            indexer._driveMetadata["D"] = Metadata("exFAT");
            indexer._recordIndexes["C"] = c.Index;
            indexer._driveMetadata["C"] = Metadata("exFAT");
            indexer.Status.Drives.Add(new UsnIndexer.DriveIndexStatus { Drive = "D", State = "indexing" });
            LeaveUnusableOnNextWrite(tempDir.Path, c.Index, () => indexer.CompactIdleDeltas(tempDir.Path, null));
            indexer.Status.Drives.Clear();
            AddChurn(d.Index, UsnIndexerDurabilityExtensions.IdleCompactPendingThreshold);

            holder = new Thread(() => d.Index.Read((_, _) => { holding.Set(); release.Wait(); return 0; })) { IsBackground = true };
            holder.Start();
            Assert.IsTrue(holding.Wait(TimeSpan.FromSeconds(30)));
            passA = new Thread(() => indexer.CompactIdleDeltas(tempDir.Path, Request)) { IsBackground = true };
            passA.Start();
            Assert.IsTrue(SpinWait.SpinUntil(() => (passA.ThreadState & ThreadState.WaitSleepJoin) != 0, TimeSpan.FromSeconds(30)),
                "precondition: pass A is parked on D's Compact");

            indexer.Status.Drives.Add(new UsnIndexer.DriveIndexStatus { Drive = "D", State = "indexing" });
            indexer.CompactIdleDeltas(tempDir.Path, Request);
            release.Set();
            Assert.IsTrue(passA.Join(TimeSpan.FromSeconds(30)));

            CollectionAssert.AreEqual(new[] { "C" }, requests);
        }
        finally
        {
            release.Set();
            holder?.Join(TimeSpan.FromSeconds(5));
            passA?.Join(TimeSpan.FromSeconds(5));
            indexer._recordIndexes.Clear();
            try { c.Dispose(); } catch { }
        }
    }

    // A journal drive with no usable snapshot requests recovery; restore falls back to a full rebuild.
    [TestMethod]
    public void CompactIdleDeltas_JournalDriveLeftUnusable_PinsAndRequestsRecovery()
    {
        using var tempDir = new TempDirectory();
        var fixture = LiveIndexFixture.Build("C", new[] { LiveIndexFixture.Root() });
        var indexer = Loaded(fixture, "NTFS");
        var requested = new List<string>();

        LeaveUnusable(tempDir.Path, fixture.Index, () => indexer.CompactIdleDeltas(tempDir.Path, requested.Add));

        CollectionAssert.AreEqual(new[] { "C" }, requested);
        Assert.IsTrue(indexer.IsJournalWatermarkPinned("C"));
        indexer._recordIndexes.Clear();
        try { fixture.Dispose(); } catch { }
    }

    // A write that fails while the snapshot on disk reopens leaves the index serving. Re-walking would not be
    // safe: the walk's own hand-in drops the index before writing its file, so a write failure that persists
    // (here, a read-only cache file) would leave the drive with no index at all. A journal drive instead
    // requests restore/catch-up from the pinned snapshot position.
    [TestMethod]
    [DataRow("exFAT")]
    [DataRow("NTFS")]
    public void CompactIdleDeltas_WriteFailsButTheSnapshotReopens_KeepsServingIt(string fileSystemType)
    {
        using var tempDir = new TempDirectory();
        using var fixture = LiveIndexFixture.Build("C", new[] { LiveIndexFixture.Root() });
        var indexer = Loaded(fixture, fileSystemType);
        var requested = new List<string>();
        AddChurn(fixture.Index, UsnIndexerDurabilityExtensions.IdleCompactPendingThreshold);
        Assert.AreEqual(1, indexer.CompactIdleDeltas(tempDir.Path, requested.Add), "precondition: the first write lands");
        AddChurn(fixture.Index, UsnIndexerDurabilityExtensions.IdleCompactPendingThreshold, first: 100_000);
        File.SetAttributes(CachePath(tempDir.Path), FileAttributes.ReadOnly);
        try
        {
            Assert.AreEqual(0, indexer.CompactIdleDeltas(tempDir.Path, requested.Add));
        }
        finally
        {
            File.SetAttributes(CachePath(tempDir.Path), FileAttributes.Normal);
        }

        Assert.AreEqual(fileSystemType == "NTFS" ? 1 : 0, requested.Count);
        Assert.AreEqual(0, fixture.Index.PendingChangeCount, "serving the reopened snapshot");
        Assert.IsNotNull(indexer.GetWalkBaseline("C"));
        indexer._recordIndexes.Clear();
    }

    // The idle Timer keeps running while a startup does, when the engine refuses every rebuild request (see
    // SearchEngineDriveMaintenance.TryBeginRebuild): for instance a second InitializeOrLoadIndex (a client's
    // rebuild) while the previous index still holds enough pending changes, or the moment after a drive's
    // hand-over and before the startup completes. Handed the startup's RequestRebuild, as SearchEngine does,
    // the re-walk waits for the startup to finish instead of being dropped.
    [TestMethod]
    public void CompactIdleDeltas_FolderDriveLeftUnusableDuringStartup_ReWalkIsFlushedAfterIt()
    {
        using var tempDir = new TempDirectory();
        var fixture = LiveIndexFixture.Build("C", new[] { LiveIndexFixture.Root() });
        var indexer = Loaded(fixture, "exFAT");
        var starting = true;
        var accepted = new List<string>();
        var initializer = new SearchEngineInitializer(indexer, tempDir.Path, d => { if (!starting) accepted.Add(d); });

        LeaveUnusable(tempDir.Path, fixture.Index, () => indexer.CompactIdleDeltas(tempDir.Path, initializer.RequestRebuild));
        indexer._recordIndexes.Clear();
        try { fixture.Dispose(); } catch { }
        using (var cts = new CancellationTokenSource())
        {
            cts.Cancel();
            initializer.Run(forceRebuild: true, cts, isRebuilding => starting = isRebuilding, new MachineSettings());
        }

        CollectionAssert.AreEqual(new[] { "C" }, accepted);
    }

    // The unusable journal index stays registered, watermark pinned, until its catch-up replaces it -- often by
    // a full $MFT rebuild, since the catch-up first tries the same cache file Compact could not reopen. Meanwhile
    // every reader skips it and keeps serving the other drives. Each test asks for C first, so a reader that
    // reads the drives in turn and does not skip C fails before it reaches Q.
    [TestMethod]
    public void JournalDriveLeftUnusable_BrowsingAFolder_SkipsItAndListsTheOtherDrive()
    {
        using var tempDir = new TempDirectory();
        var c = LiveIndexFixture.Build("C", new[] { LiveIndexFixture.Root() });
        using var q = OtherDrive();
        var indexer = LeftUnusableBeside(tempDir.Path, c, q);

        var rows = new List<SearchResult>();
        Assert.IsTrue(indexer.EnumerateDirectory(@"Q:\", recursive: false, null, 100, rows.Add));
        Assert.IsFalse(indexer.EnumerateDirectory(@"C:\", recursive: false, null, 100, rows.Add), "C serves nothing: \"not indexed\", which the index-only listing clients show as empty");

        CollectionAssert.AreEqual(new[] { "docs" }, rows.Select(r => r.Name).ToList());
        indexer._recordIndexes.Clear();
        try { c.Dispose(); } catch { }
    }

    [TestMethod]
    [DataRow(100)]
    [DataRow(int.MaxValue)] // the Full Window's unbounded search
    public void JournalDriveLeftUnusable_Search_SkipsItAndFindsTheOtherDrive(int limit)
    {
        using var tempDir = new TempDirectory();
        var c = LiveIndexFixture.Build("C", new[] { LiveIndexFixture.Root() });
        using var q = OtherDrive();
        var indexer = LeftUnusableBeside(tempDir.Path, c, q);

        var rows = new List<SearchResult>();
        indexer.SearchStreaming("report", limit, row => { lock (rows) rows.Add(row); });

        CollectionAssert.AreEqual(new[] { "report.txt" }, rows.Select(r => r.Name).ToList());
        indexer._recordIndexes.Clear();
        try { c.Dispose(); } catch { }
    }

    // One drive takes the single-drive shortcut, which the bounded search's per-drive catch does not cover.
    [TestMethod]
    [DataRow(100)]
    [DataRow(int.MaxValue)]
    public void JournalDriveLeftUnusable_OnlyDrive_SearchFindsNothingInsteadOfThrowing(int limit)
    {
        using var tempDir = new TempDirectory();
        var c = LiveIndexFixture.Build("C", new[] { LiveIndexFixture.Root() });
        var indexer = Loaded(c, "NTFS");
        LeaveUnusable(tempDir.Path, c.Index, () => indexer.CompactIdleDeltas(tempDir.Path, _ => { }));
        Assert.IsTrue(indexer._recordIndexes.ContainsKey("C"), "precondition: kept registered for its catch-up");

        var rows = new List<SearchResult>();
        indexer.SearchStreaming("churn", limit, rows.Add);

        Assert.AreEqual(0, rows.Count);
        indexer._recordIndexes.Clear();
        try { c.Dispose(); } catch { }
    }

    // A path on the unusable drive is left out, as an unindexed one is, so the client stats it itself.
    [TestMethod]
    public void JournalDriveLeftUnusable_MetadataBatch_LeavesItsPathOutAndAnswersTheOtherDrive()
    {
        using var tempDir = new TempDirectory();
        var c = LiveIndexFixture.Build("C", new[] { LiveIndexFixture.Root() });
        using var q = OtherDrive();
        var indexer = LeftUnusableBeside(tempDir.Path, c, q);

        var metadata = indexer.GetFileMetadataBatch(new[] { @"C:\", @"Q:\docs" });

        CollectionAssert.AreEqual(new[] { @"Q:\docs" }, metadata.Keys.ToList());
        indexer._recordIndexes.Clear();
        try { c.Dispose(); } catch { }
    }

    [TestMethod]
    public void JournalDriveLeftUnusable_RecentFiles_SkipsItAndAnswersTheOtherDrive()
    {
        using var tempDir = new TempDirectory();
        var c = LiveIndexFixture.Build("C", new[] { LiveIndexFixture.Root() });
        using var q = OtherDrive();
        var indexer = LeftUnusableBeside(tempDir.Path, c, q);

        var recent = indexer.GetRecentFiles(new[] { @"C:\", @"Q:\docs\" }, limit: 0, maxAgeMinutes: 0);

        CollectionAssert.AreEqual(new[] { "report.txt" }, recent.Select(r => r.Name).ToList());
        indexer._recordIndexes.Clear();
        try { c.Dispose(); } catch { }
    }

    // The bounded multi-drive path already left the drive out on main, but logged an Error for it on every
    // keystroke. Logger is process-wide, hence [DoNotParallelize] and the hand-back, as in LoggerTests.
    [TestMethod]
    [DoNotParallelize]
    public void JournalDriveLeftUnusable_BoundedSearch_LogsNoErrorForIt()
    {
        using var tempDir = new TempDirectory();
        var c = LiveIndexFixture.Build("C", new[] { LiveIndexFixture.Root() });
        using var q = OtherDrive();
        var indexer = LeftUnusableBeside(tempDir.Path, c, q);
        var logDir = Path.Combine(tempDir.Path, "log");
        Logger.Initialize("test.log", baseDirectory: logDir);
        try
        {
            indexer.SearchStreaming("report", 100, _ => { });
            Assert.IsFalse(Logger.ReadLogLines(Path.Combine(logDir, "logs", "test.log")).Any(line => line.Contains("[SearchCoordinator]", StringComparison.Ordinal)));
        }
        finally
        {
            Logger.Initialize("release.log", baseDirectory: Path.Combine(Path.GetTempPath(), "LertaroLoggerRelease"));
        }
        indexer._recordIndexes.Clear();
        try { c.Dispose(); } catch { }
    }

    private static LiveIndexFixture OtherDrive() => LiveIndexFixture.Build("Q", new[]
    {
        LiveIndexFixture.Root(),
        new FileRecord(2, 1, "docs", FileRecordFlags.Directory),
        new FileRecord(3, 2, "report.txt", FileRecordFlags.None, lastWriteTimeUnixSeconds: 1000),
    });

    // C left unusable by a failed idle save and kept registered for its catch-up, beside a healthy drive Q.
    private static UsnIndexer LeftUnusableBeside(string cacheDir, LiveIndexFixture c, LiveIndexFixture q)
    {
        var indexer = Loaded(c, "NTFS");
        indexer._recordIndexes["Q"] = q.Index;
        indexer._driveMetadata["Q"] = Metadata("NTFS");
        LeaveUnusable(cacheDir, c.Index, () => indexer.CompactIdleDeltas(cacheDir, _ => { }));
        Assert.IsTrue(indexer._recordIndexes.ContainsKey("C"), "precondition: kept registered for its catch-up");
        return indexer;
    }

    private static void LeaveUnusable(string cacheDir, LiveIndex index, Action compact)
    {
        LeaveUnusableOnNextWrite(cacheDir, index, compact);
        compact();
        Assert.ThrowsExactly<ObjectDisposedException>(() => _ = index.PendingChangeCount, "precondition: left unusable");
    }

    // Lands one write of drive C, then puts a directory where its cache file was, so the next write cannot
    // replace it and the reopen cannot open it.
    private static void LeaveUnusableOnNextWrite(string cacheDir, LiveIndex index, Action compact)
    {
        AddChurn(index, UsnIndexerDurabilityExtensions.IdleCompactPendingThreshold);
        compact();
        Assert.IsTrue(File.Exists(CachePath(cacheDir)), "precondition: the first write lands");
        File.Delete(CachePath(cacheDir)); // the LiveIndex's mapping allows the delete
        Directory.CreateDirectory(CachePath(cacheDir));
        AddChurn(index, UsnIndexerDurabilityExtensions.IdleCompactPendingThreshold, first: 100_000);
    }

    private static UsnIndexer.DriveRuntimeMetadata Metadata(string fileSystemType) => new()
    {
        SourceKind = FileRecordSourceKind.LocalMft,
        IdKind = FileRecordIdKind.MftFrn,
        FileSystemType = fileSystemType,
        JournalId = JournalId,
        NextUsn = StartUsn,
    };

    private static UsnIndexer Loaded(LiveIndexFixture fixture, string fileSystemType)
    {
        var indexer = new UsnIndexer();
        indexer._recordIndexes["C"] = fixture.Index;
        indexer._driveMetadata["C"] = Metadata(fileSystemType);
        return indexer;
    }

    private static void AddChurn(LiveIndex index, int count, int first = 0) => index.Mutate((_, delta) =>
    {
        for (var i = first; i < first + count; i++)
            DeltaLinkOps.AddLink(delta, (ulong)(i + 2), 1, $"churn{i}.txt", FileRecordFlags.None);
    });

    private static string CachePath(string cacheDir) => LocalDriveCacheLocator.GetCachePath(cacheDir, "C");

    private sealed class TempDirectory : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("lertaro-tests-").FullName;
        public void Dispose() { try { Directory.Delete(Path, recursive: true); } catch { } }
    }
}
