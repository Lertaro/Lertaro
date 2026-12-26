namespace Lertaro.Plugins.Everything.Tests;

[TestClass]
public sealed class EverythingSearchTests
{
    [TestMethod]
    [DataRow(@"C:\Profiles\Other", false)]
    [DataRow(@"C:\profiles\OTHER\a.txt", false)]
    [DataRow(@"C:\Profiles\Otherwise\a.txt", true)]
    [DataRow(@"D:\", true)]
    [DataRow(@"D:\Folder\file.txt", true)]
    [DataRow(@"C:\Other\..\Profiles\Other", false)]
    [DataRow(@"C:\.\Profiles\Other", false)]
    [DataRow(@"C:\\Profiles\Other", false)]
    [DataRow(@"C:\file:stream", false)]
    [DataRow(@"\\?\C:\data", false)]
    [DataRow(@"\\server\share\file", false)]
    [DataRow(@"..\file", false)]
    public void IsVisible_RequiresDrivePathOutsideHiddenProfiles(string path, bool expected) => Assert.AreEqual(expected, EverythingSearch.IsVisible(path, [@"C:\Profiles\Other"]));
}
