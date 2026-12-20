using Lertaro.PluginSdk.Services;
using Lertaro.Plugins.CoreExtensions.InlineSearch;

namespace Lertaro.Plugins.CoreExtensions.Tests.InlineSearch;

[TestClass]
[DoNotParallelize]
public sealed class ExplorerInlineSearchAdapterTests
{
    [TestMethod]
    public void CanHandle_MatchesExplorerFolderWindowsAndDesktopByDefault()
    {
        var adapter = new ExplorerInlineSearchAdapter();

        Assert.IsTrue(adapter.IsFileExplorer);
        Assert.IsTrue(adapter.CanHandle(IntPtr.Zero, "CabinetWClass", "explorer"));
        Assert.IsTrue(adapter.CanHandle(IntPtr.Zero, "cabinetwclass", "EXPLORER"));
        Assert.IsTrue(adapter.CanHandle(IntPtr.Zero, "Progman", "explorer"));
        Assert.IsTrue(adapter.CanHandle(IntPtr.Zero, "WorkerW", "explorer"));
        Assert.IsFalse(adapter.CanHandle(IntPtr.Zero, "CabinetWClass", "dopus"));
        Assert.IsFalse(adapter.CanHandle(IntPtr.Zero, "", "explorer"));
    }

    [TestMethod]
    [DataRow("Progman")]
    [DataRow("WorkerW")]
    public void DesktopToggle_AffectsOnlyDesktopAndTakesEffectOnTheSameAdapter(string desktopClass)
    {
        var adapter = new ExplorerInlineSearchAdapter();
        string[] desktop = ["SysListView32", "SHELLDLL_DefView", desktopClass];
        var original = PluginSettingsService.GetSettingFunc;
        try
        {
            var enabled = false;
            PluginSettingsService.GetSettingFunc = (plugin, key, fallback) =>
                plugin == "Lertaro.Plugins.CoreExtensions" && key == "InlineSearchEnableDesktop" ? enabled : fallback;

            Assert.IsTrue(adapter.CanRecognizeHost(IntPtr.Zero, desktopClass, "explorer"));
            Assert.IsFalse(adapter.CanHandle(IntPtr.Zero, desktopClass, "explorer"));
            Assert.IsFalse(ExplorerInlineSearchAdapter.IsTriggerClassChain(desktop));
            Assert.IsTrue(adapter.CanHandle(IntPtr.Zero, "CabinetWClass", "explorer"));
            Assert.IsTrue(ExplorerInlineSearchAdapter.IsTriggerClassChain(["SHELLDLL_DefView", "CabinetWClass"]));

            enabled = true;
            Assert.IsTrue(adapter.CanHandle(IntPtr.Zero, desktopClass, "explorer"));
            Assert.IsTrue(ExplorerInlineSearchAdapter.IsTriggerClassChain(desktop));
            Assert.IsFalse(adapter.CanHandle(IntPtr.Zero, desktopClass, "other"));
        }
        finally
        {
            PluginSettingsService.GetSettingFunc = original;
        }
    }

    [TestMethod]
    public void IsTriggerClassChain_RequiresDefViewInsideASupportedHost()
    {
        Assert.IsFalse(ExplorerInlineSearchAdapter.IsTriggerClassChain(["ToolbarWindow32", "CabinetWClass"]));
        Assert.IsFalse(ExplorerInlineSearchAdapter.IsTriggerClassChain(["SysListView32", "Progman"]));
        Assert.IsFalse(ExplorerInlineSearchAdapter.IsTriggerClassChain(["SHELLDLL_DefView"]));
        Assert.IsFalse(ExplorerInlineSearchAdapter.IsTriggerClassChain([]));
    }

    [TestMethod]
    public void ShouldDeferDirectOpenToApp_DefersDesktopItems()
    {
        Assert.IsTrue(ExplorerInlineSearchAdapter.ShouldDeferDirectOpenToApp(true, false, true));
        Assert.IsTrue(ExplorerInlineSearchAdapter.ShouldDeferDirectOpenToApp(true, true, false));
    }

    [TestMethod]
    public void ShouldDeferDirectOpenToApp_DefersFilesWhenAlwaysOpenIsEnabled() => Assert.IsTrue(ExplorerInlineSearchAdapter.ShouldDeferDirectOpenToApp(false, false, true));

    [TestMethod]
    public void ShouldDeferDirectOpenToApp_KeepsExplorerNavigationInTheHook()
    {
        Assert.IsFalse(ExplorerInlineSearchAdapter.ShouldDeferDirectOpenToApp(false, true, true));
        Assert.IsFalse(ExplorerInlineSearchAdapter.ShouldDeferDirectOpenToApp(false, false, false));
    }
}
