namespace Lertaro.App.Services.Plugin;

/// <summary>
/// Reported windows replace all their tabs. Allow one missed snapshot for a collector timeout.
/// </summary>
internal static class OpenedFolderSnapshotMerger
{
    internal readonly record struct Entry(string Path, IntPtr WindowHandle, bool MissedOnce = false);

    internal static List<Entry> Merge(IReadOnlyList<Entry> existing, IReadOnlyList<Entry> reported,
        Func<IntPtr, bool> windowIsAlive)
    {
        var result = new List<Entry>(reported.Count + existing.Count);
        var reportedHandles = new HashSet<IntPtr>();
        foreach (var entry in reported)
        {
            reportedHandles.Add(entry.WindowHandle);
            if (entry.Path.Length != 0) result.Add(entry);
        }

        foreach (var entry in existing)
        {
            // ponytail: collectors omit virtual folders and timed-out reads alike. A second miss
            // expires the entry until collectors can distinguish those outcomes.
            if (entry.MissedOnce || reportedHandles.Contains(entry.WindowHandle)) continue;
            if (entry.WindowHandle != IntPtr.Zero && !windowIsAlive(entry.WindowHandle)) continue;
            result.Add(entry with { MissedOnce = true });
        }
        return result;
    }

    internal static List<string> DistinctPaths(IReadOnlyList<Entry> entries)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var paths = new List<string>(entries.Count);
        foreach (var entry in entries)
        {
            if (seen.Add(entry.Path)) paths.Add(entry.Path);
        }
        return paths;
    }
}
