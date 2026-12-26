using Lertaro.Core;
using Lertaro.PluginSdk.Services;

namespace Lertaro.Plugins.Everything.Tests;

[TestClass]
[DoNotParallelize]
public sealed class SearchOptionsTests
{
    [TestInitialize]
    public void Initialize() => Reset();

    [TestCleanup]
    public void Cleanup() => Reset();

    private static void Reset()
    {
        PluginSettingsService.GetSettingFunc = null;
        ExclusionRuleSet.InvalidateCache();
    }

    [TestMethod]
    public void Read_ClampsLimitsAndRespectsHostPreferences()
    {
        PluginSettingsService.GetSettingFunc = (_, key, fallback) => key switch
        {
            "Instance" => "Alpha",
            "QuickLimit" => 99,
            "FullLimit" => -2,
            "MatchPath" => "On",
            "MatchCase" => "Off",
            "Roots" => new List<string> { "D", "D:", @"d:\", @"E:\Work Files" },
            _ => fallback
        };
        var options = SearchOptions.Read(new UserSettings
        {
            EnableHistory = false,
            EnableFuzzyMatch = false,
            ResultTypeOrder = ["__builtin::Folders", "__builtin::Files"]
        });
        Assert.AreEqual("1.5a", options.Instance);
        Assert.AreEqual(50, options.QuickLimit);
        Assert.AreEqual(1, options.FullLimit);
        Assert.IsTrue(options.FoldersFirst);
        Assert.IsTrue(options.MatchPath);
        Assert.IsFalse(options.MatchCase);
        Assert.IsFalse(options.ByUsage);
        Assert.IsFalse(options.Fuzzy);
        Assert.HasCount(2, options.Roots);
        Assert.AreEqual("<\"D:\\\"|\"E:\\Work Files\\\"> <a|b>", options.Scope("a|b"));
    }

    [TestMethod]
    public void Scope_FiltersAgainAfterQueryAndHonorsPathBoundaries()
    {
        var options = new SearchOptions { Kind = "Directory", Roots = [SearchOptions.NormalizeRoot("D:/work")] };
        Assert.AreEqual("folder: <\"D:\\work\\\"> <a|b>", options.Scope("a|b"));
        Assert.IsTrue(options.Allows(@"d:\WORK\a", true));
        Assert.IsFalse(options.Allows(@"d:\workshop\a", true));
        Assert.IsFalse(options.Allows(@"d:\work\a", false));
    }

    [TestMethod]
    [DataRow("relative")]
    [DataRow(@"C:\work|D:\")]
    [DataRow(@"C:\*")]
    [DataRow(@"\\server\share")]
    public void Scope_InvalidOnlyListNeverExpandsToEntireIndex(string text)
    {
        var options = new SearchOptions { Roots = [SearchOptions.NormalizeRoot(text)] };
        Assert.AreEqual("", options.Scope("item"));
        Assert.IsFalse(options.Allows(@"C:\item", false));
    }

    [TestMethod]
    public void Scope_DefaultLeavesExpressionsIntact()
    {
        var options = new SearchOptions();
        Assert.AreEqual("ext:pdf a|b", options.Scope("ext:pdf a|b"));
        Assert.AreEqual("file: <a|b>", (options with { Kind = "File" }).Scope("a|b"));
    }
}
