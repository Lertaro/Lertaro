using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Lertaro.Core.Indexer.Usn;

namespace Lertaro.Core.Indexer.Mft;

/// <summary>
/// Builds a drive's index by parsing the raw NTFS $MFT instead of FSCTL_ENUM_USN_DATA. Unlike the
/// USN enumeration (one primary name per record), this reads every $FILE_NAME attribute, so a
/// hard-linked file yields one <see cref="FileRecord"/> per link (one-to-many). File reference
/// numbers are the full 64-bit form (sequence &lt;&lt; 48 | record index) to stay aligned with the
/// USN journal used for incremental updates. Requires a volume handle opened with read access
/// (Administrator).
/// </summary>
internal static class MftIndexScanner
{
    private const int NtfsRootRecordIndex = 5; // $Root; already added by CreateEmptyStore.

    public static UsnDriveIndexResult? ScanDrive(string drive, SafeFileHandle handle, UInt128 rootFrn, ulong journalId, long nextUsn, Action<int, int>? onProgress, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        var vd = new byte[512];
        if (!Win32Api.DeviceIoControl(handle, Win32Api.FSCTL_GET_NTFS_VOLUME_DATA, IntPtr.Zero, 0, vd, (uint)vd.Length, out _, IntPtr.Zero))
        {
            Logger.Log($"[MftIndexScanner] GET_NTFS_VOLUME_DATA failed on {drive}: {Marshal.GetLastWin32Error()}", LogLevel.Error);
            return null;
        }

        var bytesPerSector = BitConverter.ToUInt32(vd, 40);
        var bytesPerCluster = BitConverter.ToUInt32(vd, 44);
        var recordSize = BitConverter.ToUInt32(vd, 48);
        var mftValidLen = BitConverter.ToInt64(vd, 56);
        var mftStartLcn = BitConverter.ToInt64(vd, 64);
        if (recordSize < 0x30 || bytesPerCluster == 0)
            return null;

        var rec0 = new byte[recordSize];
        if (!ReadAt(handle, mftStartLcn * bytesPerCluster, rec0, (int)recordSize))
        {
            token.ThrowIfCancellationRequested();
            return null;
        }
        MftParser.ApplyFixup(rec0, bytesPerSector, 0, (int)recordSize);
        var extents = MftParser.ParseDataRuns(rec0);

        // Check if $MFT has an $ATTRIBUTE_LIST (resident or non-resident) pointing to extension records containing more $DATA runs
        var extRecIndexes = MftParser.ParseAttributeListRecordIndexes(rec0, 0x80, (off, targetBuf, count) => ReadAt(handle, off, targetBuf, count), bytesPerCluster);
        foreach (var extRecIdx in extRecIndexes)
        {
            var extRecOff = GetMftRecordVolumeOffset(extRecIdx, extents, bytesPerCluster, recordSize);
            if (extRecOff >= 0)
            {
                var extRec = new byte[recordSize];
                if (ReadAt(handle, extRecOff, extRec, (int)recordSize))
                {
                    MftParser.ApplyFixup(extRec, bytesPerSector, 0, (int)recordSize);
                    MftParser.ParseDataRunsInto(extRec, extents);
                }
                else
                    token.ThrowIfCancellationRequested();
            }
        }

        if (extents.Count == 0)
        {
            Logger.Log($"[MftIndexScanner] Could not parse $MFT runlist on {drive}.", LogLevel.Error);
            return null;
        }

        var store = IndexCacheManager.CreateEmptyStore(drive, rootFrn, nextUsn, journalId);
        store.FileSystemType = "NTFS";
        // Sized from the volume's own MFT length rather than a fixed guess: the constant committed a
        // ~180 MB large-object-heap array (2.8M x ~64-byte FileRecord) for every NTFS drive before a single
        // record had been read -- including a 32 GB stick holding 50k files -- and IndexBuilder builds the
        // drives in parallel with no degree cap, so the peaks added up. Deleted names are filtered later and
        // hard links add rows, so this is an estimate; List's own growth absorbs the error, and the old
        // constant survives as the ceiling.
        store.Records.EnsureCapacity((int)Math.Clamp(mftValidLen / Math.Max(1u, recordSize), 0, 2_800_000));
        var namePool = new FileRecordNamePool();
        var records = store.Records;
        var baseMetadata = new Dictionary<ulong, MftMetadata>();
        var pendingExtensionRows = new Dictionary<ulong, List<int>>();
        var extendedFiles = new Dictionary<ulong, List<int>>();
        var extensionAllocations = new Dictionary<ulong, long>();
        var remainingMftBytes = mftValidLen > 0 ? mftValidLen : long.MaxValue;

        int files = 0, dirs = 0;
        long processed = 0;
        const int ChunkBytes = 8 * 1024 * 1024;
        var buf = new byte[ChunkBytes];
        var names = new List<(UInt128 parent, string name, long size)>(4);

        foreach (var (lcn, clusters) in extents)
        {
            token.ThrowIfCancellationRequested();
            if (remainingMftBytes <= 0)
                break;
            var extBytes = LimitExtentBytes(clusters * bytesPerCluster, remainingMftBytes);
            var off = lcn * bytesPerCluster;
            while (extBytes > 0)
            {
                token.ThrowIfCancellationRequested();
                var chunk = (int)Math.Min(ChunkBytes, extBytes);
                chunk -= chunk % (int)recordSize;
                if (chunk <= 0)
                    break;
                if (!ReadAt(handle, off, buf, chunk))
                {
                    token.ThrowIfCancellationRequested();
                    return null;
                }

                for (var r = 0; r + recordSize <= chunk; r += (int)recordSize)
                {
                    var idx = processed / recordSize;
                    processed += recordSize;
                    if (buf[r] != (byte)'F' || buf[r + 1] != (byte)'I' || buf[r + 2] != (byte)'L' || buf[r + 3] != (byte)'E')
                        continue;
                    MftParser.ApplyFixup(buf, bytesPerSector, r, (int)recordSize);

                    var headerFlags = BitConverter.ToUInt16(buf, r + 0x16);
                    if ((headerFlags & 0x01) == 0) // not in use
                        continue;

                    var baseRef = (ulong)BitConverter.ToInt64(buf, r + 0x20);
                    var isExtension = (baseRef & 0xFFFFFFFFFFFF) != 0;

                    if (idx == NtfsRootRecordIndex)
                        continue; // root already present via CreateEmptyStore

                    var seq = BitConverter.ToUInt16(buf, r + 0x10);
                    var owner = ResolveRecordOwner(baseRef, seq, idx);
                    names.Clear();
                    var stdAttrs = MftParser.CollectNames(buf, r, (int)recordSize, names,
                        out var creationTimeUtc, out var lastWriteTimeUtc, out var lastAccessTimeUtc, out var allocatedSize, out var hasAttributeList);

                    // An extension may carry the first unnamed DATA extent but no names at all.
                    // Track only attribute-list owners, including extensions preceding their base.
                    var hasExtensions = !isExtension && hasAttributeList;
                    if (isExtension && allocatedSize >= 0)
                        extensionAllocations[baseRef] = allocatedSize;
                    var flags = FileRecordFlagsHelper.FromAttributes((FileAttributes)stdAttrs);
                    if (hasExtensions)
                    {
                        var metadata = new MftMetadata(
                            flags,
                            FileTimeHelper.FileTimeToUnixSeconds(creationTimeUtc),
                            FileTimeHelper.FileTimeToUnixSeconds(lastWriteTimeUtc),
                            FileTimeHelper.FileTimeToUnixSeconds(lastAccessTimeUtc), allocatedSize);
                        baseMetadata[(ulong)owner] = metadata;
                        ApplyPendingExtensionMetadata(records, pendingExtensionRows, (ulong)owner, metadata);
                    }

                    if (names.Count == 0)
                        continue;

                    var isDir = (flags & FileRecordFlags.Directory) != 0;
                    var creationUnixSeconds = FileTimeHelper.FileTimeToUnixSeconds(creationTimeUtc);
                    var lastWriteUnixSeconds = FileTimeHelper.FileTimeToUnixSeconds(lastWriteTimeUtc);
                    var lastAccessUnixSeconds = FileTimeHelper.FileTimeToUnixSeconds(lastAccessTimeUtc);

                    if (isExtension && baseMetadata.TryGetValue(baseRef, out var metadataFromBase))
                    {
                        flags = metadataFromBase.Flags;
                        isDir = (flags & FileRecordFlags.Directory) != 0;
                        creationUnixSeconds = metadataFromBase.CreationTimeUnixSeconds;
                        lastWriteUnixSeconds = metadataFromBase.LastWriteTimeUnixSeconds;
                        lastAccessUnixSeconds = metadataFromBase.LastAccessTimeUnixSeconds;
                        if (allocatedSize < 0) allocatedSize = metadataFromBase.AllocatedSize;
                    }

                    foreach (var (parent, name, size) in names)
                    {
                        var row = records.Count;
                        records.Add(new FileRecord(owner, parent, namePool.Get(name), flags, isDir ? 0 : size,
                            creationUnixSeconds, lastWriteUnixSeconds, lastAccessUnixSeconds, isDir ? -1 : allocatedSize));
                        if ((isExtension || hasExtensions) && !isDir && allocatedSize < 0)
                        {
                            if (!extendedFiles.TryGetValue((ulong)owner, out var links))
                                extendedFiles[(ulong)owner] = links = [];
                            links.Add(row);
                        }
                        if (isExtension && !baseMetadata.ContainsKey(baseRef))
                        {
                            if (!pendingExtensionRows.TryGetValue(baseRef, out var rows))
                                pendingExtensionRows[baseRef] = rows = new List<int>();
                            rows.Add(row);
                        }
                        if (isDir) dirs++; else files++;
                    }
                }

                off += chunk;
                extBytes -= chunk;
                remainingMftBytes -= chunk;
                onProgress?.Invoke(files, dirs);
            }
        }

        token.ThrowIfCancellationRequested();
        foreach (var (owner, links) in extendedFiles)
        {
            if (extensionAllocations.TryGetValue(owner, out var bytes))
            {
                ApplyStreamAllocation(records, links, bytes);
                continue;
            }

            // Only unresolved owners need another read. Never turn a missing extent into zero.
            if (!baseMetadata.ContainsKey(owner) || !links.Any(row => !records[row].IsDirectory && records[row].AllocatedSize < 0))
                continue;
            token.ThrowIfCancellationRequested();
            var offset = GetMftRecordVolumeOffset(owner & 0xFFFFFFFFFFFF, extents, bytesPerCluster, recordSize);
            var record = new byte[recordSize];
            if (offset < 0 || !ReadAt(handle, offset, record, record.Length)) continue;
            MftParser.ApplyFixup(record, bytesPerSector, 0, record.Length);
            if (!record.AsSpan(0, 4).SequenceEqual("FILE"u8) || (BitConverter.ToUInt16(record, 0x16) & 1) == 0
                || BitConverter.ToUInt64(record, 0x20) != 0 || BitConverter.ToUInt16(record, 0x10) != (ushort)(owner >> 48))
                continue;
            var list = MftParser.ReadAttributeList(record, (off, target, count) => ReadAt(handle, off, target, count), bytesPerCluster);
            if (MftParser.ExcludesUnnamedData(list))
                ApplyStreamAllocation(records, links, 0);
        }
        Logger.Log($"[MftIndexScanner] Drive {drive} $MFT scan complete: {records.Count - 1} rows (files={files}, dirs={dirs}).");
        // Unlike TreeBuilder/ReFsScanner, this scan has no partial/checkpoint output at all -- it's a
        // single-pass sequential parse that either returns a fully-finished store or null (see the
        // early-return guards above), so unconditionally true here is always correct, never optimistic.
        store.IsComplete = true;
        return new UsnDriveIndexResult
        {
            Store = store,
            NextUsn = nextUsn,
            JournalId = journalId,
            IsSortedById = false // one FRN can span multiple rows, so the store arrives unsorted by id.
        };
    }

    internal static UInt128 ResolveRecordOwner(ulong baseRef, ushort sequence, long recordIndex)
        => (baseRef & 0xFFFFFFFFFFFF) != 0
            ? (UInt128)baseRef
            : ((ulong)sequence << 48) | ((ulong)recordIndex & 0xFFFFFFFFFFFF);

    internal static long LimitExtentBytes(long extentBytes, long remainingValidBytes)
        => Math.Min(extentBytes, remainingValidBytes);

    internal static void ApplyStreamAllocation(List<FileRecord> records, List<int> links, long bytes)
    {
        foreach (var row in links)
        {
            var file = records[row];
            if (file.IsDirectory || file.AllocatedSize >= 0) continue;
            records[row] = new FileRecord(file.Id, file.ParentId, file.Name, file.Flags, file.Size,
                file.CreationTimeUnixSeconds, file.LastWriteTimeUnixSeconds, file.LastAccessTimeUnixSeconds, bytes);
        }
    }

    private static void ApplyPendingExtensionMetadata(
        List<FileRecord> records,
        Dictionary<ulong, List<int>> pendingRows,
        ulong owner,
        MftMetadata metadata)
    {
        if (!pendingRows.Remove(owner, out var rows))
            return;

        foreach (var row in rows)
        {
            var existing = records[row];
            records[row] = new FileRecord(existing.Id, existing.ParentId, existing.Name, metadata.Flags,
                (metadata.Flags & FileRecordFlags.Directory) != 0 ? 0 : existing.Size, metadata.CreationTimeUnixSeconds,
                metadata.LastWriteTimeUnixSeconds, metadata.LastAccessTimeUnixSeconds,
                existing.AllocatedSize >= 0 ? existing.AllocatedSize : metadata.AllocatedSize);
        }
    }

    private readonly record struct MftMetadata(
        FileRecordFlags Flags,
        uint CreationTimeUnixSeconds,
        uint LastWriteTimeUnixSeconds,
        uint LastAccessTimeUnixSeconds,
        long AllocatedSize);

    private static bool ReadAt(SafeFileHandle handle, long offset, byte[] buffer, int count)
    {
        if (!Win32Api.SetFilePointerEx(handle, offset, out _, 0))
            return false;
        var done = 0;
        while (done < count)
        {
            var slice = done == 0 ? buffer : new byte[count - done];
            if (!Win32Api.ReadFile(handle, slice, (uint)(count - done), out var got, IntPtr.Zero) || got == 0)
                return false;
            if (done != 0)
                Array.Copy(slice, 0, buffer, done, (int)got);
            done += (int)got;
        }
        return true;
    }

    private static long GetMftRecordVolumeOffset(ulong recordIndex, List<(long lcn, long clusters)> extents, uint bytesPerCluster, uint recordSize)
    {
        var targetStreamOffset = (long)recordIndex * recordSize;
        long currentStreamOffset = 0;
        foreach (var (lcn, clusters) in extents)
        {
            var extentBytes = clusters * bytesPerCluster;
            if (targetStreamOffset >= currentStreamOffset && targetStreamOffset < currentStreamOffset + extentBytes)
            {
                var offsetInExtent = targetStreamOffset - currentStreamOffset;
                return (lcn * bytesPerCluster) + offsetInExtent;
            }
            currentStreamOffset += extentBytes;
        }
        return -1;
    }
}
