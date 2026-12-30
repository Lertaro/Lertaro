using System.Buffers.Binary;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Lertaro.Core.DriveMonitoring;
using Lertaro.Core.Indexer.Usn;
using Lertaro.Core.IndexV2.Space;
using Lertaro.Core.Tests.IndexV2;

namespace Lertaro.Core.Tests.Indexer.Usn;

[TestClass]
public sealed class UsnMetadataReaderTests
{
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DeviceIoControl(SafeFileHandle handle, uint code, byte[] input, int inputSize,
        byte[] output, int outputSize, out int returned, IntPtr overlapped);

    [TestMethod]
    public void Refresh_ChangedNtfsInternalFileDiscardsStaleAllocationWithoutRetry()
    {
        using var fixture = LiveIndexFixture.Build("C", [
            LiveIndexFixture.Root(),
            new FileRecord(2, 1, "$Extend", FileRecordFlags.Directory),
            new FileRecord(3, 2, "internal", FileRecordFlags.System, 100, allocatedSize: 4096),
        ], fileSystemType: "NTFS");
        Assert.IsTrue(UsnMetadataReader.Refresh(fixture.Index, [3]));
        var file = fixture.Index.ToStore().Records.Single(row => row.Id == 3);
        Assert.AreEqual(-1L, file.AllocatedSize);
        Assert.AreEqual(100L, file.Size);
    }

    [TestMethod]
    [DataRow(5, false)]
    [DataRow(87, false)]
    [DataRow(32, true)]
    [DataRow(1167, true)]
    public void NeedsAllocationRetry_DistinguishesDeniedFromTransientFailure(int error, bool retry)
    {
        var file = new UsnMetadataReader.Metadata(4096, 0, 0, 0, FileRecordFlags.None, -1, error);
        Assert.AreEqual(retry, UsnMetadataReader.NeedsAllocationRetry(file));
        Assert.IsFalse(UsnMetadataReader.NeedsAllocationRetry(file with { AllocatedSize = 0 }));
        Assert.IsFalse(UsnMetadataReader.NeedsAllocationRetry(file with { Flags = FileRecordFlags.Directory }));
    }

    [TestMethod]
    public void Read_SparseWriteAndHolePunch_TrackAllocationAtFixedLogicalLength()
    {
        var path = Path.GetTempFileName();
        try
        {
            if (new DriveInfo(Path.GetPathRoot(path)!).DriveFormat != "NTFS")
                Assert.Inconclusive("NTFS volume required.");
            using var stream = File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);
            var handle = stream.SafeFileHandle;
            Assert.IsTrue(DeviceIoControl(handle, 0x900C4, [], 0, [], 0, out _, IntPtr.Zero)); // FSCTL_SET_SPARSE
            Assert.IsTrue(Win32Api.GetFileInformationByHandleEx(handle, 18, out var info, 24));
            var id = new UInt128(info.FileId.High, info.FileId.Low);
            const int length = 1024 * 1024;
            const int start = 256 * 1024;
            stream.SetLength(length);
            stream.Flush(true);
            Assert.AreEqual(0L, UsnMetadataReader.Read(path, id)!.Value.AllocatedSize);
            stream.Position = start;
            stream.Write(Enumerable.Repeat((byte)42, 4096).ToArray());
            stream.Flush(true);
            var written = UsnMetadataReader.Read(path, id)!.Value;
            Assert.IsGreaterThan(0L, written.AllocatedSize);
            Assert.IsLessThan(written.Size, written.AllocatedSize);

            var range = new byte[16];
            BinaryPrimitives.WriteInt64LittleEndian(range, start);
            BinaryPrimitives.WriteInt64LittleEndian(range.AsSpan(8), start + 65536);
            Assert.IsTrue(DeviceIoControl(handle, 0x980C8, range, 16, [], 0, out _, IntPtr.Zero)); // FSCTL_SET_ZERO_DATA
            stream.Flush(true);
            var punched = UsnMetadataReader.Read(path, id)!.Value;
            Assert.AreEqual((long)length, punched.Size);
            Assert.AreEqual(0L, punched.AllocatedSize);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [TestMethod]
    public void Read_CompressedResidentFile_UsesZeroClustersThenTracksNonresidentData()
    {
        var path = Path.GetTempFileName();
        try
        {
            if (new DriveInfo(Path.GetPathRoot(path)!).DriveFormat != "NTFS")
                Assert.Inconclusive("NTFS volume required.");
            using (var stream = File.Open(path, FileMode.Open, FileAccess.ReadWrite))
            {
                if (!DeviceIoControl(stream.SafeFileHandle, 0x9C040, BitConverter.GetBytes((short)1),
                    2, [], 0, out _, IntPtr.Zero))
                    Assert.Inconclusive("NTFS compression unavailable on this volume.");
                stream.Write("abc"u8);
            }
            using var handle = Win32Api.CreateFileW(path, 0, 7, IntPtr.Zero, Win32Api.OPEN_EXISTING,
                Win32Api.FILE_FLAG_OPEN_REPARSE_POINT, IntPtr.Zero);
            Assert.IsTrue(Win32Api.GetFileInformationByHandleEx(handle, 18, out var info, 24));
            var id = new UInt128(info.FileId.High, info.FileId.Low);
            Assert.AreEqual(0L, UsnMetadataReader.Read(path, id)!.Value.AllocatedSize);
            using (var stream = File.OpenWrite(path))
            {
                stream.Write(Enumerable.Repeat((byte)42, 1024 * 1024).ToArray());
                stream.Flush(flushToDisk: true);
            }
            var compressed = UsnMetadataReader.Read(path, id)!.Value;
            Assert.IsGreaterThan(0L, compressed.AllocatedSize);
            Assert.IsLessThan(compressed.Size, compressed.AllocatedSize);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [TestMethod]
    public void Read_RealFileAndDirectory_VerifiesIdentityAndMetadata()
    {
        var directory = Directory.CreateTempSubdirectory("lertaro-metadata-").FullName;
        var file = Path.Combine(directory, "sample.txt");
        try
        {
            File.WriteAllText(file, "abc");
            foreach (var path in new[] { file, directory })
            {
                using var handle = Win32Api.CreateFileW(path, 0, 7, IntPtr.Zero, Win32Api.OPEN_EXISTING,
                    Win32Api.FILE_FLAG_BACKUP_SEMANTICS | Win32Api.FILE_FLAG_OPEN_REPARSE_POINT, IntPtr.Zero);
                Assert.IsFalse(handle.IsInvalid);
                Assert.IsTrue(Win32Api.GetFileInformationByHandleEx(handle, 18, out var info, 24));
                var id = new UInt128(info.FileId.High, info.FileId.Low);
                if (new DriveInfo(Path.GetPathRoot(path)!).DriveFormat == "NTFS")
                {
                    Assert.IsTrue(Win32Api.GetFileInformationByHandle(handle, out var legacy));
                    Assert.AreEqual((UInt128)(((ulong)legacy.nFileIndexHigh << 32) | legacy.nFileIndexLow), id);
                }
                var result = UsnMetadataReader.Read(path, id);
                Assert.IsNotNull(result);
                Assert.AreEqual(path == file ? 3L : 0L, result.Value.Size);
                Assert.AreEqual(path == directory, result.Value.Flags.HasFlag(FileRecordFlags.Directory));
                if (path == file && new DriveInfo(Path.GetPathRoot(path)!).DriveFormat == "NTFS")
                {
                    Assert.AreEqual(0L, result.Value.AllocatedSize);
                    File.WriteAllBytes(path, System.Security.Cryptography.RandomNumberGenerator.GetBytes(5000));
                    Assert.IsGreaterThanOrEqualTo(5000L, UsnMetadataReader.Read(path, id)!.Value.AllocatedSize);
                }
                Assert.IsNull(UsnMetadataReader.Read(path, id ^ 1));
            }
        }
        finally
        {
            File.Delete(file);
            Directory.Delete(directory);
        }
    }

    [TestMethod]
    public void DecodesNativeTimesSizeAndHiddenSystemAttributes()
    {
        var basic = new byte[40]; var standard = new byte[24];
        for (var i = 0; i < 3; i++)
            BinaryPrimitives.WriteInt64LittleEndian(basic.AsSpan(i * 8), DateTimeOffset.FromUnixTimeSeconds(100 + i).UtcDateTime.ToFileTimeUtc());
        BinaryPrimitives.WriteUInt32LittleEndian(basic.AsSpan(32), 6);
        BinaryPrimitives.WriteInt64LittleEndian(standard.AsSpan(8), 23);
        var value = UsnMetadataReader.Decode(basic, standard);
        Assert.AreEqual(23L, value.Size);
        Assert.AreEqual(100U, value.Created);
        Assert.AreEqual(102U, value.Modified);
        Assert.AreEqual(101U, value.Accessed);
        Assert.AreEqual(FileRecordFlags.Hidden | FileRecordFlags.System, value.Flags);
    }

    [TestMethod]
    public void DirectorySymlinkKeepsReparseFlagAndHasZeroSize()
    {
        var basic = new byte[40]; var standard = new byte[24];
        BinaryPrimitives.WriteUInt32LittleEndian(basic.AsSpan(32), 0x410);
        BinaryPrimitives.WriteInt64LittleEndian(standard.AsSpan(8), 99);
        var value = UsnMetadataReader.Decode(basic, standard);
        Assert.AreEqual(0L, value.Size);
        Assert.AreEqual(FileRecordFlagsHelper.FromAttributes(FileAttributes.Directory | FileAttributes.ReparsePoint), value.Flags);
    }

    [TestMethod]
    public void RejectsTruncationAndNegativeSize()
    {
        Assert.Throws<InvalidDataException>(() => UsnMetadataReader.Decode(new byte[32], new byte[24]));
        var standard = new byte[24]; BinaryPrimitives.WriteInt64LittleEndian(standard.AsSpan(8), -1);
        Assert.Throws<InvalidDataException>(() => UsnMetadataReader.Decode(new byte[40], standard));
    }

    [TestMethod]
    public void ClassifiesTransientOpenFailuresWithoutTreatingThemAsDeletion()
    {
        Assert.IsTrue(UsnMetadataReader.IsUnavailableError(5));
        Assert.IsTrue(UsnMetadataReader.IsUnavailableError(32));
        Assert.IsTrue(UsnMetadataReader.IsUnavailableError(33));
        // A removable drive that spun down: the first open after waking answers 21/1167, and the volume
        // transiently disappears while it is re-enumerated (55). Throwing on these aborted the whole USN
        // batch and froze the monitor, so they must count as "unavailable, keep what we have".
        Assert.IsTrue(UsnMetadataReader.IsUnavailableError(21));
        Assert.IsTrue(UsnMetadataReader.IsUnavailableError(55));
        Assert.IsTrue(UsnMetadataReader.IsUnavailableError(1167));
        Assert.IsFalse(UsnMetadataReader.IsUnavailableError(2));
        Assert.IsTrue(UsnMetadataReader.IsUnavailableError(87));
        Assert.IsFalse(UsnMetadataReader.IsUnavailableError(6));
    }

    [TestMethod]
    [DataRow(true, false)]
    [DataRow(false, false)]
    [DataRow(false, true)]
    public void HardLinkChange_UnsupportedQueryPinsWhenExactNameIsMissing(bool indexed, bool sibling)
    {
        var name = $"lertaro-link-{Guid.NewGuid():N}";
        using var pipe = new NamedPipeServerStream(name, PipeDirection.InOut, 2);
        using var retry = new NamedPipeServerStream(name, PipeDirection.InOut, 2);
        var records = new List<FileRecord>
        {
            LiveIndexFixture.Root(),
            new FileRecord(2, 1, indexed ? name : name + "-removed", FileRecordFlags.None, 100, allocatedSize: 4096),
            new FileRecord(3, 1, "folder", FileRecordFlags.Directory),
            new FileRecord(4, 3, "nested", FileRecordFlags.Directory),
            new FileRecord(5, 3, "known", FileRecordFlags.None, 100, allocatedSize: 4096),
        };
        using var fixture = LiveIndexFixture.Build(@"\\.\pipe", records, fileSystemType: "NTFS");
        var indexer = new UsnIndexer();
        indexer._recordIndexes["C"] = fixture.Index;
        indexer._driveMetadata["C"] = new UsnIndexer.DriveRuntimeMetadata();
        var change = new ParsedUsnRecord
        {
            FileReferenceNumber = 2,
            ParentFileReferenceNumber = 1,
            FileName = name,
            Reason = Win32Api.USN_REASON_HARD_LINK_CHANGE
        };
        var oldLink = change;
        oldLink.FileName = name + "-removed";
        indexer.ApplyReplayBatch("C", indexed || sibling ? [change] : [oldLink, change], 200);
        if (sibling)
        {
            Assert.IsTrue(indexer.IsJournalWatermarkPinned("C"));
            indexer.ApplyReplayBatch("C", [oldLink], 300);
        }
        Assert.AreEqual(!indexed, indexer.IsJournalWatermarkPinned("C"));
        if (indexed)
            Assert.AreEqual(-1L, fixture.Index.ToStore().Records.Single(row => row.Id == 2).AllocatedSize);
        else
        {
            const SpaceEntryFilters disk = SpaceEntryFilters.SizeOnDisk;
            var folder = indexer.GetSpaceEntries(@"\\.\pipe", filters: disk).Single();
            Assert.IsTrue(folder.IsPartial);
            var children = indexer.GetSpaceEntries(out var incomplete, folder.Path, filters: disk);
            Assert.IsTrue(incomplete);
            Assert.IsTrue(children.Single(row => row.IsDirectory).IsPartial);
            var known = children.Single(row => !row.IsDirectory);
            Assert.IsFalse(known.IsPartial);
            Assert.AreEqual(4096L, known.Size);
            var empty = children.Single(row => row.IsDirectory);
            Assert.IsEmpty(indexer.GetSpaceEntries(out incomplete, empty.Path, filters: disk));
            Assert.IsTrue(incomplete);
            Assert.IsEmpty(indexer.GetSpaceEntries(out incomplete, empty.Path));
            Assert.IsFalse(incomplete);
        }
    }

    [TestMethod]
    public void TryRead_UnsupportedFileIdQuery_PreservesUnavailableStatus()
    {
        // A pipe provides a real handle that rejects FileIdInfo with ERROR_INVALID_PARAMETER.
        // This exercises the native failure and catch path without a registry/production override.
        var name = $"lertaro-metadata-{Guid.NewGuid():N}";
        using var pipe = new NamedPipeServerStream(name);
        var result = UsnMetadataReader.TryRead($@"\\.\pipe\{name}", 0);

        Assert.AreEqual(UsnMetadataReader.MetadataReadStatus.Unavailable, result.Status);
        Assert.AreEqual(87, result.ErrorCode);
    }

    [TestMethod]
    public void Refresh_UnsupportedFileIdQuery_KeepsExistingMetadata()
    {
        var name = $"lertaro-metadata-{Guid.NewGuid():N}";
        using var pipe = new NamedPipeServerStream(name);
        using var fixture = LiveIndexFixture.Build(@"\\.\pipe", new[]
        {
            LiveIndexFixture.Root(),
            new FileRecord(2, 1, name, FileRecordFlags.Hidden, 42, 100, 200, 300),
        });

        UsnMetadataReader.Refresh(fixture.Index, new HashSet<UInt128> { 2 });

        var record = fixture.Index.ToStore().Records.Single(r => r.Id == 2);
        Assert.AreEqual(42L, record.Size);
        Assert.AreEqual(100U, record.CreationTimeUnixSeconds);
        Assert.AreEqual(200U, record.LastWriteTimeUnixSeconds);
        Assert.AreEqual(300U, record.LastAccessTimeUnixSeconds);
        Assert.AreEqual(FileRecordFlags.Hidden, record.Flags);
    }

    [TestMethod]
    public void RecognizesAllNtfsRootMetadataAndExtendSubtree()
    {
        Assert.IsTrue(UsnMetadataReader.IsNtfsInternalPath(@"D:\$Mft"));
        Assert.IsTrue(UsnMetadataReader.IsNtfsInternalPath(@"D:\$Bitmap"));
        Assert.IsTrue(UsnMetadataReader.IsNtfsInternalPath(@"D:\$Extend\$Deleted\0001"));
        Assert.IsTrue(UsnMetadataReader.IsNtfsInternalPath(@"D:\$Extend\$RmMetadata\$TxfLog\$Tops\0002"));
        Assert.IsFalse(UsnMetadataReader.IsNtfsInternalPath(@"D:\Users\test\$Extend\$Deleted\file.txt"));
        Assert.IsFalse(UsnMetadataReader.IsNtfsInternalPath(@"D:\Documents\report.txt"));
    }
}
