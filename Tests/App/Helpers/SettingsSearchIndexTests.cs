using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using Lertaro.App.Helpers;

namespace Lertaro.App.Tests.Helpers;

// SettingsSearchIndex is hand-curated: nothing generates it from the pages, so a setting becomes
// searchable only if someone remembers to add a line for it. That is a step easy to skip, and skipping
// it fails silently -- the setting works, it just cannot be found from the search box, which nobody
// notices until they go looking for that one setting.
//
// The x:Name anchors in the settings XAML are the closest thing to a manifest of "rows a search result
// can point at", so these pin the index against them. Source-scanning rather than driving the real
// window, in the same spirit as Tests/App/Views/QuickSearchWindow/StayOpenGateTests: the reveal itself
// needs a live visual tree, but the bookkeeping that feeds it does not.
[TestClass]
public sealed class SettingsSearchIndexTests
{
    [TestMethod]
    public void EverySettingsRowAnchorIsReachableFromTheSearchIndex()
    {
        var indexed = IndexedAnchors();
        var missing = new List<string>();

        foreach (var file in SettingsXamlFiles())
        {
            foreach (Match match in Regex.Matches(File.ReadAllText(file), @"x:Name=""(Row[A-Za-z0-9_]*)"""))
            {
                var anchor = match.Groups[1].Value;
                if (!indexed.Contains(anchor))
                    missing.Add($"{anchor} ({Path.GetFileName(file)})");
            }
        }

        // A Row anchor exists so a search result can land on it. If one is genuinely not a searchable
        // setting, the fix is to drop the anchor rather than to leave it looking indexed.
        Assert.IsEmpty(missing,
            "these settings rows are anchored in XAML but no index entry points at them, so they cannot "
            + "be found from the settings search box: " + string.Join(", ", missing));
    }

    [TestMethod]
    public void NoIndexEntryPointsAtAnAnchorThatNoLongerExists()
    {
        var anchors = SettingsXamlFiles()
            .SelectMany(f => Regex.Matches(File.ReadAllText(f), @"x:Name=""(Row[A-Za-z0-9_]*)""")
                .Select(m => m.Groups[1].Value))
            .ToHashSet(StringComparer.Ordinal);

        // The other direction, and the quieter failure of the two: a renamed or deleted row leaves an
        // entry that still matches the query and still switches sections, then reveals nothing at all.
        var dangling = IndexedAnchors().Where(a => !anchors.Contains(a)).ToList();

        Assert.IsEmpty(dangling,
            "these index entries name a row that no settings page declares any more: "
            + string.Join(", ", dangling));
    }

    [TestMethod]
    public void TheFontSizeSettingIsSearchable()
    {
        var entry = SettingsSearchIndex.Entries.SingleOrDefault(e => e.LabelKey == "Appearance_FontSizeGroupTitle");

        Assert.IsNotNull(entry, "the UI font size setting has no search index entry");
        Assert.AreEqual("Appearance", entry!.Section);
        Assert.AreEqual("RowUiFontSize", entry.TargetElementName);
    }

    [TestMethod]
    public void TheQuickWindowPositionLockIsSearchable()
    {
        var entry = SettingsSearchIndex.Entries.SingleOrDefault(e => e.LabelKey == "General_LayoutLockPosition");

        Assert.IsNotNull(entry, "the position lock has no search index entry");
        Assert.AreEqual("Windows", entry!.Section);
        Assert.AreEqual("TabLayout/RowLayoutLockPosition", entry.TargetElementName);
    }

    [TestMethod]
    public void TheFullWindowSingleInstanceSettingIsSearchable()
    {
        var entry = SettingsSearchIndex.Entries.SingleOrDefault(e => e.LabelKey == "General_SearchWindowSingleInstance");

        Assert.IsNotNull(entry, "the full-window single-instance setting has no search index entry");
        Assert.AreEqual("TabSearchWindow/RowSearchWindowSingleInstance", entry!.TargetElementName);
    }

    [TestMethod]
    public void TheCloseOnRepeatHotkeySettingIsSearchable()
    {
        var entry = SettingsSearchIndex.Entries.SingleOrDefault(e => e.LabelKey == "General_SearchWindowCloseOnRepeatHotkey");

        Assert.IsNotNull(entry, "the close-on-repeat-hotkey setting has no search index entry");
        Assert.AreEqual("TabSearchWindow/RowSearchWindowCloseOnRepeatHotkey", entry!.TargetElementName);
        Assert.IsNotNull(entry.Activate, "the entry does not select the Full Search Window tab");
    }

    [TestMethod]
    public void TheExplorerTabsSettingIsSearchable()
    {
        var entry = SettingsSearchIndex.Entries.SingleOrDefault(e => e.LabelKey == "General_OpenFoldersInNewExplorerTabs");

        Assert.IsNotNull(entry, "the Explorer-tabs setting has no search index entry");
        Assert.AreEqual("TabInlineSearch/RowOpenFoldersInNewExplorerTabs", entry!.TargetElementName);
    }

    [TestMethod]
    public void TheInlineCardWidthSettingIsSearchable()
    {
        var entry = SettingsSearchIndex.Entries.SingleOrDefault(e => e.LabelKey == "General_InlineSearchWindowWidth");

        Assert.IsNotNull(entry, "the inline card's width setting has no search index entry");
        Assert.AreEqual("TabInlineSearch/RowInlineSearchWidth", entry!.TargetElementName);
    }

    [TestMethod]
    public void TheInlineCardRowCountSettingIsSearchable()
    {
        var entry = SettingsSearchIndex.Entries.SingleOrDefault(e => e.LabelKey == "General_InlineSearchWindowMaxRows");

        Assert.IsNotNull(entry, "the inline card's row count setting has no search index entry");
        Assert.AreEqual("TabInlineSearch/RowInlineSearchMaxRows", entry!.TargetElementName);
    }

    [TestMethod]
    public void TheInlineCardDialogRowCountSettingIsSearchable()
    {
        var entry = SettingsSearchIndex.Entries.SingleOrDefault(e => e.LabelKey == "General_InlineSearchDialogMaxRows");

        Assert.IsNotNull(entry, "the inline card's file-dialog row count setting has no search index entry");
        Assert.AreEqual("TabInlineSearch/RowInlineSearchDialogMaxRows", entry!.TargetElementName);
    }

    [TestMethod]
    public void ThePluginRuntimeStatusTabIsSearchable()
    {
        var entry = SettingsSearchIndex.Entries.SingleOrDefault(e => e.LabelKey == "Plugins_TabRuntimeStatus");

        Assert.IsNotNull(entry, "the plugin runtime status tab has no search index entry");
        Assert.AreEqual("Plugins", entry!.Section);
        Assert.AreEqual("TabRuntimeStatus", entry.TargetElementName);
        Assert.IsNotNull(entry.Activate, "the plugin runtime status tab does not select itself");
    }

    [TestMethod]
    public void ThePluginManagementTabIsSearchable()
    {
        var entry = SettingsSearchIndex.Entries.SingleOrDefault(e => e.LabelKey == "Plugins_TabManagement");

        Assert.IsNotNull(entry, "the plugin management tab has no search index entry");
        Assert.AreEqual("Plugins", entry!.Section);
        Assert.AreEqual("TabManagement", entry.TargetElementName);
        Assert.IsNotNull(entry.Activate, "the plugin management tab does not select itself");
    }

    [TestMethod]
    public void TheStayOpenHotkeyIsSearchable()
    {
        var entry = SettingsSearchIndex.Entries.SingleOrDefault(e => e.LabelKey == "Hotkeys_StayOpen");

        Assert.IsNotNull(entry, "the stay-open hotkey has no search index entry");
        Assert.AreEqual("Hotkeys", entry!.Section);
        Assert.AreEqual("TabGlobal/RowStayOpen", entry.TargetElementName);
    }

    [TestMethod]
    public void TheQuickLaunchItemsTitleSelectsTheItemsSubsection()
    {
        var entry = SettingsSearchIndex.Entries.SingleOrDefault(e => e.LabelKey == "QuickLaunch_ItemsTitle");

        Assert.IsNotNull(entry, "the quick-launch items title has no search index entry");
        Assert.IsNotNull(entry!.Activate, "the quick-launch items title does not select its subsection");
        Assert.AreEqual("TabQuickLaunch/RowQuickLaunchItemsTitle", entry.TargetElementName);
    }

    [TestMethod]
    public void TheQuickLaunchShortcutBadgeSettingTargetsItsCheckbox()
    {
        var entry = SettingsSearchIndex.Entries.SingleOrDefault(e => e.LabelKey == "QuickLaunch_ShowShortcutBadges");

        Assert.IsNotNull(entry, "the quick-launch shortcut badge setting has no search index entry");
        Assert.AreEqual("TabQuickLaunch/RowQuickLaunchShowShortcutBadges", entry.TargetElementName);
    }

    [TestMethod]
    public void TheQuickLaunchSourceTitleSelectsTheSourcesSubsection()
    {
        var entry = SettingsSearchIndex.Entries.SingleOrDefault(e => e.LabelKey == "QuickLaunch_SourceTitle");

        Assert.IsNotNull(entry, "the quick-launch source title has no search index entry");
        Assert.IsNotNull(entry!.Activate, "the quick-launch source title does not select its subsection");
        Assert.AreEqual("TabQuickLaunch/RowQuickLaunchSourceTitle", entry.TargetElementName);
    }

    [TestMethod]
    public void TranslationFiles_ContainNoLegacySettingsPaths()
    {
        var legacyPatterns = new[]
        {
            "设置 → 通用",
            "Settings → General",
            "設定 → 一般",
            "설정 → 일반",
            "Ajustes → General",
            "Configuración → General",
            "插件 → 核心功能扩展插件 →",
            "Plugins → Core Extensions →",
            "外掛 → 核心功能擴充外掛 →",
            "プラグイン → コア機能拡張 →",
            "플러그인 → 핵심 기능 확장 →",
            "Complementos → Extensiones principales →"
        };

        var violations = new List<string>();
        foreach (var file in AppTranslationFiles())
        {
            var text = File.ReadAllText(file);
            foreach (var pattern in legacyPatterns)
            {
                if (text.Contains(pattern, StringComparison.Ordinal))
                    violations.Add($"{Path.GetFileName(Path.GetDirectoryName(file))}: '{pattern}'");
            }
        }

        Assert.IsEmpty(violations, "legacy settings paths found in translations: " + string.Join(", ", violations));
    }

    [TestMethod]
    public void AllSevenLocales_ShareIdenticalAppTranslationKeys()
    {
        var files = AppTranslationFiles().ToList();
        Assert.HasCount(7, files);

        var baselinePath = files.Single(f => f.EndsWith(Path.Combine("en-US", "App.json"), StringComparison.OrdinalIgnoreCase));
        var baselineKeys = ReadJsonKeys(baselinePath);
        var diffs = new List<string>();

        foreach (var file in files)
        {
            var locale = Path.GetFileName(Path.GetDirectoryName(file))!;
            var keys = ReadJsonKeys(file);
            var missing = baselineKeys.Except(keys).ToList();
            var extra = keys.Except(baselineKeys).ToList();
            if (missing.Count > 0)
                diffs.Add($"{locale} missing: {string.Join(", ", missing)}");
            if (extra.Count > 0)
                diffs.Add($"{locale} extra: {string.Join(", ", extra)}");
        }

        Assert.IsEmpty(diffs, string.Join(" | ", diffs));
    }

    [TestMethod]
    public void AllSettingsSidebarTags_ResolveToCanonicalSections()
    {
        var settingsWindowXaml = Path.Combine(RepoRoot(), "App", "Views", "Settings", "SettingsWindow.xaml");
        var text = File.ReadAllText(settingsWindowXaml);
        var tags = Regex.Matches(text, @"<ListBoxItem\s+Tag=""([A-Za-z]+)""")
            .Select(m => m.Groups[1].Value)
            .ToList();

        Assert.HasCount(10, tags);
        foreach (var tag in tags)
        {
            var (section, subTab) = Lertaro.App.ViewModels.Settings.SettingsNavigationState.ResolveRoute(tag);
            Assert.AreEqual(tag, section, $"sidebar tag '{tag}' must resolve to itself");
            Assert.IsNull(subTab);
        }
    }

    // Every segment of every reveal path. The paths are "outer/inner" hops resolved one FindName at a
    // time (see SettingsSearchEntry), so a nested anchor only ever appears as a trailing segment.
    private static HashSet<string> IndexedAnchors() =>
        SettingsSearchIndex.Entries
            .Where(e => e.TargetElementName != null)
            .SelectMany(e => e.TargetElementName!.Split('/'))
            .Where(s => s.StartsWith("Row", StringComparison.Ordinal))
            .ToHashSet(StringComparer.Ordinal);

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "AGENTS.md")))
            dir = dir.Parent;
        Assert.IsNotNull(dir, "could not locate the repository root");
        return dir!.FullName;
    }

    private static IEnumerable<string> AppTranslationFiles()
    {
        var translationsDir = Path.Combine(RepoRoot(), "Plugins", "CoreExtensions", "Resources", "Translations");
        return Directory.EnumerateFiles(translationsDir, "App.json", SearchOption.AllDirectories);
    }

    private static HashSet<string> ReadJsonKeys(string path)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        return doc.RootElement.EnumerateObject().Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
    }

    private static IEnumerable<string> SettingsXamlFiles()
    {
        var settings = Path.Combine(RepoRoot(), "App", "Views", "Settings");
        Assert.IsTrue(Directory.Exists(settings), $"expected the settings pages at {settings}");
        return Directory.EnumerateFiles(settings, "*.xaml", SearchOption.AllDirectories);
    }
}
