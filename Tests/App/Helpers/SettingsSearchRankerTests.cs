using Lertaro.App.Helpers;
using Lertaro.PluginSdk.Services;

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

    [TestMethod]
    public void Rank_MultiWordQuery_MatchesAcrossAliasAndLabel()
    {
        var entry = new SettingsSearchResultItem(
            "监测文件夹",
            "索引与正文搜索 › 内容搜索",
            "Index",
            null,
            Aliases: "正文 全文 pdf word");

        var ranked = SettingsSearchRanker.Rank("pdf 文件夹", [entry]);

        Assert.HasCount(1, ranked);
        Assert.AreEqual("监测文件夹", ranked[0].Label);
        Assert.AreEqual("pdf", ranked[0].MatchedAlias);
    }

    [TestMethod]
    public void RankSdkEntries_MirrorsTierOrderAndSurfacesMatchedAlias()
    {
        var entries = new[]
        {
            new SettingsSearchEntryInfo("Other", "System", 0, Description: "Manage portable paths"),
            new SettingsSearchEntryInfo("Custom App Folders", "Search › App Sources", 1, Aliases: "便携软件 portable exe"),
            new SettingsSearchEntryInfo("Portable Mode", "System", 2)
        };

        var ranked = SettingsSearchRanker.RankSdkEntries("portable", entries);

        Assert.HasCount(3, ranked);
        Assert.AreEqual("Portable Mode", ranked[0].Label);
        Assert.AreEqual("", ranked[0].MatchedAlias);
        Assert.AreEqual("Custom App Folders", ranked[1].Label);
        Assert.AreEqual("portable", ranked[1].MatchedAlias);
        Assert.AreEqual("Other", ranked[2].Label);
    }

    [TestMethod]
    public void Rank_RegexTimeout_ClearsPartialResultsAndSetsTimedOutFlag()
    {
        var entries = new[]
        {
            new SettingsSearchResultItem("aaaa", "Search", "Search", null),
            new SettingsSearchResultItem(new string('a', 35) + "!", "Search", "Search", null)
        };

        // Lookahead forces the backtracking engine, triggering SearchRegexTimeoutException on the second entry.
        var ranked = SettingsSearchRanker.Rank("/^(?=(a+)+$)/", entries, out var timedOut);

        Assert.IsTrue(timedOut);
        Assert.IsEmpty(ranked);

        var sdkEntries = new[]
        {
            new SettingsSearchEntryInfo("aaaa", "Search", 0),
            new SettingsSearchEntryInfo(new string('a', 35) + "!", "Search", 1)
        };
        Assert.IsEmpty(SettingsSearchRanker.RankSdkEntries("/^(?=(a+)+$)/", sdkEntries));
    }
}
