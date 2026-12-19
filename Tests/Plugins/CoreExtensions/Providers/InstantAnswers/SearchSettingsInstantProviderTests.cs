using Lertaro.PluginSdk.Services;
using Lertaro.Plugins.CoreExtensions.Providers.InstantAnswers;

namespace Lertaro.Plugins.CoreExtensions.Tests.Providers.InstantAnswers;

// SettingsSearchService.GetEntriesFunc, SettingsWindowService.ShowEntryFunc, and
// PluginSettingsService.GetSettingFunc are shared static
// delegates, and this provider also caches the resolved trigger word in a private static field --
// [DoNotParallelize] plus resetting everything (including busting the cache via NotifySettingChanged)
// keeps tests in this class from racing on any of that.
[TestClass]
[DoNotParallelize]
public sealed class SearchSettingsInstantProviderTests
{
    private const string PluginId = "Lertaro.Plugins.CoreExtensions";

    [TestInitialize]
    public void Reset()
    {
        PluginSettingsService.GetSettingFunc = null;
        FuzzyMatchService.IsMatchFunc = null;
        FuzzyMatchService.GetMatchScoreFunc = null;
        SettingsWindowService.ShowEntryFunc = null;
        SettingsWindowService.ShowWindowFunc = null;
        PluginSettingsService.NotifySettingChanged(PluginId, "SearchSettingsTrigger"); // busts the cached trigger word
        SettingsSearchService.GetEntriesFunc = () => Array.Empty<SettingsSearchEntryInfo>();
        SettingsSearchService.SearchFunc = null;
    }

    [TestCleanup]
    public void Cleanup()
    {
        FuzzyMatchService.IsMatchFunc = null;
        FuzzyMatchService.GetMatchScoreFunc = null;
        SettingsWindowService.ShowEntryFunc = null;
        SettingsWindowService.ShowWindowFunc = null;
        SettingsSearchService.SearchFunc = null;
    }

    private static void ConfigureEntries(params SettingsSearchEntryInfo[] entries) =>
        SettingsSearchService.GetEntriesFunc = () => entries;

    [TestMethod]
    public void GetInstantResults_QueryWithoutTriggerPrefix_ReturnsNothing()
    {
        ConfigureEntries(new SettingsSearchEntryInfo("Dark mode", "Appearance", 0));

        Assert.IsEmpty(new SearchSettingsInstantProvider().GetInstantResults("dark"));
    }

    [TestMethod]
    public void GetInstantResults_TriggerWithNoTerm_ListsEveryEntry()
    {
        ConfigureEntries(
            new SettingsSearchEntryInfo("Dark mode", "Appearance", 0),
            new SettingsSearchEntryInfo("Hotkeys", "General", 1));

        var results = new SearchSettingsInstantProvider().GetInstantResults("set ").ToList();

        Assert.HasCount(2, results);
    }

    [TestMethod]
    public void GetInstantResults_TriggerWithNoTerm_CapsBrowseAllAtQuickSearchDisplayLimit()
    {
        ConfigureEntries(Enumerable.Range(0, 200)
            .Select(index => new SettingsSearchEntryInfo($"Setting {index}", "Appearance", index))
            .ToArray());

        var results = new SearchSettingsInstantProvider().GetInstantResults("set ").ToList();

        Assert.HasCount(50, results);
    }

    [TestMethod]
    public void GetInstantResults_TriggerIsCaseInsensitive()
    {
        ConfigureEntries(new SettingsSearchEntryInfo("Dark mode", "Appearance", 0));

        Assert.HasCount(1, new SearchSettingsInstantProvider().GetInstantResults("SET ").ToList());
    }

    [TestMethod]
    public void GetInstantResults_FilteredQuery_ReturnsAllMatchingEntries()
    {
        FuzzyMatchService.IsMatchFunc = (_, _) => true;
        ConfigureEntries(Enumerable.Range(0, 12)
            .Select(index => new SettingsSearchEntryInfo($"Dark mode {index}", "Appearance", index))
            .ToArray());

        var results = new SearchSettingsInstantProvider().GetInstantResults("set dark").ToList();

        Assert.HasCount(12, results);
    }

    [TestMethod]
    public void GetInstantResults_FilteredQuery_SortsByMatchScore()
    {
        FuzzyMatchService.IsMatchFunc = (_, _) => true;
        FuzzyMatchService.GetMatchScoreFunc = (text, _) => text == "Best match" ? 1.0 : 0.25;
        ConfigureEntries(
            new SettingsSearchEntryInfo("Weak match", "Appearance", 0),
            new SettingsSearchEntryInfo("Best match", "Appearance", 1));

        var results = new SearchSettingsInstantProvider().GetInstantResults("set match").ToList();

        Assert.HasCount(2, results);
        Assert.AreEqual("Best match", results[0].Title);
    }

    [TestMethod]
    public void GetInstantResults_SelectionNotifiesHostWithEntry()
    {
        ConfigureEntries(new SettingsSearchEntryInfo("Dark mode", "Appearance", 42));
        SettingsSearchEntryInfo? selected = null;
        SettingsWindowService.ShowEntryFunc = entry =>
        {
            selected = entry;
            return true;
        };

        var result = new SearchSettingsInstantProvider().GetInstantResults("set ").Single();

        result.OnExecute?.Invoke();
        Assert.IsNotNull(selected);
        Assert.AreEqual(42, selected.Index);
        Assert.AreEqual("None", result.ActionType);
        Assert.IsEmpty(result.ActionArgument);
        Assert.AreEqual("Dark mode", result.Title);
        Assert.AreEqual("Appearance", result.Description);
    }

    [TestMethod]
    public void GetHighlightMask_QueryWithoutTriggerPrefix_ReturnsNull() =>
        Assert.IsNull(new SearchSettingsInstantProvider().GetHighlightMask("Dark mode", "dark"));

    [TestMethod]
    public void GetHighlightMask_TriggerWithNoTerm_ReturnsAllFalseMask()
    {
        var mask = new SearchSettingsInstantProvider().GetHighlightMask("Dark mode", "set ");

        Assert.IsNotNull(mask);
        Assert.IsTrue(mask.All(b => !b));
    }

    // The host strips the word off the file search with TriggerWord's rule, and this provider decides what
    // to show with the same one -- so a full-width space (what a Chinese IME emits in full-width mode) has
    // to count as a separator on BOTH sides, or the word disappears from the search and the settings rows
    // never appear beside it.
    [TestMethod]
    public void GetInstantResults_FullWidthSeparator_FiltersOnTheTerm()
    {
        FuzzyMatchService.IsMatchFunc = (term, text) => text.Contains(term, StringComparison.OrdinalIgnoreCase);
        ConfigureEntries(
            new SettingsSearchEntryInfo("界面语言", "通用", 0),
            new SettingsSearchEntryInfo("快捷键", "通用", 1));

        var results = new SearchSettingsInstantProvider().GetInstantResults("set　界面").ToList();

        Assert.HasCount(1, results);
        Assert.AreEqual("界面语言", results[0].Title);
    }

    [TestMethod]
    public void GetInstantResults_WhenHostSearchFuncWired_DelegatesToHostAndShowsMatchedAlias()
    {
        string? capturedQuery = null;
        SettingsSearchService.SearchFunc = query =>
        {
            capturedQuery = query;
            return
            [
                new SettingsSearchEntryInfo(
                    "自定义应用搜索文件夹",
                    "搜索与排序 › 应用来源",
                    7,
                    Aliases: "便携软件 绿色软件",
                    MatchedAlias: "便携软件")
            ];
        };

        var results = new SearchSettingsInstantProvider().GetInstantResults("set 便携软件").ToList();

        Assert.AreEqual("便携软件", capturedQuery);
        Assert.HasCount(1, results);
        Assert.AreEqual("自定义应用搜索文件夹", results[0].Title);
        Assert.AreEqual("搜索与排序 › 应用来源 · 便携软件", results[0].Description);
    }

    // "set" on its own is still a legitimate search for that text, so it must not put every settings row on
    // screen; the browse-all view starts at the separator.
    [TestMethod]
    public void GetInstantResults_BareTriggerWord_ReturnsNothing()
    {
        ConfigureEntries(new SettingsSearchEntryInfo("界面语言", "通用", 0));

        Assert.IsEmpty(new SearchSettingsInstantProvider().GetInstantResults("set"));
    }

    [TestMethod]
    public void GetInstantResults_MatchesAliasesBreadcrumbAndDescriptionInPriorityOrder()
    {
        FuzzyMatchService.IsMatchFunc = (term, text) => text.Contains(term, StringComparison.OrdinalIgnoreCase);
        FuzzyMatchService.GetMatchScoreFunc = (_, _) => 0.5;
        ConfigureEntries(
            new SettingsSearchEntryInfo("Other", "System", 0, Description: "Supports portable apps"),
            new SettingsSearchEntryInfo("Folders", "Portable", 1),
            new SettingsSearchEntryInfo("Custom App Folders", "Plugins", 2, Aliases: "portable green exe"),
            new SettingsSearchEntryInfo("Portable Mode", "General", 3));

        var results = new SearchSettingsInstantProvider().GetInstantResults("set portable").ToList();

        Assert.HasCount(4, results);
        Assert.AreEqual("Portable Mode", results[0].Title);
        Assert.AreEqual("Custom App Folders", results[1].Title);
        Assert.AreEqual("Folders", results[2].Title);
        Assert.AreEqual("Other", results[3].Title);
    }
}
