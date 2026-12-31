using System.Text;

namespace Lertaro.Core.Indexer.Mft;

/// <summary>Low-level NTFS $MFT structure parsing: fixup, $DATA run lists, and attribute walking.</summary>
internal static class MftParser
{
    /// <summary>Applies the update-sequence-array fixup to a raw FILE record in place.</summary>
    internal static void ApplyFixup(byte[] buf, uint bytesPerSector, int recOff, int recLen)
    {
        int usaOff = BitConverter.ToUInt16(buf, recOff + 4);
        int usaCount = BitConverter.ToUInt16(buf, recOff + 6);
        for (var i = 1; i < usaCount; i++)
        {
            var secEnd = recOff + i * (int)bytesPerSector - 2;
            var usaEntry = recOff + usaOff + i * 2;
            if (secEnd + 2 > recOff + recLen || usaEntry + 2 > buf.Length)
                break;
            buf[secEnd] = buf[usaEntry];
            buf[secEnd + 1] = buf[usaEntry + 1];
        }
    }

    /// <summary>Parses the $MFT's own non-resident $DATA run list into (lcn, clusterCount) extents.</summary>
    internal static List<(long lcn, long clusters)> ParseDataRuns(byte[] rec) => MftDataRunParser.ParseDataRuns(rec);

    internal static void ParseDataRunsInto(byte[] rec, List<(long lcn, long clusters)> extents) =>
        MftDataRunParser.ParseDataRunsInto(rec, extents);

    /// <summary>Parses resident and non-resident $ATTRIBUTE_LIST (0x20) entries to find record indexes of extension records holding <paramref name="targetAttrType"/>.</summary>
    internal static List<ulong> ParseAttributeListRecordIndexes(byte[] rec, uint targetAttrType, Func<long, byte[], int, bool>? readAt = null, uint bytesPerCluster = 0)
    {
        var records = new List<ulong>();
        ParseAttributeListEntries(ReadAttributeList(rec, readAt, bytesPerCluster), targetAttrType, records);
        return records;
    }

    internal static ReadOnlySpan<byte> ReadAttributeList(byte[] rec, Func<long, byte[], int, bool>? readAt, uint bytesPerCluster)
    {
        int a = BitConverter.ToUInt16(rec, 0x14);
        while (a + 16 <= rec.Length)
        {
            var type = BitConverter.ToUInt32(rec, a);
            var len = BitConverter.ToUInt32(rec, a + 4);
            if (type == uint.MaxValue || len < 16 || len > rec.Length - a)
                break;
            if (type != 0x20)
            {
                a += (int)len;
                continue;
            }

            if (rec[a + 8] == 0)
            {
                if (len < 24) break;
                var offset = BitConverter.ToUInt16(rec, a + 0x14);
                var length = BitConverter.ToUInt32(rec, a + 0x10);
                if (offset >= 24 && offset <= len && length <= len - offset)
                    return rec.AsSpan(a + offset, (int)length);
                break;
            }
            if (rec[a + 8] != 1 || readAt == null || bytesPerCluster is 0 or > 2 * 1024 * 1024 || len < 0x40
                || BitConverter.ToInt64(rec, a + 0x10) != 0 || BitConverter.ToUInt16(rec, a + 0x20) < 0x40)
                break;
            var size = BitConverter.ToInt64(rec, a + 0x30);
            if (size <= 0 || size > 16 * 1024 * 1024)
                break;
            var extents = new List<(long lcn, long clusters)>();
            ParseDataRunsFromAttribute(rec, a, extents);
            var data = new byte[size];
            var copied = 0;
            foreach (var (lcn, clusters) in extents)
            {
                if (lcn < 0 || clusters <= 0 || clusters > long.MaxValue / bytesPerCluster || lcn > long.MaxValue / bytesPerCluster)
                    return [];
                var count = (int)Math.Min(clusters * bytesPerCluster, size - copied);
                var aligned = (int)(((long)count + bytesPerCluster - 1) / bytesPerCluster * bytesPerCluster);
                var buffer = new byte[aligned];
                if (!readAt(lcn * bytesPerCluster, buffer, aligned))
                    return [];
                buffer.AsSpan(0, count).CopyTo(data.AsSpan(copied));
                copied += count;
                if (copied == size) return data;
            }
            break;
        }
        return [];
    }

    // A named stream or index contributes nothing to the unnamed stream. A truncated
    // attribute list cannot prove that the unnamed stream is absent.
    internal static bool ExcludesUnnamedData(ReadOnlySpan<byte> entries)
    {
        if (entries.IsEmpty) return false;
        while (!entries.IsEmpty)
        {
            if (entries.Length < 26) return false;
            var length = BitConverter.ToUInt16(entries[4..]);
            if (length < 26 || length > entries.Length || (length & 7) != 0
                || (entries[6] != 0 && (entries[7] < 26 || entries[7] + 2 * entries[6] > length)))
                return false;
            if (BitConverter.ToUInt32(entries) == 0x80 && entries[6] == 0)
                return false;
            entries = entries[length..];
        }
        return true;
    }

    internal static void ParseDataRunsFromAttribute(byte[] rec, int attrOffset, List<(long lcn, long clusters)> extents) =>
        MftDataRunParser.ParseDataRunsFromAttribute(rec, attrOffset, extents);

    private static void ParseAttributeListEntries(ReadOnlySpan<byte> buffer, uint targetAttrType, List<ulong> records)
    {
        var p = 0;
        while (p + 0x18 <= buffer.Length)
        {
            var entryType = BitConverter.ToUInt32(buffer.Slice(p, 4));
            var entryLen = BitConverter.ToUInt16(buffer.Slice(p + 0x04, 2));
            if (entryLen < 0x18 || p + entryLen > buffer.Length)
                break;
            if (entryType == targetAttrType)
            {
                var mftRef = BitConverter.ToUInt64(buffer.Slice(p + 0x10, 8));
                var recIdx = mftRef & 0xFFFFFFFFFFFF;
                if (recIdx > 0 && !records.Contains(recIdx))
                    records.Add(recIdx);
            }
            p += entryLen;
        }
    }


    /// <summary>
    /// Walks a FILE record's attributes: collects every resident $FILE_NAME (excluding DOS-only 8.3
    /// short names) as (parentReference, name, realSize) into <paramref name="names"/>, and returns the
    /// $STANDARD_INFORMATION file attributes (hidden/system/etc) plus its Creation/LastWrite/LastAccess
    /// FILETIMEs (shared by every hard-linked name, unlike size which $FILE_NAME tracks per link).
    /// Allocated size covers only unnamed DATA. Unknown is -1, resident data is zero.
    /// </summary>
    internal static uint CollectNames(byte[] buf, int recOff, int recLen, List<(UInt128 parent, string name, long size)> names,
        out long creationTimeUtc, out long lastWriteTimeUtc, out long lastAccessTimeUtc, out long allocatedSize, out bool hasAttributeList)
    {
        hasAttributeList = false;
        allocatedSize = -1;
        uint stdAttrs = 0;
        creationTimeUtc = 0;
        lastWriteTimeUtc = 0;
        lastAccessTimeUtc = 0;
        // $FILE_NAME's own "real size" (read below, per name) is $DATA's real size DUPLICATED into the
        // directory-entry-like $FILE_NAME record for fast listing -- NTFS only refreshes that copy on
        // rename/move/link, so it can sit stale (often 0) for a file that was written once and never
        // touched again. $DATA's own real-size field (read here from the same already-loaded record,
        // no extra I/O) is the one NTFS keeps authoritative, so it wins whenever present.
        long? dataSize = null;
        var sawUnnamedData = false;
        (UInt128 parent, string name, long size)? dosFallbackName = null;
        int a = BitConverter.ToUInt16(buf, recOff + 0x14);
        while (a + 8 <= recLen)
        {
            var type = BitConverter.ToUInt32(buf, recOff + a);
            if (type == 0xFFFFFFFF)
            {
                if (!hasAttributeList && !sawUnnamedData && a >= 0x30 && BitConverter.ToUInt64(buf, recOff + 0x20) == 0)
                    allocatedSize = 0;
                break;
            }
            var len = BitConverter.ToUInt32(buf, recOff + a + 4);
            if (len < 16 || len > recLen - a)
                break;
            if (type == 0x20) hasAttributeList = true;
            var resident = buf[recOff + a + 8] == 0;
            if (type == 0x10 && resident) // $STANDARD_INFORMATION
            {
                var vo = BitConverter.ToUInt16(buf, recOff + a + 0x14);
                if (a + vo + 0x24 <= recLen)
                {
                    creationTimeUtc = BitConverter.ToInt64(buf, recOff + a + vo + 0x00);
                    lastWriteTimeUtc = BitConverter.ToInt64(buf, recOff + a + vo + 0x08);
                    lastAccessTimeUtc = BitConverter.ToInt64(buf, recOff + a + vo + 0x18);
                    stdAttrs = BitConverter.ToUInt32(buf, recOff + a + vo + 0x20);
                }
            }
            else if (type == 0x30 && resident) // $FILE_NAME
            {
                var vo = BitConverter.ToUInt16(buf, recOff + a + 0x14);
                var vp = recOff + a + vo;
                if (vp + 0x42 <= recOff + recLen)
                {
                    var fnAttrs = BitConverter.ToUInt32(buf, vp + 0x38);
                    if ((fnAttrs & (uint)FileAttributes.Directory) != 0)
                        stdAttrs |= (uint)FileAttributes.Directory;

                    var ns = buf[vp + 0x41]; // 0=POSIX 1=Win32 2=DOS 3=Win32&DOS
                    UInt128 parent = (ulong)BitConverter.ToInt64(buf, vp);
                    var size = BitConverter.ToInt64(buf, vp + 0x30); // real (logical) size -- may be stale, see dataSize above
                    int nameLen = buf[vp + 0x40];
                    if (vp + 0x42 + nameLen * 2 <= recOff + recLen)
                    {
                        var parsedName = Encoding.Unicode.GetString(buf, vp + 0x42, nameLen * 2);
                        if (ns != 2)
                        {
                            names.Add((parent, parsedName, size));
                        }
                        else
                        {
                            dosFallbackName ??= (parent, parsedName, size);
                        }
                    }
                }
            }
            else if (type == 0x80 && buf[recOff + a + 0x09] == 0) // $DATA, unnamed stream only (skip alternate data streams)
            {
                sawUnnamedData = true;
                if (resident)
                {
                    // Resident value length IS the file's content length -- no separate size field.
                    if (len >= 0x18)
                    {
                        var offset = BitConverter.ToUInt16(buf, recOff + a + 0x14);
                        var length = BitConverter.ToUInt32(buf, recOff + a + 0x10);
                        if (offset >= 0x18 && offset <= len && length <= len - offset)
                        {
                            dataSize = length;
                            allocatedSize = 0;
                        }
                    }
                }
                else if (len >= 0x38 && BitConverter.ToInt64(buf, recOff + a + 0x10) == 0)
                {
                    // Only the first extent contains stream-wide lengths. Sparse and compressed
                    // headers carry physical bytes after the usual allocated/real/initialized fields.
                    var flags = BitConverter.ToUInt16(buf, recOff + a + 0x0C);
                    var field = (flags & 0x80FF) != 0 ? 0x40 : 0x28;
                    var runs = BitConverter.ToUInt16(buf, recOff + a + 0x20);
                    if (runs >= (field == 0x28 ? 0x40 : 0x48) && runs < len)
                    {
                        var bytes = BitConverter.ToInt64(buf, recOff + a + field);
                        allocatedSize = bytes >= 0 ? bytes : -1;
                    }
                    dataSize = BitConverter.ToInt64(buf, recOff + a + 0x30); // real (logical) size, always current
                }
            }
            a += (int)len;
        }

        if (names.Count == 0 && dosFallbackName.HasValue)
        {
            names.Add(dosFallbackName.Value);
        }

        if (dataSize.HasValue)
        {
            for (var i = 0; i < names.Count; i++)
            {
                var (parent, name, _) = names[i];
                names[i] = (parent, name, dataSize.Value);
            }
        }

        // Extension records inherit the base record's flags even when it has no names.
        // NTFS can store the directory bit only in the FILE header.
        if ((BitConverter.ToUInt16(buf, recOff + 0x16) & 2) != 0)
            stdAttrs |= (uint)FileAttributes.Directory;
        return stdAttrs;
    }

}
