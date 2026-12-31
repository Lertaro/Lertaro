using Lertaro.Core.IndexV2;
using Lertaro.Core.IndexV2.Space;

namespace Lertaro.Core.Indexer.Usn;

/// <summary>Queries the local drives already loaded by the service; no cache files are opened.</summary>
internal static class UsnIndexerSpaceExtensions
{
    public static List<SpaceIndexEntry> GetSpaceEntries(this UsnIndexer indexer, string? directory,
        Func<string, bool>? isVisible = null, SpaceEntryFilters filters = SpaceEntryFilters.None)
        => indexer.GetSpaceEntries(out _, directory, isVisible, filters);

    internal static List<SpaceIndexEntry> GetSpaceEntries(this UsnIndexer indexer, out bool incomplete,
        string? directory, Func<string, bool>? isVisible = null, SpaceEntryFilters filters = SpaceEntryFilters.None)
    {
        incomplete = false;
        (LiveIndex Index, bool Partial)[] indexes;
        lock (indexer.LockObj)
            indexes = indexer._recordIndexes.Select(pair => (pair.Value,
                indexer._driveMetadata.TryGetValue(pair.Key, out var metadata) && (metadata.HasUnresolvedLinks || metadata.InitialReplayPending))).ToArray();

        var result = new List<SpaceIndexEntry>();
        foreach (var (live, partial) in indexes)
        {
            try
            {
                var query = LiveSpaceQuery.GetEntries(live, directory, isVisible, filters);
                if (!query.Found)
                    continue;
                if (partial && filters.HasFlag(SpaceEntryFilters.SizeOnDisk))
                {
                    incomplete = true;
                    result.AddRange(query.Entries.Select(entry => entry.IsDirectory ? entry with { IsPartial = true } : entry));
                }
                else
                    result.AddRange(query.Entries);
                if (!string.IsNullOrWhiteSpace(directory))
                    break;
            }
            catch (ObjectDisposedException)
            {
                // A rebuild replaced this drive after the structural snapshot above.
            }
        }
        return result;
    }
}
