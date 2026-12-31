using Lertaro.Core.DriveMonitoring;
using Lertaro.Core.Indexer.Usn;
using Lertaro.Core.IndexV2;
using Lertaro.Core.IndexV2.Delta;
using Lertaro.Core.IndexV2.Space;
using Lertaro.Core.Tests.IndexV2;

namespace Lertaro.Core.Tests.Indexer.Usn;

// Replay suppresses per-batch notifications but still refreshes data changes to existing rows.
[TestClass]
public sealed class UsnIndexerReplayTests
{
    [TestMethod]
    [DataRow(Win32Api.USN_REASON_FILE_CREATE)]
    [DataRow(Win32Api.USN_REASON_RENAME_NEW_NAME)]
    public void ApplyReplayBatch_RetriesUnknownAllocationForAlreadyPersistedLink(uint reason)
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "retry.bin");
        if (new DriveInfo(Path.GetPathRoot(path)!).DriveFormat != "NTFS")
            Assert.Inconclusive("NTFS volume required.");
        File.WriteAllText(path, "resident");
        using var handle = Win32Api.CreateFileW(path, 0, 7, IntPtr.Zero,
            Win32Api.OPEN_EXISTING, Win32Api.FILE_FLAG_OPEN_REPARSE_POINT, IntPtr.Zero);
        Assert.IsTrue(Win32Api.GetFileInformationByHandleEx(handle, 18, out var info, 24));
        var id = new UInt128(info.FileId.High, info.FileId.Low);
        using var fixture = LiveIndexFixture.Build(temp.Path, [
            LiveIndexFixture.Root(),
            new FileRecord(id, 1, "retry.bin", FileRecordFlags.None),
        ], fileSystemType: "NTFS");
        var indexer = Loaded(fixture);
        var change = CreateRecord((ulong)id, 1, "retry.bin");
        change.Reason = reason | Win32Api.USN_REASON_CLOSE;
        indexer.ApplyReplayBatch("C", [change], 200);
        Assert.AreEqual(0L, fixture.Index.ToStore().Records.Single(row => row.Id == id).AllocatedSize);
        Assert.IsFalse(indexer.IsJournalWatermarkPinned("C"));
    }

    [TestMethod]
    public void ApplyUsnRecords_DeletedParentResolvesEarlierLinkChangeWithoutPinningJournal()
    {
        using var temp = new TempDirectory();
        using var fixture = LiveIndexFixture.Build(temp.Path, [
            LiveIndexFixture.Root(),
            new FileRecord(2, 1, "retired", FileRecordFlags.Directory),
            new FileRecord(3, 2, "link", FileRecordFlags.None, 4096, allocatedSize: 4096),
        ], fileSystemType: "NTFS");
        var indexer = Loaded(fixture);
        var link = CreateRecord(3, 2, "link");
        link.Reason = Win32Api.USN_REASON_HARD_LINK_CHANGE;
        var removal = CreateRecord(2, 1, "retired");
        removal.Reason = Win32Api.USN_REASON_FILE_DELETE;
        removal.FileAttributes = (uint)FileAttributes.Directory;
        indexer.ApplyUsnRecords("C", [link, removal], UsnApplyOrigin.Replay);
        Assert.IsFalse(indexer.IsJournalWatermarkPinned("C"));
        Assert.HasCount(1, fixture.Index.ToStore().Records);
    }

    [TestMethod]
    public void ApplyUsnRecords_Replay_TransientCheckpointPinDoesNotRewindLiveMonitor()
    {
        using var temp = new TempDirectory();
        using var fixture = LiveIndexFixture.Build(temp.Path, [
            LiveIndexFixture.Root(),
            new FileRecord(2, 1, "failed", FileRecordFlags.None, 4096, allocatedSize: 4096),
        ], fileSystemType: "NTFS");
        var indexer = Loaded(fixture);
        indexer._driveMetadata["C"].JournalId = 42;
        indexer.AdvanceJournalWatermark("C", 42, 100);
        // A link notification can precede its containing directory in the journal.
        var change = CreateRecord(2, 99, "failed");
        change.Reason = Win32Api.USN_REASON_HARD_LINK_CHANGE;
        var oldLink = CreateRecord(2, 1, "failed");
        oldLink.Reason = Win32Api.USN_REASON_HARD_LINK_CHANGE;
        var monitorUsn = indexer.ApplyReplayBatch("C", [oldLink, change], 200);
        Assert.AreEqual(200L, monitorUsn);
        var root = indexer.GetSpaceEntries(null, filters: SpaceEntryFilters.SizeOnDisk).Single();
        Assert.IsTrue(root.IsPartial);
        Assert.AreEqual(0L, root.Size);
        Assert.IsFalse(indexer.GetSpaceEntries(null).Single().IsPartial);
        indexer.SaveDrivesToCache(temp.Path, new() { ("C", 42, monitorUsn) });
        var path = LocalDriveCacheLocator.GetCachePath(temp.Path, "C");
        var header = Core.IndexV2.Persistence.SnapshotFormat.TryReadHeaderFromFile(path);
        Assert.IsNotNull(header);
        Assert.AreEqual(100L, header.NextUsn);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ApplyUsnRecords_LateParentResolvesLinkWithoutClearingOtherPins(bool pinSeparately)
    {
        using var temp = new TempDirectory();
        var folder = Directory.CreateDirectory(Path.Combine(temp.Path, "late"));
        var path = Path.Combine(folder.FullName, "link.bin");
        File.WriteAllBytes(path, new byte[5000]);
        using var handle = Win32Api.CreateFileW(path, 0, 7, IntPtr.Zero,
            Win32Api.OPEN_EXISTING, Win32Api.FILE_FLAG_OPEN_REPARSE_POINT, IntPtr.Zero);
        Assert.IsTrue(Win32Api.GetFileInformationByHandleEx(handle, 18, out var info, 24));
        var id = new UInt128(info.FileId.High, info.FileId.Low);
        using var fixture = LiveIndexFixture.Build(temp.Path, [LiveIndexFixture.Root()], fileSystemType: "NTFS");
        var indexer = Loaded(fixture);
        indexer._driveMetadata["C"].JournalId = 42;
        indexer.AdvanceJournalWatermark("C", 42, 100);
        var link = CreateRecord((ulong)id, 99, "link.bin");
        link.Reason = Win32Api.USN_REASON_HARD_LINK_CHANGE;
        indexer.ApplyReplayBatch("C", [link], 200);
        Assert.IsTrue(indexer.IsJournalWatermarkPinned("C"));
        if (pinSeparately) indexer.PinJournalWatermark("C");

        var parent = CreateRecord(99, 1, "late");
        parent.FileAttributes = (uint)FileAttributes.Directory;
        indexer.ApplyUsnRecords("C", [parent]);
        indexer.AdvanceJournalWatermark("C", 42, 300);

        var root = indexer.GetSpaceEntries(null, filters: SpaceEntryFilters.SizeOnDisk).Single();
        Assert.IsFalse(root.IsPartial);
        Assert.IsGreaterThan(0L, root.Size);
        Assert.AreEqual(pinSeparately, indexer.IsJournalWatermarkPinned("C"));
        Assert.AreEqual(pinSeparately ? 100L : 300L, indexer._driveMetadata["C"].NextUsn);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ApplyUsnRecords_RemovingOneMissingLinkKeepsTheOtherPinnedUntilItsParentIsDeleted(bool sameBatch)
    {
        using var temp = new TempDirectory();
        using var fixture = LiveIndexFixture.Build(temp.Path, [LiveIndexFixture.Root()], fileSystemType: "NTFS");
        var indexer = Loaded(fixture);
        var first = CreateRecord(2, 99, "first");
        var second = CreateRecord(2, 98, "second");
        first.Reason = second.Reason = Win32Api.USN_REASON_HARD_LINK_CHANGE;
        var deleted = first;
        deleted.Reason = Win32Api.USN_REASON_FILE_DELETE;
        indexer.ApplyReplayBatch("C", sameBatch ? [first, second, deleted] : [first, second], 200);
        if (!sameBatch) indexer.ApplyUsnRecords("C", [deleted]);
        Assert.IsTrue(indexer.IsJournalWatermarkPinned("C"));
        Assert.AreEqual("second", indexer._driveMetadata["C"].UnresolvedLinks.Single().FileName);

        var parent = CreateRecord(98, 1, "removed");
        parent.Reason = Win32Api.USN_REASON_FILE_DELETE;
        parent.FileAttributes = (uint)FileAttributes.Directory;
        indexer.ApplyUsnRecords("C", [parent]);
        Assert.IsFalse(indexer.IsJournalWatermarkPinned("C"));
    }

    [TestMethod]
    public void ApplyUsnRecords_Replay_VanishedPathInvalidatesAllocationWithoutPinningJournal()
    {
        using var temp = new TempDirectory();
        using var fixture = LiveIndexFixture.Build(temp.Path, [
            LiveIndexFixture.Root(),
            new FileRecord(2, 1, "unresolved", FileRecordFlags.None, 4096, allocatedSize: 4096),
        ], fileSystemType: "NTFS");
        var indexer = Loaded(fixture);
        var change = CreateRecord(2, 1, "unresolved");
        change.Reason = Win32Api.USN_REASON_DATA_OVERWRITE;
        indexer.ApplyUsnRecords("C", [change], UsnApplyOrigin.Replay);
        var file = fixture.Index.ToStore().Records.Single(row => row.Id == 2);
        Assert.AreEqual(4096L, file.Size);
        Assert.AreEqual(-1L, file.AllocatedSize);
        Assert.IsFalse(indexer.IsJournalWatermarkPinned("C"));
    }

    [TestMethod]
    public void ApplyUsnRecords_Replay_RefreshesAllocationWithoutChangingLogicalLength()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "changed.bin");
        if (new DriveInfo(Path.GetPathRoot(path)!).DriveFormat != "NTFS")
            Assert.Inconclusive("NTFS volume required.");
        File.WriteAllBytes(path, Enumerable.Repeat((byte)42, 5000).ToArray());
        using var handle = Win32Api.CreateFileW(path, 0, 7, IntPtr.Zero,
            Win32Api.OPEN_EXISTING, Win32Api.FILE_FLAG_OPEN_REPARSE_POINT, IntPtr.Zero);
        Assert.IsTrue(Win32Api.GetFileInformationByHandleEx(handle, 18, out var info, 24));
        var id = new UInt128(info.FileId.High, info.FileId.Low);
        var expectedAllocation = UsnMetadataReader.Read(path, id)!.Value.AllocatedSize;
        Assert.IsGreaterThan(0L, expectedAllocation);
        using var fixture = LiveIndexFixture.Build(temp.Path, [
            LiveIndexFixture.Root(),
            new FileRecord(id, 1, "gone.bin", FileRecordFlags.None, 5000, allocatedSize: 0),
            new FileRecord(id, 1, "changed.bin", FileRecordFlags.None, 5000, allocatedSize: 0),
        ], fileSystemType: "NTFS");
        var indexer = Loaded(fixture);
        ParsedUsnRecord Link(string name) => new()
        {
            FileReferenceNumber = id,
            ParentFileReferenceNumber = 1,
            FileName = name,
            Reason = Win32Api.USN_REASON_HARD_LINK_CHANGE
        };
        var change = new ParsedUsnRecord
        {
            FileReferenceNumber = id,
            ParentFileReferenceNumber = 1,
            FileName = "changed.bin",
            Reason = Win32Api.USN_REASON_DATA_OVERWRITE
        };

        indexer.ApplyUsnRecords("C", [change, change], UsnApplyOrigin.Replay);
        var files = fixture.Index.ToStore().Records.Where(row => row.Id == id).ToList();
        Assert.HasCount(2, files);
        foreach (var file in files)
        {
            Assert.AreEqual(5000L, file.Size);
            Assert.AreEqual(expectedAllocation, file.AllocatedSize);
        }

        indexer.ApplyUsnRecords("C", [Link("gone.bin"), Link("changed.bin"), Link("changed.bin")], UsnApplyOrigin.Replay);
        var remaining = fixture.Index.ToStore().Records.Single(row => row.Id == id);
        Assert.AreEqual("changed.bin", remaining.Name);
        Assert.AreEqual(expectedAllocation, remaining.AllocatedSize);
        Assert.IsFalse(indexer.IsJournalWatermarkPinned("C"));
    }

    [TestMethod]
    public void ApplyUsnRecords_Live_NotifiesChangedDirectories()
    {
        using var fixture = LiveIndexFixture.Build("C", new[] { LiveIndexFixture.Root() });
        var indexer = Loaded(fixture);
        var notified = 0;
        indexer.DirectoriesChanged += (_, _) => notified++;

        indexer.ApplyUsnRecords("C", new[] { CreateRecord(2, 1, "one.txt") });

        Assert.AreEqual(1, notified);
    }

    [TestMethod]
    public void ApplyUsnRecords_Replay_LeavesTheNotificationToTheCatchUp()
    {
        using var fixture = LiveIndexFixture.Build("C", new[] { LiveIndexFixture.Root() });
        var indexer = Loaded(fixture);
        var notified = 0;
        indexer.DirectoriesChanged += (_, _) => notified++;

        indexer.ApplyUsnRecords("C", new[] { CreateRecord(2, 1, "one.txt") }, UsnApplyOrigin.Replay);

        Assert.AreEqual(0, notified);
    }

    // The bulk of a post-rebuild replay: records re-describing rows the scan already recorded.
    [TestMethod]
    public void ApplyUsnRecords_Replay_ReDescriptionOfAnIndexedLinkAddsNoRow()
    {
        using var fixture = LiveIndexFixture.Build("C", new[]
        {
            LiveIndexFixture.Root(),
            new FileRecord(2, 1, "Projects", FileRecordFlags.Directory),
            new FileRecord(3, 2, "readme.txt", FileRecordFlags.None),
        });
        var indexer = Loaded(fixture);
        var before = fixture.Index.ToStore().Records.Count;

        var applied = indexer.ApplyUsnRecords("C", new[] { CreateRecord(3, 2, "readme.txt") }, UsnApplyOrigin.Replay);

        Assert.IsTrue(applied);
        Assert.AreEqual(before, fixture.Index.ToStore().Records.Count);
    }

    // The other half: a file created while nothing was reading has no row and no metadata, so skipping
    // its stat would leave it Size 0 / LastWrite 0 until the next rebuild.
    [TestMethod]
    public void ApplyUsnRecords_Replay_NewLinkIsStillIndexed()
    {
        using var fixture = LiveIndexFixture.Build("C", new[] { LiveIndexFixture.Root() });
        var indexer = Loaded(fixture);

        indexer.ApplyUsnRecords("C", new[] { CreateRecord(9, 1, "created-while-unmonitored.txt") }, UsnApplyOrigin.Replay);

        var record = fixture.Index.ToStore().Records.Single(x => x.Id == 9);
        Assert.AreEqual("created-while-unmonitored.txt", record.Name);
    }

    [TestMethod]
    public void AddLink_ReportsWhetherTheLinkWasActuallyNew()
    {
        using var fixture = LiveIndexFixture.Build("C", new[]
        {
            LiveIndexFixture.Root(),
            new FileRecord(2, 1, "one.txt", FileRecordFlags.None),
        });

        fixture.Index.Mutate((_, delta) =>
        {
            Assert.IsFalse(DeltaLinkOps.AddLink(delta, 2, 1, "one.txt", FileRecordFlags.None));
            Assert.IsTrue(DeltaLinkOps.AddLink(delta, 3, 1, "two.txt", FileRecordFlags.None));
        });
    }

    [TestMethod]
    public void ReplayFlag_IsPerDriveAndCaseInsensitive()
    {
        var indexer = new UsnIndexer();

        Assert.IsFalse(indexer.IsReplayInProgress("C"));
        indexer.BeginReplay("c");
        Assert.IsTrue(indexer.IsReplayInProgress("C"));
        Assert.IsFalse(indexer.IsReplayInProgress("D"));
        indexer.EndReplay("C");
        Assert.IsFalse(indexer.IsReplayInProgress("C"));
    }

    // Compact holds the LiveIndex write lock across a full merge and snapshot rewrite; taking it in the
    // middle of a catch-up drain stalls the drain itself. Deferring costs nothing: the same delta is
    // still there for the next tick.
    [TestMethod]
    public void CompactIdleDeltas_DuringReplay_DefersToTheNextTick()
    {
        using var tempDir = new TempDirectory();
        using var fixture = LiveIndexFixture.Build("C", new[] { LiveIndexFixture.Root() });
        var indexer = Loaded(fixture);
        AddChurn(fixture.Index, UsnIndexerDurabilityExtensions.IdleCompactPendingThreshold);

        indexer.BeginReplay("C");
        Assert.AreEqual(0, indexer.CompactIdleDeltas(tempDir.Path, null));
        Assert.IsFalse(File.Exists(LocalDriveCacheLocator.GetCachePath(tempDir.Path, "C")));

        indexer.EndReplay("C");
        Assert.AreEqual(1, indexer.CompactIdleDeltas(tempDir.Path, null));
    }

    private static ParsedUsnRecord CreateRecord(ulong frn, ulong parentFrn, string name) => new()
    {
        FileReferenceNumber = frn,
        ParentFileReferenceNumber = parentFrn,
        FileName = name,
        Reason = Win32Api.USN_REASON_FILE_CREATE,
    };

    private static UsnIndexer Loaded(LiveIndexFixture fixture)
    {
        var indexer = new UsnIndexer();
        indexer._recordIndexes["C"] = fixture.Index;
        indexer._driveMetadata["C"] = new UsnIndexer.DriveRuntimeMetadata
        {
            SourceKind = FileRecordSourceKind.LocalMft,
            IdKind = FileRecordIdKind.MftFrn,
            FileSystemType = "NTFS",
        };
        return indexer;
    }

    private static void AddChurn(LiveIndex index, int count) => index.Mutate((_, delta) =>
    {
        for (var i = 0; i < count; i++)
            DeltaLinkOps.AddLink(delta, (ulong)(i + 2), 1, $"churn{i}.txt", FileRecordFlags.None);
    });

    private sealed class TempDirectory : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("lertaro-tests-").FullName;
        public void Dispose() { try { Directory.Delete(Path, recursive: true); } catch { } }
    }
}
