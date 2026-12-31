using Lertaro.App.Views.SpaceAnalyzer;

namespace Lertaro.App.Tests.Views.SpaceAnalyzer;

[TestClass]
public sealed class SpaceAnalyzerSizeOnDiskSupportTests
{
    [TestMethod]
    [DataRow(@"C:\", "NTFS", false, true)]
    [DataRow(@"C:\Users\testuser", "NTFS", false, true)]
    [DataRow(@"D:\", "exFAT", false, false)]
    [DataRow(@"D:\media\clip.mp4", "FAT32", false, false)]
    [DataRow(@"E:\", "ReFS", false, false)]
    [DataRow(@"C:\", "NTFS", true, false)] // a mapped network drive reports the server's filesystem
    [DataRow(@"\\server\share", "NTFS", false, false)]
    [DataRow(@"\\server\share\folder", "NTFS", false, false)]
    [DataRow(@"\\wsl$\Ubuntu\home", "NTFS", false, false)]
    public void Supports_OnlyLocalNtfsVolumes(string path, string fileSystemType, bool isNetworkVolume, bool expected) =>
        Assert.AreEqual(expected, SpaceAnalyzerSizeOnDiskSupport.Supports(path, fileSystemType, isNetworkVolume, []));

    [TestMethod]
    public void Supports_HomeIsLeftToTheListedEntries()
    {
        Assert.IsTrue(SpaceAnalyzerSizeOnDiskSupport.Supports(null, null, false, []));
        Assert.IsTrue(SpaceAnalyzerSizeOnDiskSupport.Supports(string.Empty, "exFAT", true, []));
    }

    [TestMethod]
    public void Supports_FolderIndexRootAndDescendantsAreUnsupported()
    {
        string[] folderIndexRoots = [@"D:\Projects", @"D:\Media\"];

        Assert.IsFalse(SpaceAnalyzerSizeOnDiskSupport.Supports(@"D:\Projects", "NTFS", false, folderIndexRoots));
        Assert.IsFalse(SpaceAnalyzerSizeOnDiskSupport.Supports(@"D:\Projects\src", "NTFS", false, folderIndexRoots));
        Assert.IsFalse(SpaceAnalyzerSizeOnDiskSupport.Supports(@"D:\Media", "NTFS", false, folderIndexRoots));
        Assert.IsTrue(SpaceAnalyzerSizeOnDiskSupport.Supports(@"D:\Projects2", "NTFS", false, folderIndexRoots));
    }
}
