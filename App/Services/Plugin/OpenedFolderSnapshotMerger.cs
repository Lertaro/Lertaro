namespace Lertaro.App.Services.Plugin;

/// <summary>
/// Merges opened-folder snapshots by window handle. The Hook reports only what collectors answered in
/// this pass, so a collector that timed out or answered empty omits its windows: replacing the whole
/// list would wipe folders that are still open. Reported windows replace their previous entries, while
/// windows missing from the report survive as long as their window exists and disappear once it is gone.
/// </summary>
internal static class OpenedFolderSnapshotMerger
{
    internal readonly record struct Entry(string Path, IntPtr WindowHandle);

    internal static List<Entry> Merge(IReadOnlyList<Entry> existing, IReadOnlyList<Entry> reported,
        Func<IntPtr, bool> windowIsAlive)
    {
        var result = new List<Entry>(reported.Count + existing.Count);
        var reportedHandles = new HashSet<IntPtr>();
        foreach (var entry in reported)
        {
            reportedHandles.Add(entry.WindowHandle);
            result.Add(entry);
        }

        foreach (var entry in existing)
        {
            if (reportedHandles.Contains(entry.WindowHandle)) continue;
            // A zero handle carries no liveness information: keep it rather than guessing it is gone.
            if (entry.WindowHandle != IntPtr.Zero && !windowIsAlive(entry.WindowHandle)) continue;
            result.Add(entry);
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
