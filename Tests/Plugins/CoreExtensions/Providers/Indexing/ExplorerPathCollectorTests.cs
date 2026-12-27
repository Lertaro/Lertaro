using Lertaro.Plugins.CoreExtensions.Providers.Indexing;

namespace Lertaro.Plugins.CoreExtensions.Tests.Providers.Indexing;

[TestClass]
public sealed class ExplorerPathCollectorTests
{
    [TestMethod]
    public void PathFromLocationUrl_FileUrl_ReturnsLocalPathWithoutTrailingSeparator() =>
        Assert.AreEqual(@"E:\iGoods-webs\Lertaro\Lertaro",
            ExplorerPathCollector.PathFromLocationUrl("file:///E:/iGoods-webs/Lertaro/Lertaro/"));

    [TestMethod]
    public void PathFromLocationUrl_DriveRoot_KeepsTheRootSeparator() =>
        Assert.AreEqual(@"D:\", ExplorerPathCollector.PathFromLocationUrl("file:///D:/"));

    [TestMethod]
    public void PathFromLocationUrl_EscapedCharacters_ReturnsTheDecodedPath() =>
        Assert.AreEqual(@"D:\a b", ExplorerPathCollector.PathFromLocationUrl("file:///D:/a%20b/"));

    [TestMethod]
    public void PathFromLocationUrl_VirtualShellFolder_ReturnsNull() =>
        Assert.IsNull(ExplorerPathCollector.PathFromLocationUrl("::{20D04FE0-3AEA-1069-A2D8-08002B30309D}"));

    [TestMethod]
    public void PathFromLocationUrl_NoUrl_ReturnsNull()
    {
        Assert.IsNull(ExplorerPathCollector.PathFromLocationUrl(null));
        Assert.IsNull(ExplorerPathCollector.PathFromLocationUrl(string.Empty));
    }
}
