using Lertaro.Core.Indexer.Usn;
using Lertaro.Core.IndexV2.Persistence;
using Lertaro.Core.IndexV2.Space;
using Lertaro.Core.Tests.IndexV2;

namespace Lertaro.Core.Tests.Indexer.Usn;

[TestClass]
public sealed class UsnIndexerCacheExtensionsTests
{
    [TestMethod]
    public void LoadDrivesFromCache_V14RequiresRebuild_ThenLoadsCurrentSnapshot()
    {
        var drive = Path.GetPathRoot(Environment.SystemDirectory)![0].ToString();
        var cache = Directory.CreateTempSubdirectory("lertaro-rebuild-");
        try
        {
            var path = LocalDriveCacheLocator.GetCachePath(cache.FullName, drive);
            var store = IndexCacheManager.CreateEmptyStore(drive, 1, 200, 7);
            store.IsComplete = true;
            store.Records.Add(new FileRecord(12, 1, "known", FileRecordFlags.None, 123, allocatedSize: 4096));
            SnapshotWriter.Write(store, path);
            var header = SnapshotFormat.TryReadHeaderFromFile(path)!;
            var end = SnapshotFormat.ComputeSectionOffsets(header, out _)[(int)SnapshotSection.AllocatedSizes];
            using (var stream = File.OpenWrite(path))
            {
                stream.Position = sizeof(ulong);
                stream.Write(BitConverter.GetBytes(14));
                stream.SetLength(end);
            }

            using var indexer = new UsnIndexer();
            Assert.IsEmpty(indexer.LoadDrivesFromCache(cache.FullName, [drive]));
            Assert.IsFalse(indexer._recordIndexes.ContainsKey(drive));
            SnapshotWriter.Write(store, path);
            Assert.HasCount(1, indexer.LoadDrivesFromCache(cache.FullName, [drive]));
            var row = indexer._recordIndexes[drive].ToStore().Records.Single(r => r.Id == 12);
            Assert.AreEqual(123L, row.Size);
            Assert.AreEqual(4096L, row.AllocatedSize);
        }
        finally { cache.Delete(true); }
    }

    [TestMethod]
    public void LoadDrivesFromCache_OnDiskTotalsStayPartialUntilSuccessfulReplay()
    {
        var drive = Path.GetPathRoot(Environment.SystemDirectory)![0].ToString();
        var cache = Directory.CreateTempSubdirectory("lertaro-replay-").FullName;
        try
        {
            var store = IndexCacheManager.CreateEmptyStore(drive, 1, 200, 7);
            store.IsComplete = true;
            SnapshotWriter.Write(store, LocalDriveCacheLocator.GetCachePath(cache, drive));
            using var indexer = new UsnIndexer();
            Assert.HasCount(1, indexer.LoadDrivesFromCache(cache, [drive]));
            bool Partial() => indexer.GetSpaceEntries(null, filters: SpaceEntryFilters.SizeOnDisk).Single().IsPartial;

            Assert.IsTrue(Partial());
            Assert.IsFalse(indexer.GetSpaceEntries(null).Single().IsPartial);
            indexer.ApplyReplayBatch(drive, [], -1);
            Assert.IsTrue(Partial());
            indexer.ApplyReplayBatch(drive, [], 200);
            Assert.IsFalse(Partial());
        }
        finally
        {
            Directory.Delete(cache, true);
        }
    }

    [TestMethod]
    public void TryLoadDriveFromCache_ReplacesPinnedRuntime_ReleasesOldIndexAndRestoresPersistedPosition()
    {
        var drive = Path.GetPathRoot(Environment.SystemDirectory)![0].ToString();
        var cacheDir = Directory.CreateTempSubdirectory("lertaro-reload-").FullName;
        using var fixture = LiveIndexFixture.Build(drive, new[] { LiveIndexFixture.Root() });
        var indexer = new UsnIndexer();
        try
        {
            var store = IndexCacheManager.CreateEmptyStore(drive, 1, 4242, 7);
            SnapshotWriter.Write(store, LocalDriveCacheLocator.GetCachePath(cacheDir, drive));
            indexer._recordIndexes[drive] = fixture.Index;
            indexer._driveMetadata[drive] = new UsnIndexer.DriveRuntimeMetadata { JournalId = 7, NextUsn = 9999, JournalWatermarkPinned = true };

            var loaded = indexer.TryLoadDriveFromCache(cacheDir, drive);

            Assert.IsNotNull(loaded);
            Assert.AreEqual(4242L, loaded.Value.NextUsn);
            Assert.IsFalse(indexer.IsJournalWatermarkPinned(drive));
            Assert.ThrowsExactly<ObjectDisposedException>(() => fixture.Index.GetCounts());
        }
        finally
        {
            indexer.Dispose();
            Directory.Delete(cacheDir, recursive: true);
        }
    }

    [TestMethod]
    public void IsDriveIndexComplete_NoMetadataLoadedForDrive_ReturnsFalse() =>
        Assert.IsFalse(new UsnIndexer().IsDriveIndexComplete("C"));

    [TestMethod]
    public void IsDriveIndexComplete_MetadataMarkedComplete_ReturnsTrue()
    {
        var indexer = new UsnIndexer();
        indexer._driveMetadata["C"] = new UsnIndexer.DriveRuntimeMetadata { IsComplete = true };

        Assert.IsTrue(indexer.IsDriveIndexComplete("C"));
    }

    [TestMethod]
    public void IsDriveIndexComplete_MetadataMarkedIncomplete_ReturnsFalse()
    {
        var indexer = new UsnIndexer();
        indexer._driveMetadata["C"] = new UsnIndexer.DriveRuntimeMetadata { IsComplete = false, FileSystemType = "ReFS" };

        Assert.IsFalse(indexer.IsDriveIndexComplete("C"));
    }

    [TestMethod]
    public void IsDriveIndexComplete_OnlyChecksTheNamedDrive()
    {
        var indexer = new UsnIndexer();
        indexer._driveMetadata["C"] = new UsnIndexer.DriveRuntimeMetadata { IsComplete = true };
        indexer._driveMetadata["D"] = new UsnIndexer.DriveRuntimeMetadata { IsComplete = false, FileSystemType = "ReFS" };

        Assert.IsTrue(indexer.IsDriveIndexComplete("C"));
        Assert.IsFalse(indexer.IsDriveIndexComplete("D"));
    }

    // Regression coverage: true NTFS ($MFT, via MftIndexScanner) never produces partial/checkpoint output
    // -- it's always either a fully-finished result or nothing -- so its cache must be treated as always
    // complete regardless of what IsComplete says. This is also what protects an EXISTING NTFS cache
    // written before this field existed (IsComplete defaults to false on anything that never set it) from
    // triggering a needless full $MFT re-scan the first time this check ships.
    [TestMethod]
    public void IsDriveIndexComplete_NtfsMetadataMarkedIncomplete_StillReturnsTrue()
    {
        var indexer = new UsnIndexer();
        indexer._driveMetadata["C"] = new UsnIndexer.DriveRuntimeMetadata { IsComplete = false, FileSystemType = "NTFS" };

        Assert.IsTrue(indexer.IsDriveIndexComplete("C"));
    }

    [TestMethod]
    public void IsDriveIndexComplete_NtfsFileSystemTypeIsCaseInsensitive()
    {
        var indexer = new UsnIndexer();
        indexer._driveMetadata["C"] = new UsnIndexer.DriveRuntimeMetadata { IsComplete = false, FileSystemType = "ntfs" };

        Assert.IsTrue(indexer.IsDriveIndexComplete("C"));
    }
}
