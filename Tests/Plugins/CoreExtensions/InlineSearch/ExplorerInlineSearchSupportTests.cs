using Lertaro.Plugins.CoreExtensions.InlineSearch;

namespace Lertaro.Plugins.CoreExtensions.Tests.InlineSearch;

[TestClass]
public sealed class ExplorerInlineSearchSupportTests
{
    [TestMethod]
    public void IsTriggerClassChain_ExplorerListBelongsToFolderWindowOnly()
    {
        string[] chain = ["SysListView32", "SHELLDLL_DefView", "CabinetWClass"];

        Assert.IsTrue(ExplorerInlineSearchSupport.IsTriggerClassChain(chain, isDesktop: false));
        Assert.IsFalse(ExplorerInlineSearchSupport.IsTriggerClassChain(chain, isDesktop: true));
    }

    [TestMethod]
    [DataRow("Progman")]
    [DataRow("WorkerW")]
    public void IsTriggerClassChain_DesktopListBelongsToDesktopOnly(string desktopClass)
    {
        string[] chain = ["SysListView32", "SHELLDLL_DefView", desktopClass];

        Assert.IsTrue(ExplorerInlineSearchSupport.IsTriggerClassChain(chain, isDesktop: true));
        Assert.IsFalse(ExplorerInlineSearchSupport.IsTriggerClassChain(chain, isDesktop: false));
    }

    [TestMethod]
    public void IsTriggerClassChain_RequiresDefViewAboveHost()
    {
        Assert.IsFalse(ExplorerInlineSearchSupport.IsTriggerClassChain(["ToolbarWindow32", "CabinetWClass"], isDesktop: false));
        Assert.IsFalse(ExplorerInlineSearchSupport.IsTriggerClassChain(["SysListView32", "Progman"], isDesktop: true));
        Assert.IsFalse(ExplorerInlineSearchSupport.IsTriggerClassChain([], isDesktop: true));
    }
}
