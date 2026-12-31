using Lertaro.Core.DriveMonitoring;
using Lertaro.Core.IndexV2;
using Lertaro.Core.IndexV2.Delta;

namespace Lertaro.Core.Indexer.Usn;

internal static class UsnHardLinkReconciler
{
    internal static bool IsLinkChange(in ParsedUsnRecord record) =>
        (record.Reason & Win32Api.USN_REASON_HARD_LINK_CHANGE) != 0 &&
        (record.Reason & (Win32Api.USN_REASON_FILE_CREATE | Win32Api.USN_REASON_FILE_DELETE)) == 0;

    internal static (ParsedUsnRecord[] Unresolved, bool Retry) Apply(LiveIndex live, IReadOnlyList<ParsedUsnRecord> batch,
        HashSet<UInt128> pending, ParsedUsnRecord[] previous)
    {
        // Keep only ambiguous names. Explicit removals retire that exact link, not its siblings.
        var links = previous.ToDictionary(r => (r.FileReferenceNumber, r.ParentFileReferenceNumber, r.FileName));
        var deletedDirectories = new HashSet<UInt128>();
        foreach (var record in batch)
        {
            if ((record.Reason & Win32Api.USN_REASON_FILE_DELETE) != 0 && record.IsDirectory)
                deletedDirectories.Add(record.FileReferenceNumber);
            var key = (record.FileReferenceNumber, record.ParentFileReferenceNumber, record.FileName);
            if (IsLinkChange(record))
                links[key] = record;
            else if ((record.Reason & (Win32Api.USN_REASON_FILE_DELETE | Win32Api.USN_REASON_RENAME_OLD_NAME)) != 0)
                links.Remove(key);
        }
        // A link can arrive before its parent. Retry only affected identities, never every
        // unresolved path on every journal batch. A deleted parent already lost all its links.
        var retryLinks = new List<ParsedUsnRecord>();
        var unresolved = new List<ParsedUsnRecord>();
        foreach (var link in links.Values)
        {
            if (deletedDirectories.Contains(link.ParentFileReferenceNumber)) continue;
            if (pending.Contains(link.ParentFileReferenceNumber) || pending.Contains(link.FileReferenceNumber))
                retryLinks.Add(link);
            else
                unresolved.Add(link);
        }
        var retry = false;
        var isNtfs = live.Read((snapshot, _) => snapshot.FileSystemType.Equals("NTFS", StringComparison.OrdinalIgnoreCase));
        foreach (var record in retryLinks)
        {
            var path = live.Read((snapshot, delta) => delta.TryGetPathForFrn(record.ParentFileReferenceNumber, out var parent)
                ? Path.Combine(parent, record.FileName) : null);
            if (isNtfs && path != null && UsnMetadataReader.IsNtfsInternalPath(path))
                continue;

            // Another link can tell us the size, but only this path can confirm the name.
            if (path == null)
            {
                unresolved.Add(record);
                continue;
            }
            var result = UsnMetadataReader.TryRead(path, record.FileReferenceNumber, isNtfs);
            if (result.Status == UsnMetadataReader.MetadataReadStatus.Unavailable)
            {
                if (UsnMetadataReader.ShouldRetry(result.ErrorCode) ||
                    !live.Read((_, delta) => DeltaLinkOps.ContainsLink(delta, record.FileReferenceNumber,
                        record.ParentFileReferenceNumber, record.FileName)))
                    unresolved.Add(record);
                continue;
            }
            if (result.Status == UsnMetadataReader.MetadataReadStatus.Present)
            {
                pending.Remove(record.FileReferenceNumber);
                if (isNtfs && UsnMetadataReader.NeedsAllocationRetry(result.Value))
                    retry = true;
            }
            // HARD_LINK_CHANGE can mean add or remove. Checking the name makes replay idempotent.
            live.Mutate((snapshot, delta) =>
            {
                DeltaLinkOps.SetLinkPresence(delta, record.FileReferenceNumber,
                    record.ParentFileReferenceNumber, record.FileName, result.Value.Flags,
                    result.Status == UsnMetadataReader.MetadataReadStatus.Present);
                if (result.Status == UsnMetadataReader.MetadataReadStatus.Present)
                {
                    var value = result.Value;
                    DeltaLinkOps.UpdateMetadata(delta, record.FileReferenceNumber, value.Size,
                        value.Created, value.Modified, value.Accessed, value.AllocatedSize);
                }
            });
        }
        return (unresolved.ToArray(), retry);
    }
}
