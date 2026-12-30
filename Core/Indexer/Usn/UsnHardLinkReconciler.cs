using Lertaro.Core.DriveMonitoring;
using Lertaro.Core.IndexV2;
using Lertaro.Core.IndexV2.Delta;

namespace Lertaro.Core.Indexer.Usn;

internal static class UsnHardLinkReconciler
{
    internal static (bool Incomplete, bool Retry) Apply(LiveIndex live, List<ParsedUsnRecord> records, HashSet<UInt128> pending)
    {
        if (records.Count == 0) return default;
        var retry = false;
        var unverified = new List<ParsedUsnRecord>();
        var isNtfs = live.Read((snapshot, _) => snapshot.FileSystemType.Equals("NTFS", StringComparison.OrdinalIgnoreCase));
        foreach (var record in records.DistinctBy(r => (r.FileReferenceNumber, r.ParentFileReferenceNumber, r.FileName)))
        {
            var path = live.Read((snapshot, delta) => delta.TryGetPathForFrn(record.ParentFileReferenceNumber, out var parent)
                ? Path.Combine(parent, record.FileName) : null);
            if (isNtfs && path != null && UsnMetadataReader.IsNtfsInternalPath(path))
                continue;

            // Another link can tell us the size, but only this path can confirm the name.
            if (path == null)
            {
                unverified.Add(record);
                retry = true;
                continue;
            }
            var result = UsnMetadataReader.TryRead(path, record.FileReferenceNumber, isNtfs);
            if (result.Status == UsnMetadataReader.MetadataReadStatus.Unavailable)
            {
                unverified.Add(record);
                retry |= UsnMetadataReader.ShouldRetry(result.ErrorCode);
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
        // A sibling can disappear in a later batch. Only this exact link can retain its uncertainty.
        var missingLink = unverified.Count > 0 && live.Read((_, delta) =>
            unverified.Any(record => !DeltaLinkOps.ContainsLink(delta, record.FileReferenceNumber,
                record.ParentFileReferenceNumber, record.FileName)));
        return (missingLink, retry || missingLink);
    }
}
