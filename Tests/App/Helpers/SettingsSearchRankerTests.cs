using Lertaro.App.Helpers;

namespace Lertaro.App.Tests.Helpers;

[TestClass]
public sealed class SettingsSearchRankerTests
{
    [TestMethod]
    public void Rank_EmptyOrWhitespaceQuery_ReturnsEmpty()
    {
        var entries = new[]
        {
            new SettingsSearchResultItem("Startup", "General", "General", null)
        };

        Assert.IsEmpty(SettingsSearchRanker.Rank("", entries));
        Assert.IsEmpty(SettingsSearchRanker.Rank("   ", entries));
    }

    [TestMethod]
    public void Rank_OrdersLabelAheadOfAliasAheadOfBreadcrumbAheadOfDescription()
    {
        var descHit = new SettingsSearchResultItem("Other", "System", "General", null, Description: "Controls portable app folders");
        var breadcrumbHit = new SettingsSearchResultItem("Folders", "Portable Apps", "Plugins", null);
        var aliasHit = new SettingsSearchResultItem("Custom App Folders", "Plugins", "Plugins", null, Aliases: "portable green exe");
        var labelHit = new SettingsSearchResultItem("Portable Mode", "General", "General", null);

        var ranked = SettingsSearchRanker.Rank("portable", [descHit, breadcrumbHit, aliasHit, labelHit]);

        Assert.HasCount(4, ranked);
        Assert.AreEqual("Portable Mode", ranked[0].Label);
        Assert.IsNull(ranked[0].MatchedAlias);
        Assert.AreEqual("Custom App Folders", ranked[1].Label);
        Assert.AreEqual("portable", ranked[1].MatchedAlias);
        Assert.AreEqual("Folders", ranked[2].Label);
        Assert.AreEqual("Other", ranked[3].Label);
    }

    [TestMethod]
    public void Rank_MatchesColloquialAliasAndSurfacesMatchedToken()
    {
        var entry = new SettingsSearchResultItem(
            "快捷方式文件夹列表",
            "插件 › 核心功能扩展插件 › 配置",
            "Plugins",
            null,
            Aliases: "便携软件 绿色软件 exe");

        var ranked = SettingsSearchRanker.Rank("便携软件", [entry]);

        Assert.HasCount(1, ranked);
        Assert.AreEqual("便携软件", ranked[0].MatchedAlias);
    }

    [TestMethod]
    public void Rank_MultiWordQuery_MatchesAcrossBreadcrumbAndLabel()
    {
        var entry = new SettingsSearchResultItem(
            "监测文件夹白名单",
            "插件 › 内容搜索 › 配置",
            "Plugins",
            null);

        var ranked = SettingsSearchRanker.Rank("内容 文件夹", [entry]);

        Assert.HasCount(1, ranked);
        Assert.AreEqual("监测文件夹白名单", ranked[0].Label);
    }
}
