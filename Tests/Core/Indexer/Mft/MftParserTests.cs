using System.Text;
using Lertaro.Core.Indexer.Mft;

namespace Lertaro.Core.Tests.Indexer.Mft;

[TestClass]
public sealed class MftParserTests
{
    [TestMethod]
    public void ApplyFixup_ReplacesLastTwoBytesOfEachSectorWithUsaEntries()
    {
        const uint bytesPerSector = 512;
        const int recLen = 1024;
        var buf = new byte[recLen];

        const int usaOff = 0x30;
        const int usaCount = 3; // i = 1, 2 -> two sector fixups
        WriteUInt16(buf, 4, usaOff);
        WriteUInt16(buf, 6, usaCount);

        // Fixup entries (what belongs at the end of each sector).
        WriteUInt16(buf, usaOff + 2, 0xAAAA);
        WriteUInt16(buf, usaOff + 4, 0xBBBB);

        // Placeholder USN markers currently sitting in the sector-end slots.
        WriteUInt16(buf, (int)bytesPerSector - 2, 0x1111);
        WriteUInt16(buf, (int)(2 * bytesPerSector) - 2, 0x1111);

        MftParser.ApplyFixup(buf, bytesPerSector, 0, recLen);

        Assert.AreEqual(0xAAAA, ReadUInt16(buf, (int)bytesPerSector - 2));
        Assert.AreEqual(0xBBBB, ReadUInt16(buf, (int)(2 * bytesPerSector) - 2));
    }

    [TestMethod]
    public void CollectNames_DirectoryWithExtensionNames_PreservesHeaderFlagInSharedMetadata()
    {
        var record = BuildFullRecord(out _);
        WriteUInt16(record, 0x16, 3);
        WriteUInt32(record, 128, 0xFFFFFFFF); // Names live in another record.

        var attributes = MftParser.CollectNames(record, 0, record.Length, [], out _, out _, out _, out _, out _);

        Assert.AreEqual(0x21u | (uint)FileAttributes.Directory, attributes);
    }

    [TestMethod]
    public void CollectNames_OnlyNamedData_RequiresACompleteBaseRecord()
    {
        var record = new byte[128];
        WriteUInt16(record, 0x14, 56);
        WriteUInt16(record, 0x16, 1);
        WriteUInt32(record, 56, 0x80);
        WriteUInt32(record, 60, 40);
        record[65] = 1;
        WriteUInt16(record, 66, 24);
        WriteUInt32(record, 96, uint.MaxValue);
        long Allocation()
        {
            MftParser.CollectNames(record, 0, record.Length, [], out _, out _, out _, out var bytes, out _);
            return bytes;
        }

        Assert.AreEqual(0L, Allocation());
        WriteInt64(record, 0x20, 42); // An extension alone cannot prove absence.
        Assert.AreEqual(-1L, Allocation());
        WriteInt64(record, 0x20, 0);
        WriteUInt32(record, 56, 0x20); // Another record may hold the stream.
        Assert.AreEqual(-1L, Allocation());
        WriteUInt32(record, 56, 0); // Malformed attribute chain.
        WriteUInt32(record, 60, 0);
        Assert.AreEqual(-1L, Allocation());
    }

    [TestMethod]
    public void AttributeList_OnlyCompleteEntriesWithoutUnnamedDataProveAbsence()
    {
        var entries = new byte[64];
        WriteUInt32(entries, 0, 0x30);
        WriteUInt16(entries, 4, 32);
        WriteUInt32(entries, 32, 0x80);
        WriteUInt16(entries, 36, 32);
        entries[38] = 1;
        entries[39] = 26;
        Assert.IsTrue(MftParser.ExcludesUnnamedData(entries));
        Assert.IsFalse(MftParser.ExcludesUnnamedData(entries.AsSpan(0, 63)));
        entries[39] = 0;
        Assert.IsFalse(MftParser.ExcludesUnnamedData(entries));
        entries[38] = 0;
        Assert.IsFalse(MftParser.ExcludesUnnamedData(entries));
        Assert.IsFalse(MftParser.ExcludesUnnamedData([]));
    }

    [TestMethod]
    public void CollectNames_ResidentAlternateAndContinuationDataAreDistinct()
    {
        var record = new byte[128];
        WriteUInt16(record, 0x14, 32);
        WriteUInt32(record, 32, 0x80);
        WriteUInt32(record, 36, 80);
        WriteUInt32(record, 48, 3);
        WriteUInt16(record, 52, 24);
        long Allocation()
        {
            MftParser.CollectNames(record, 0, record.Length, [], out _, out _, out _, out var bytes, out _);
            return bytes;
        }

        Assert.AreEqual(0L, Allocation());
        WriteUInt32(record, 48, 57);
        Assert.AreEqual(-1L, Allocation());
        WriteUInt32(record, 48, 3);
        record[41] = 1;
        Assert.AreEqual(-1L, Allocation());
        record[41] = 0;
        record[40] = 1;
        Assert.AreEqual(-1L, Allocation());
        WriteInt64(record, 48, 0);
        WriteUInt16(record, 44, 0x8000);
        WriteUInt32(record, 36, 64);
        Assert.AreEqual(-1L, Allocation());
    }

    [TestMethod]
    [DataRow(0, 16384L)]
    [DataRow(1, 4096L)]
    [DataRow(0x8000, 4096L)]
    public void CollectNames_UsesPhysicalBytesForUnnamedData(int flags, long expected)
    {
        var record = new byte[128];
        const int offset = 32;
        WriteUInt16(record, 0x14, offset);
        WriteUInt32(record, offset, 0x80);
        WriteUInt32(record, offset + 4, 88);
        record[offset + 8] = 1;
        WriteUInt16(record, offset + 32, 72);
        WriteUInt16(record, offset + 12, (ushort)flags);
        WriteInt64(record, offset + 40, 16384);
        WriteInt64(record, offset + 48, 15000);
        WriteInt64(record, offset + 64, 4096);

        MftParser.CollectNames(record, 0, record.Length, [], out _, out _, out _, out var allocated, out _);
        Assert.AreEqual(expected, allocated);
    }

    [TestMethod]
    public void ApplyFixup_EntryPastRecordBounds_StopsWithoutThrowing()
    {
        var buf = new byte[64];
        WriteUInt16(buf, 4, 0x10);
        WriteUInt16(buf, 6, 5); // would require sectors far beyond this tiny buffer

        MftParser.ApplyFixup(buf, 512, 0, buf.Length);
    }

    // $DATA run-list parsing tests are in MftParserDataRunTests.

    [TestMethod]
    public void ParseAttributeListRecordIndexes_ResidentAttributeList_ExtractsTargetAttributeRecordIndexes()
    {
        const int a = 32;
        const int vo = 24;
        var vp = a + vo;
        var entry1Len = 0x18;
        var recLen = vp + entry1Len * 2;
        var buf = new byte[recLen];

        WriteUInt16(buf, 0x14, a);
        WriteUInt32(buf, a, 0x20); // $ATTRIBUTE_LIST
        WriteUInt32(buf, a + 4, (uint)(recLen - a));
        buf[a + 8] = 0; // resident
        WriteUInt32(buf, a + 0x10, (uint)(entry1Len * 2)); // value length
        WriteUInt16(buf, a + 0x14, vo);

        // Entry 1: $DATA (0x80), mftRef = 15
        WriteUInt32(buf, vp, 0x80);
        WriteUInt16(buf, vp + 4, (ushort)entry1Len);
        WriteInt64(buf, vp + 0x10, 15);

        // Entry 2: $DATA (0x80), mftRef = 28
        WriteUInt32(buf, vp + entry1Len, 0x80);
        WriteUInt16(buf, vp + entry1Len + 4, (ushort)entry1Len);
        WriteInt64(buf, vp + entry1Len + 0x10, 28);

        var indexes = MftParser.ParseAttributeListRecordIndexes(buf, 0x80);

        Assert.HasCount(2, indexes);
        Assert.AreEqual(15uL, indexes[0]);
        Assert.AreEqual(28uL, indexes[1]);
    }

    [TestMethod]
    public void ParseAttributeListRecordIndexes_NonResidentAttributeList_ParsesClustersAndExtractsIndexes()
    {
        const int a = 32;
        var buf = new byte[128];
        WriteUInt16(buf, 0x14, a);
        WriteUInt32(buf, a, 0x20); // $ATTRIBUTE_LIST
        WriteUInt32(buf, a + 4, 72);
        buf[a + 8] = 1; // non-resident
        WriteUInt16(buf, a + 0x20, 64); // Run list follows the real-size field.
        WriteInt64(buf, a + 0x30, 0x18); // realSize = 24 bytes

        // Data run at offset 96: len=1 cluster, lcn=10
        buf[96] = 0x11;
        buf[97] = 1; // runLen = 1 cluster
        buf[98] = 10; // LCN delta = +10

        // Attribute list entry buffer (24 bytes): $DATA (0x80), mftRef = 99
        var attrListBuffer = new byte[24];
        WriteUInt32(attrListBuffer, 0, 0x80);
        WriteUInt16(attrListBuffer, 4, 0x18);
        WriteInt64(attrListBuffer, 0x10, 99);

        var readCalled = false;
        var indexes = MftParser.ParseAttributeListRecordIndexes(buf, 0x80, (off, targetBuf, count) =>
        {
            readCalled = true;
            attrListBuffer.CopyTo(targetBuf, 0);
            return true;
        }, 4096);

        Assert.IsTrue(readCalled);
        Assert.HasCount(1, indexes);
        Assert.AreEqual(99uL, indexes[0]);

        WriteInt64(buf, a + 0x30, 4097);
        Assert.IsTrue(MftParser.ReadAttributeList(buf, (_, _, _) => true, 4096).IsEmpty);
        buf[99] = 0x11;
        buf[100] = 1;
        buf[101] = 2;
        var reads = new List<(long offset, int count)>();
        var list = MftParser.ReadAttributeList(buf, (offset, _, count) =>
        {
            reads.Add((offset, count));
            return true;
        }, 4096);
        Assert.AreEqual(4097, list.Length);
        CollectionAssert.AreEqual(new[] { (40960L, 4096), (49152L, 4096) }, reads);
        WriteUInt16(buf, a + 0x20, 24);
        Assert.IsTrue(MftParser.ReadAttributeList(buf, (_, _, _) => true, 4096).IsEmpty);
    }

    [TestMethod]
    public void CollectNames_ReportsOnlyValidAttributeLists()
    {
        const int attributeOffset = 32;
        var buf = new byte[64];
        WriteUInt16(buf, 0x14, attributeOffset);
        WriteUInt32(buf, attributeOffset, 0x20);
        WriteUInt32(buf, attributeOffset + 4, 32);

        MftParser.CollectNames(buf, 0, buf.Length, [], out _, out _, out _, out _, out var present);
        Assert.IsTrue(present);
        WriteUInt32(buf, attributeOffset + 4, 8);
        MftParser.CollectNames(buf, 0, buf.Length, [], out _, out _, out _, out _, out var malformed);
        Assert.IsFalse(malformed);
    }

    [TestMethod]
    public void CollectNames_StandardInfoAndFileNameAndData_PopulatesNamesAndTimestamps()
    {
        var buf = BuildFullRecord(out var expectedName);

        var names = new List<(UInt128 parent, string name, long size)>();
        var stdAttrs = MftParser.CollectNames(buf, 0, buf.Length, names,
            out var creationTimeUtc, out var lastWriteTimeUtc, out var lastAccessTimeUtc, out _, out _);

        Assert.HasCount(1, names);
        Assert.AreEqual((UInt128)777, names[0].parent);
        Assert.AreEqual(expectedName, names[0].name);
        Assert.AreEqual(99999L, names[0].size); // overridden by $DATA's real size, not the stale $FILE_NAME size
        Assert.AreEqual(0x21u, stdAttrs);
        Assert.AreEqual(111L, creationTimeUtc);
        Assert.AreEqual(222L, lastWriteTimeUtc);
        Assert.AreEqual(333L, lastAccessTimeUtc);
    }

    [TestMethod]
    public void CollectNames_DosOnlyShortName_UsesFallback()
    {
        const int a = 32;
        const int vo = 24;
        var vp = a + vo;
        const string name = "abcd";
        var recLen = vp + 0x42 + name.Length * 2;
        var buf = new byte[recLen];

        WriteUInt16(buf, 0x14, a);
        WriteUInt32(buf, a, 0x30); // $FILE_NAME
        WriteUInt32(buf, a + 4, (uint)(recLen - a)); // len covers the rest of the buffer
        buf[a + 8] = 0; // resident
        WriteUInt16(buf, a + 0x14, vo);
        WriteInt64(buf, vp, 1); // parent
        WriteInt64(buf, vp + 0x30, 1); // size
        buf[vp + 0x40] = (byte)name.Length;
        buf[vp + 0x41] = 2; // DOS-only namespace -> fallback as last resort when no Win32 name
        WriteBytes(buf, vp + 0x42, Encoding.Unicode.GetBytes(name));

        var names = new List<(UInt128 parent, string name, long size)>();
        MftParser.CollectNames(buf, 0, buf.Length, names, out _, out _, out _, out _, out _);

        Assert.HasCount(1, names);
        Assert.AreEqual(name, names[0].name);
    }

    private static byte[] BuildFullRecord(out string expectedName)
    {
        expectedName = "doc.txt";

        const int a1 = 32; // $STANDARD_INFORMATION
        const int len1 = 96;
        const int vo1 = 24;
        var vp1 = a1 + vo1;

        const int a2 = a1 + len1; // $FILE_NAME
        const int vo2 = 24;
        var vp2 = a2 + vo2;
        var nameBytes = Encoding.Unicode.GetBytes(expectedName);
        var len2 = (vp2 + 0x42 + nameBytes.Length) - a2;

        var a3 = a2 + len2; // $DATA
        const int len3 = 0x38;

        var recLen = a3 + len3;
        var buf = new byte[recLen];

        WriteUInt16(buf, 0x14, a1);

        // $STANDARD_INFORMATION
        WriteUInt32(buf, a1, 0x10);
        WriteUInt32(buf, a1 + 4, len1);
        buf[a1 + 8] = 0; // resident
        WriteUInt16(buf, a1 + 0x14, vo1);
        WriteInt64(buf, vp1 + 0x00, 111); // creationTimeUtc
        WriteInt64(buf, vp1 + 0x08, 222); // lastWriteTimeUtc
        WriteInt64(buf, vp1 + 0x18, 333); // lastAccessTimeUtc
        WriteUInt32(buf, vp1 + 0x20, 0x21); // stdAttrs

        // $FILE_NAME
        WriteUInt32(buf, a2, 0x30);
        WriteUInt32(buf, a2 + 4, (uint)len2);
        buf[a2 + 8] = 0; // resident
        WriteUInt16(buf, a2 + 0x14, vo2);
        WriteInt64(buf, vp2, 777); // parent
        WriteInt64(buf, vp2 + 0x30, 55555); // stale size, must be overridden by $DATA's size
        buf[vp2 + 0x40] = (byte)(nameBytes.Length / 2);
        buf[vp2 + 0x41] = 1; // Win32 namespace -> included
        WriteBytes(buf, vp2 + 0x42, nameBytes);

        // $DATA (unnamed, non-resident)
        WriteUInt32(buf, a3, 0x80);
        WriteUInt32(buf, a3 + 4, len3);
        buf[a3 + 8] = 1; // non-resident
        buf[a3 + 9] = 0; // unnamed stream
        WriteInt64(buf, a3 + 0x30, 99999); // dataSize

        return buf;
    }

    private static void WriteUInt16(byte[] buf, int offset, int value) =>
        BitConverter.GetBytes((ushort)value).CopyTo(buf, offset);

    private static void WriteUInt32(byte[] buf, int offset, uint value) =>
        BitConverter.GetBytes(value).CopyTo(buf, offset);

    private static void WriteInt64(byte[] buf, int offset, long value) =>
        BitConverter.GetBytes(value).CopyTo(buf, offset);

    private static void WriteBytes(byte[] buf, int offset, byte[] value) =>
        value.CopyTo(buf, offset);

    private static int ReadUInt16(byte[] buf, int offset) =>
        BitConverter.ToUInt16(buf, offset);
}
