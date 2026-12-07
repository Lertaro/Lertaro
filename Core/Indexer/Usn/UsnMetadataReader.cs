using System.Buffers.Binary;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Lertaro.Core.IndexV2;
using Lertaro.Core.IndexV2.Delta;

namespace Lertaro.Core.Indexer.Usn;

// Reads metadata through file handles for USN updates.
internal static class UsnMetadataReader
{
    private static readonly string[] NtfsRootMetadataNames =
    {
        "$Mft", "$MftMirr", "$LogFile", "$Volume", "$AttrDef", "$Bitmap", "$Boot", "$BadClus",
        "$Secure", "$UpCase", "$Extend"
    };

    internal readonly record struct Metadata(long Size, uint Created, uint Modified, uint Accessed, FileRecordFlags Flags);
    internal enum MetadataReadStatus { Missing, Present, Unavailable }
    internal readonly record struct MetadataReadResult(MetadataReadStatus Status, Metadata Value, int ErrorCode);

    internal static Metadata? Read(string path, UInt128 expectedId)
    {
        // A trailing separator would follow a directory symlink despite OPEN_REPARSE_POINT.
        using var handle = Win32Api.CreateFileW(Path.TrimEndingDirectorySeparator(path), 0,
            Win32Api.FILE_SHARE_READ | Win32Api.FILE_SHARE_WRITE | Win32Api.FILE_SHARE_DELETE, IntPtr.Zero,
            Win32Api.OPEN_EXISTING, Win32Api.FILE_FLAG_BACKUP_SEMANTICS | Win32Api.FILE_FLAG_OPEN_REPARSE_POINT, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            var error = Marshal.GetLastWin32Error();
            if (error is 2 or 3) return null;
            throw new Win32Exception(error);
        }
        if (!Win32Api.GetFileInformationByHandleEx(handle, 18, out var id, 24))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        if (new UInt128(id.FileId.High, id.FileId.Low) != expectedId) return null;
        var basic = new byte[40]; var standard = new byte[24];
        if (!GetFileInformationByHandleEx(handle, 0, basic, 40) || !GetFileInformationByHandleEx(handle, 1, standard, 24))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        return Decode(basic, standard);
    }

    internal static MetadataReadResult TryRead(string path, UInt128 expectedId)
    {
        try
        {
            var value = Read(path, expectedId);
            return value.HasValue
                ? new(MetadataReadStatus.Present, value.Value, 0)
                : new(MetadataReadStatus.Missing, default, 0);
        }
        catch (Win32Exception ex) when (IsUnavailableError(ex.NativeErrorCode))
        {
            // An inaccessible item is not a deletion. Preserve its existing metadata and let the
            // namespace delta remain usable, otherwise one protected path can abort drive startup.
            return new(MetadataReadStatus.Unavailable, default, ex.NativeErrorCode);
        }
    }

    // "Unavailable right now" is not "deleted". A USB drive that has spun down answers
    // ERROR_NOT_READY (21) or ERROR_DEVICE_NOT_CONNECTED (1167) on the first access after waking, and a
    // volume arriving or going away answers ERROR_DEV_NOT_EXIST (55) / ERROR_LOCK_VIOLATION (33) for a
    // moment. Letting those throw aborted the whole USN batch after it had already been merged, which is
    // what put a monitor into its error loop and froze the index until a rebuild (see UsnMonitor).
    // ERROR_INVALID_PARAMETER (87) from an individual metadata query must also leave the namespace
    // batch usable (#597). Preserve the old values and log the path/code; this does not classify errors
    // from FSCTL_READ_USN_JOURNAL, where the same code means the journal request itself failed.
    internal static bool IsUnavailableError(int errorCode) =>
        errorCode is 5 or 21 or 31 or 32 or 33 or 55 or 87 or 109 or 121 or 1167 or 1235;

    internal static bool IsNtfsInternalPath(string path)
    {
        var root = Path.GetPathRoot(path);
        if (string.IsNullOrEmpty(root) || path.Length <= root.Length)
            return false;

        var separator = path.IndexOf('\\', root.Length);
        var firstName = separator < 0 ? path[root.Length..] : path[root.Length..separator];
        return NtfsRootMetadataNames.Any(name => name.Equals(firstName, StringComparison.OrdinalIgnoreCase));
    }

    internal static Metadata Decode(ReadOnlySpan<byte> basic, ReadOnlySpan<byte> standard)
    {
        if (basic.Length < 40 || standard.Length < 24) throw new InvalidDataException("Truncated file metadata.");
        var attributes = (FileAttributes)BinaryPrimitives.ReadUInt32LittleEndian(basic[32..]);
        var size = attributes.HasFlag(FileAttributes.Directory) ? 0 : BinaryPrimitives.ReadInt64LittleEndian(standard[8..]);
        if (size < 0) throw new InvalidDataException("Negative logical file size.");
        return new(size,
            FileTimeHelper.FileTimeToUnixSeconds(BinaryPrimitives.ReadInt64LittleEndian(basic)),
            FileTimeHelper.FileTimeToUnixSeconds(BinaryPrimitives.ReadInt64LittleEndian(basic[16..])),
            FileTimeHelper.FileTimeToUnixSeconds(BinaryPrimitives.ReadInt64LittleEndian(basic[8..])),
            FileRecordFlagsHelper.FromAttributes(attributes));
    }

    internal static void Refresh(LiveIndex live, HashSet<UInt128> ids)
    {
        var (isNtfs, paths) = live.Read((snapshot, delta) =>
        {
            var found = new Dictionary<UInt128, string>();
            foreach (var id in ids)
                if (delta.TryGetPathForFrn(id, out var path)) found.Add(id, path);
            return (snapshot.FileSystemType.Equals("NTFS", StringComparison.OrdinalIgnoreCase), found);
        });
        var values = new Dictionary<UInt128, Metadata>();
        foreach (var (id, path) in paths)
        {
            if (isNtfs && IsNtfsInternalPath(path))
                continue;

            var result = TryRead(path, id);
            if (result.Status == MetadataReadStatus.Present)
                values.Add(id, result.Value);
            else if (result.Status == MetadataReadStatus.Unavailable)
                Logger.Log($"[UsnMetadataReader] Metadata unavailable for object {id:X} at '{path}'; preserving existing values (Win32 {result.ErrorCode}).", LogLevel.Warn);
        }
        live.Mutate((snapshot, delta) =>
        {
            foreach (var (id, metadata) in values)
            {
                DeltaLinkOps.UpdateMetadata(delta, id, metadata.Size, metadata.Created, metadata.Modified, metadata.Accessed);
                DeltaLinkOps.UpdateFlags(delta, id, metadata.Flags);
            }
        });
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandleEx(SafeFileHandle handle, int kind, byte[] buffer, uint length);
}
