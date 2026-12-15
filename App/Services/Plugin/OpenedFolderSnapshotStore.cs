using System.IO;
using Lertaro.Core.Hook;

namespace Lertaro.App.Services.Plugin;

internal sealed class OpenedFolderSnapshotStore
{
    private readonly object _gate = new();
    private IReadOnlyList<OpenedFolderSnapshotMerger.Entry> _entries = Array.Empty<OpenedFolderSnapshotMerger.Entry>();
    private IReadOnlyList<string> _paths = Array.Empty<string>();

    public void Update(IReadOnlyList<string> reportedPaths, IReadOnlyList<long> reportedHwnds)
    {
        var reported = new List<OpenedFolderSnapshotMerger.Entry>(reportedPaths.Count);
        for (var index = 0; index < reportedPaths.Count; index++)
        {
            var path = reportedPaths[index];
            if (!ExplorerPathValidator.IsUsableDirectory(path)) continue;
            var handle = index < reportedHwnds.Count ? new IntPtr(reportedHwnds[index]) : IntPtr.Zero;
            reported.Add(new(Path.TrimEndingDirectorySeparator(path), handle));
        }

        lock (_gate)
        {
            _entries = OpenedFolderSnapshotMerger.Merge(_entries, reported, ExplorerNativeHooks.IsWindow);
            _paths = OpenedFolderSnapshotMerger.DistinctPaths(_entries);
        }
    }

    public IReadOnlyList<string> GetPaths()
    {
        lock (_gate)
            return _paths;
    }
}
