namespace Lertaro.Plugins.Arke.Tests;

[TestClass]
public sealed class ArkeFavoritesTests
{
    [TestMethod]
    public void Parse_UsesCustomNamesCaseInsensitivelyAndFallsBackToTheFolderName()
    {
        var favorites = ArkeFavorites.Parse("""
            {"favorites":["D:\\Games","E:\\","e:\\Screenshots"],
             "favorite_names":{"d:\\games\\":"Games","e:\\screenshots":"Shots"}}
            """);

        CollectionAssert.AreEqual(
            new[] { new ArkeFavorites.Favorite(@"D:\Games", "Games"), new ArkeFavorites.Favorite(@"E:\", @"E:\"), new ArkeFavorites.Favorite(@"e:\Screenshots", "Shots") },
            favorites.ToArray());
    }

    [TestMethod]
    public void Parse_SkipsRelativeAndNonStringEntries()
    {
        Assert.IsEmpty(ArkeFavorites.Parse("""{"favorites":["relative\\path",5,null,""]}"""));
        Assert.IsEmpty(ArkeFavorites.Parse("{}"));
        Assert.IsEmpty(ArkeFavorites.Parse("""{"favorites":"D:\\Games"}"""));
    }

    [TestMethod]
    public void IsInFolder_ComparesTheImmediateParentOnly()
    {
        Assert.IsTrue(ArkeInlineSearchAdapter.IsInFolder(@"D:\Games", @"D:\Games\save.dat"));
        Assert.IsTrue(ArkeInlineSearchAdapter.IsInFolder(@"D:\Games\", @"D:\Games\save.dat"));
        Assert.IsTrue(ArkeInlineSearchAdapter.IsInFolder(@"D:\Games", @"d:\games\save.dat"));
        Assert.IsTrue(ArkeInlineSearchAdapter.IsInFolder(@"D:\", @"D:\save.dat"));
        Assert.IsFalse(ArkeInlineSearchAdapter.IsInFolder(@"D:\Games", @"D:\Games\Saves\save.dat"));
        Assert.IsFalse(ArkeInlineSearchAdapter.IsInFolder(@"D:\Games", @"D:\Other\save.dat"));
    }

    [TestMethod]
    public void IsInFolder_MatchesTheSpellingsArkeReportsForTheSameFolder()
    {
        Assert.IsTrue(ArkeInlineSearchAdapter.IsInFolder(
            @"C:/Users/Administrator/Temp/lertaro-arke-fix", @"C:\Users\Administrator\Temp\lertaro-arke-fix\a.txt"));
        Assert.IsTrue(ArkeInlineSearchAdapter.IsInFolder(
            @"C://Users//Administrator//Temp//lertaro-arke-fix", @"C:\Users\Administrator\Temp\lertaro-arke-fix\a.txt"));
        Assert.IsTrue(ArkeInlineSearchAdapter.IsInFolder(@"D:/", @"D:\save.dat"));
        Assert.IsFalse(ArkeInlineSearchAdapter.IsInFolder(
            @"C:/Users/Administrator/Temp/lertaro-arke-fix", @"C:\Users\Administrator\Temp\lertaro-arke-other\a.txt"));
    }

    [TestMethod]
    public void NormalizePath_FoldsArkeSpellingsIntoWindowsForm()
    {
        Assert.AreEqual(@"C:\Users\Administrator\Temp\x", ArkePathCollector.NormalizePath("C:/Users/Administrator/Temp/x/"));
        Assert.AreEqual(@"C:\Users\Administrator\Temp\x", ArkePathCollector.NormalizePath("C://Users//Administrator//Temp//x"));
        Assert.AreEqual(@"D:\", ArkePathCollector.NormalizePath("D:/"));
        Assert.AreEqual(@"relative\path", ArkePathCollector.NormalizePath("relative\\path"));
    }
}
