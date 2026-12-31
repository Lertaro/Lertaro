using System.IO;
using Lertaro.Core;

namespace Lertaro.App.Views.SpaceAnalyzer;

// Size on disk is only populated for local NTFS volumes: the service reads allocation from the MFT and
// the USN journal, while exFAT, FAT32, ReFS, mapped network drives, UNC shares, WSL and folder indexes
// index without any allocation data. The Space Analyzer disables its "Size on disk" toggle with an
// explicit hint on those locations instead of offering a listing made of dashes only.
internal static class SpaceAnalyzerSizeOnDiskSupport
{
    // The home listing mixes every indexed source, so support is decided from its entries; a concrete
    // location is decided from its own volume. An empty path is the home location.
    public static bool IsSupported(string? path)
    {
        if (string.IsNullOrEmpty(path)) return true;
        var folderIndexRoots = FolderIndexRoots();
        if (IsUnderFolderIndex(path, folderIndexRoots)) return false;
        var root = LocalDriveRoot(path);
        if (root == null) return false;
        bool isNetworkVolume;
        try { isNetworkVolume = new DriveInfo(root).DriveType == DriveType.Network; }
        catch (Exception) { return false; } // an unreadable volume must not offer a toggle that only yields dashes
        return Supports(path, VolumeHelper.GetFileSystemType(root[..1]), isNetworkVolume, folderIndexRoots);
    }

    // Pure decision used by tests: the path, its resolved filesystem type, whether it sits on a mapped
    // network drive (which reports the server's filesystem, often NTFS) and the folder-index roots.
    internal static bool Supports(string? path, string? fileSystemType, bool isNetworkVolume, IReadOnlyList<string> folderIndexRoots)
    {
        if (string.IsNullOrEmpty(path)) return true;
        if (IsUnderFolderIndex(path, folderIndexRoots)) return false;
        if (LocalDriveRoot(path) == null || isNetworkVolume) return false;
        return string.Equals(fileSystemType, "NTFS", StringComparison.OrdinalIgnoreCase);
    }

    private static string? LocalDriveRoot(string path)
    {
        var root = Path.GetPathRoot(path);
        return root is { Length: >= 2 } && root[1] == ':' && root[0] != '\\' ? root : null;
    }

    private static bool IsUnderFolderIndex(string path, IReadOnlyList<string> folderIndexRoots)
    {
        foreach (var folder in folderIndexRoots)
        {
            if (string.IsNullOrWhiteSpace(folder)) continue;
            var trimmed = folder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (path.Equals(trimmed, StringComparison.OrdinalIgnoreCase)
                || path.StartsWith(trimmed + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static IReadOnlyList<string> FolderIndexRoots() =>
        UserSettings.Load().FolderIndexes.Select(folder => folder.Path).ToList();
}
