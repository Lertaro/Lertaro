using Lertaro.Core;
using Lertaro.PluginSdk.Abstractions.Plugins;
using Lertaro.PluginSdk.Services;

namespace Lertaro.Plugins.Everything.Tests;

[TestClass]
[DoNotParallelize]
public sealed class EverythingPluginTests
{
    [TestInitialize]
    public void Initialize() => Reset();

    [TestCleanup]
    public void Cleanup() => Reset();

    private static void Reset()
    {
        PluginSettingsService.GetSettingFunc = null;
        PluginSettingsService.IsComponentEnabledFunc = null;
        ExclusionRuleSet.InvalidateCache();
    }

    [TestMethod]
    public void Disabled_BothProvidersStopBeforeReadingSearchSettings()
    {
        var requests = new List<string>();
        PluginSettingsService.GetSettingFunc = (_, key, fallback) =>
        {
            requests.Add(key);
            return fallback;
        };
        var plugin = new EverythingPlugin();
        Assert.IsFalse(plugin.SupportsInlineSearch);
        Assert.IsEmpty(plugin.GetInstantResults("test"));
        Assert.IsEmpty(plugin.GetFileResults("test", 5));
        CollectionAssert.AreEqual(new[] { "EnableSearch", "EnableSearch" }, requests);
    }

    [TestMethod]
    public void BothProviders_SkipEnabledCommandArguments()
    {
        var requests = new List<string>();
        PluginSettingsService.GetSettingFunc = (_, key, fallback) =>
        {
            requests.Add(key);
            return key switch
            {
                "EnableSearch" => true,
                "Commands" => new[] { new { Keyword = "lookup", Enabled = true } },
                _ => fallback
            };
        };
        PluginSettingsService.IsComponentEnabledFunc = (_, _, _) => true;
        var plugin = new EverythingPlugin();
        Assert.IsEmpty(plugin.GetInstantResults("lookup sample"));
        CollectionAssert.AreEqual(new[] { "EnableSearch", "Commands" }, requests);
        requests.Clear();
        Assert.IsEmpty(plugin.GetFileResults("lookup sample", 5));
        CollectionAssert.AreEqual(new[] { "EnableSearch", "Commands" }, requests);
    }

    [TestMethod]
    [DataRow("abc", true)]
    [DataRow("ab", false)]
    [DataRow("123456789012345678901234567890123", false)]
    [DataRow("ext:txt", false)]
    [DataRow("a b", false)]
    [DataRow("a*b", false)]
    public void CanAbbreviate_OnlyShortPlainTerms(string query, bool expected) =>
        Assert.AreEqual(expected, EverythingPlugin.CanAbbreviate(query));

    private static InstantResultItem FileHit(string name) =>
        new() { Title = name, ActionArgument = @"D:\Work\" + name, ResultKind = "File" };

    private static SearchOptions WithRules() => new()
    {
        Rules = ExclusionRuleSet.From(new UserSettings
        {
            IndexRules =
            [
                new() { Pattern = "skip*", Effect = IndexRuleEffect.Exclude },
                new() { Pattern = "pinned*", Effect = IndexRuleEffect.High, AlwaysTop = true },
                new() { Pattern = "low*", Effect = IndexRuleEffect.Low },
            ]
        })
    };

    [TestMethod]
    public void Order_PinsLeadAndExcludedHitsNeverUseTheLimit()
    {
        var rows = new[] { FileHit("skip.txt"), FileHit("low.txt"), FileHit("item.txt"), FileHit("pinned.txt") };
        var result = EverythingPlugin.Order(rows, "txt", 2, WithRules(), quick: false, plain: true);
        CollectionAssert.AreEqual(new[] { "pinned.txt", "item.txt" }, result.Select(r => r.Title).ToArray());
    }

    [TestMethod]
    public void Order_DisablingPrioritiesOrUsingExplicitSortPreservesExclusions()
    {
        var rows = new[] { FileHit("skip.txt"), FileHit("low.txt"), FileHit("pinned.txt") };
        var options = WithRules();
        var sorted = EverythingPlugin.Order(rows, "sort:name", 5, options, quick: false, plain: false);
        var unranked = EverythingPlugin.Order(rows, "txt", 5, options with { Prioritize = false }, quick: false, plain: true);
        CollectionAssert.AreEqual(new[] { rows[1], rows[2] }, sorted);
        CollectionAssert.AreEqual(sorted, unranked);
    }

    [TestMethod]
    public void Order_QuickExactMatchesBeatPrefixesAndBreakTiesByType()
    {
        var folder = new InstantResultItem { Title = "item", ActionArgument = @"D:\item", ResultKind = "Directory" };
        var rows = new[] { FileHit("items.txt"), FileHit("item.txt"), folder };
        var options = new SearchOptions { FoldersFirst = true };
        var result = EverythingPlugin.Order(rows, "item", 3, options, quick: true, plain: true);
        CollectionAssert.AreEqual(new[] { folder, rows[1], rows[0] }, result);
    }
}
