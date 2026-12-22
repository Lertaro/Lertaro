using Lertaro.App.ViewModels.Settings;
using Lertaro.App.ViewModels.Settings.Plugins;
using Lertaro.App.Helpers;
using Lertaro.Core;
using Lertaro.PluginSdk.Abstractions;

namespace Lertaro.App.Tests.Views.Settings;

[TestClass]
public sealed class SettingsWindowSearchExtensionsTests
{
    [TestMethod]
    public void RankSearchResults_PlacesHigherQualityMatchesFirst()
    {
        var entries = new[]
        {
            new SettingsSearchResultItem("a_x_b_x_c", "General", "General", null),
            new SettingsSearchResultItem("abc", "General", "General", null)
        };

        var results = SettingsWindowSearchExtensions.RankSearchResults("abc", entries, out var timedOut);

        Assert.IsFalse(timedOut);
        Assert.HasCount(2, results);
        Assert.AreEqual("abc", results[0].Label);
    }

    [TestMethod]
    public void RankSearchResults_RegexTimeout_DiscardsEarlierMatches()
    {
        var results = SettingsWindowSearchExtensions.RankSearchResults("/^(?=(a+)+$)/",
            [new("aaa", "General", "General", null), new(new string('a', 35) + "!", "General", "General", null)],
            out var timedOut);

        Assert.IsTrue(timedOut);
        Assert.IsEmpty(results);
    }

    [TestMethod]
    public async Task ResolveEntryAsync_ColdWindow_WaitsForLivePluginFields()
    {
        var vm = new SettingsViewModel();
        try
        {
            var field = new PluginConfigFieldViewModel("test", new PluginConfigField
            {
                Key = "Key", LabelKey = "Test field", FieldType = ConfigFieldType.Text
            }, new UserSettings());
            var plugin = new PluginInfoViewModel("Test", "1.0", "Test.dll", "1.0", [], [field]);
            // Supply a deterministic plugin when the scan finishes, even in an empty test directory.
            vm.Plugins.PluginsReordered += () =>
            {
                vm.Plugins.Plugins.Clear();
                vm.Plugins.Plugins.Add(plugin);
            };
            var firstDynamic = SettingsSearchIndex.Entries.Count(entry => entry.IsVisible == null);
            var entry = SettingsWindowSearchExtensions.ResolveEntryAsync(vm, firstDynamic + 1);
            var pageLoad = vm.Plugins.LoadAsync();
            var item = await entry;
            Assert.IsTrue(pageLoad.IsCompletedSuccessfully);
            Assert.AreSame(field, item?.Reveal?.GroupItem);
            item!.Activate!(vm);
            Assert.AreSame(plugin, vm.Plugins.SelectedPlugin);
            Assert.IsTrue(plugin.IsConfigTab);
            Assert.AreSame(pageLoad, vm.Plugins.LoadAsync());
        }
        finally
        {
            vm.Cleanup();
        }
    }

    [TestMethod]
    public async Task ResolveEntryAsync_StaticEntry_SkipsConditionalRowsAndPluginScan()
    {
        var vm = new SettingsViewModel();
        try
        {
            var scanned = false;
            vm.Plugins.PluginsReordered += () => scanned = true;
            var index = SettingsSearchIndex.Entries.Count(entry => entry.IsVisible == null) - 1;
            var item = await SettingsWindowSearchExtensions.ResolveEntryAsync(vm, index);
            Assert.AreEqual(SettingsWindowSearchExtensions.BuildAllEntries(vm, false)[index], item);
            Assert.IsFalse(scanned);
        }
        finally { vm.Cleanup(); }
    }

    [TestMethod]
    public void BuildAllEntries_IncludesPluginConfigFields()
    {
        var settings = new UserSettings();
        var field = new PluginConfigField
        {
            Key = "TestSettingKey",
            LabelKey = "Settings_TestLabelKey",
            GroupKey = "Settings_TestGroupKey",
            FieldType = ConfigFieldType.Text,
            DefaultValue = "defaultVal"
        };

        var configFieldVm = new PluginConfigFieldViewModel("test_plugin", field, settings, () => { });
        var pluginVm = new PluginInfoViewModel(
            name: "TestPlugin",
            version: "1.0.0",
            dllFileName: "TestPlugin.dll",
            sdkVersion: "1.5.0",
            components: new List<PluginComponentViewModel>(),
            configFields: new List<PluginConfigFieldViewModel> { configFieldVm },
            description: "Test plugin description");

        var settingsVm = new SettingsViewModel();
        settingsVm.Plugins.Plugins.Clear();
        settingsVm.Plugins.Plugins.Add(pluginVm);

        var results = SettingsWindowSearchExtensions.BuildAllEntries(vm: settingsVm);
        var targetItem = results.FirstOrDefault(r => r.Label == "Settings_TestLabelKey");

        Assert.IsNotNull(targetItem, "Expected plugin config field label to be indexed.");
        Assert.AreEqual("Plugins", targetItem.Section);
        StringAssert.Contains(targetItem.SectionLabel, "TestPlugin");
        Assert.IsNotNull(targetItem.Reveal, "Expected dynamic reveal metadata for targeting UI element.");
    }

    [TestMethod]
    public void BuildAllEntries_DisabledPluginsReordered_PreservesConfigNavigationIndex()
    {
        var settings = new UserSettings();
        var group = new PluginConfigFieldViewModel("flow", new PluginConfigField
        {
            Key = "MDictGroup",
            LabelKey = "MDict",
            FieldType = ConfigFieldType.Group,
            SubFields = [new PluginConfigField
            {
                Key = "MDict.ActionKeyword", LabelKey = "MDict trigger", GroupKey = "MDict",
                FieldType = ConfigFieldType.Text, DefaultValue = "md"
            }]
        }, settings);
        var files = new PluginInfoViewModel("Files", "1.0", "Files.dll", "1.0",
            [new PluginComponentViewModel("files", PluginComponentType.Action, "Files action", false)], []);
        var flow = new PluginInfoViewModel("Flow", "1.0", "Flow.dll", "1.0",
            [new PluginComponentViewModel("flow", PluginComponentType.InstantProvider, "Flow search", true)], [group]);
        var vm = new SettingsViewModel();
        try
        {
            vm.Plugins.Plugins.Clear();
            foreach (var plugin in PluginLoaderHelper.SortForDisplay([files, flow]))
                vm.Plugins.Plugins.Add(plugin);
            var canonical = SettingsWindowSearchExtensions.BuildAllEntries(vm, evaluateConditionalVisibility: false);
            var index = canonical.FindIndex(entry => entry.Label == "MDict trigger");
            Assert.IsGreaterThanOrEqualTo(0, index);

            // The SDK feed uses name order; the live settings page sinks disabled Files below Flow.
            var displayed = PluginManagementViewModel.SortPluginsList(vm.Plugins.Plugins.ToList(), disabledLast: true);
            vm.Plugins.Plugins.Clear();
            foreach (var plugin in displayed) vm.Plugins.Plugins.Add(plugin);
            Assert.AreSame(flow, vm.Plugins.Plugins[0]);
            var live = SettingsWindowSearchExtensions.BuildAllEntries(vm, evaluateConditionalVisibility: false);

            CollectionAssert.AreEqual(canonical.Select(entry => (entry.Label, entry.SectionLabel)).ToArray(),
                live.Select(entry => (entry.Label, entry.SectionLabel)).ToArray());
            Assert.IsNotNull(live[index].Activate);
            live[index].Activate!(vm);
            Assert.AreSame(flow, vm.Plugins.SelectedPlugin);
            Assert.IsTrue(flow.IsConfigTab);
            Assert.AreSame(group, flow.SelectedConfigGroup);
            Assert.AreSame(flow, vm.Plugins.Plugins[0], "Index construction must not reorder the displayed list.");
        }
        finally
        {
            vm.Cleanup();
        }
    }

    [TestMethod]
    public void ActivateResult_SwitchesSelectedConfigGroup_WhenFieldBelongsToGroupTab()
    {
        var settings = new UserSettings();
        var groupField1 = new PluginConfigField { Key = "g1", LabelKey = "Group1Key", FieldType = ConfigFieldType.Group, DefaultValue = "" };
        var groupField2 = new PluginConfigField { Key = "g2", LabelKey = "Group2Key", FieldType = ConfigFieldType.Group, DefaultValue = "" };
        var subField2 = new PluginConfigField { Key = "sub2", LabelKey = "Sub2Key", FieldType = ConfigFieldType.Text, DefaultValue = "" };

        var g1Vm = new PluginConfigFieldViewModel("test_plugin", groupField1, settings, () => { });
        var g2Vm = new PluginConfigFieldViewModel("test_plugin", groupField2, settings, () => { });
        var sub2Vm = new PluginConfigFieldViewModel("test_plugin", subField2, settings, () => { });
        g2Vm.Children.Add(sub2Vm);

        var pluginVm = new PluginInfoViewModel(
            name: "TestPlugin",
            version: "1.0.0",
            dllFileName: "TestPlugin.dll",
            sdkVersion: "1.5.0",
            components: new List<PluginComponentViewModel>(),
            configFields: new List<PluginConfigFieldViewModel> { g1Vm, g2Vm },
            description: "Test plugin description");

        var settingsVm = new SettingsViewModel();
        settingsVm.Plugins.Plugins.Clear();
        settingsVm.Plugins.Plugins.Add(pluginVm);
        settingsVm.Plugins.IsRuntimeStatusTab = true;

        var results = SettingsWindowSearchExtensions.BuildAllEntries(vm: settingsVm);
        var sub2Item = results.FirstOrDefault(r => r.Label == "Sub2Key");

        Assert.IsNotNull(sub2Item);
        sub2Item.Activate?.Invoke(settingsVm);

        Assert.AreEqual(pluginVm, settingsVm.Plugins.SelectedPlugin);
        Assert.IsTrue(pluginVm.IsConfigTab);
        Assert.IsFalse(settingsVm.Plugins.IsRuntimeStatusTab,
            "plugin configuration search results must switch away from the runtime status tab");
        Assert.AreEqual(g2Vm, pluginVm.SelectedConfigGroup);
    }

    [TestMethod]
    public void ActivateResult_SelectsTopLevelTab_WhenFieldBelongsToNestedGroup()
    {
        var settings = new UserSettings();
        var nestedField = new PluginConfigField { Key = "nested", LabelKey = "NestedKey", FieldType = ConfigFieldType.Text, DefaultValue = "" };
        var nestedGroup = new PluginConfigField
        {
            Key = "nestedGroup",
            LabelKey = "NestedGroupKey",
            FieldType = ConfigFieldType.Group,
            DefaultValue = "",
            SubFields = new List<PluginConfigField> { nestedField }
        };
        var topLevelGroup = new PluginConfigField
        {
            Key = "topLevelGroup",
            LabelKey = "TopLevelGroupKey",
            FieldType = ConfigFieldType.Group,
            DefaultValue = "",
            SubFields = new List<PluginConfigField> { nestedGroup }
        };
        var topLevelGroupVm = new PluginConfigFieldViewModel("test_plugin", topLevelGroup, settings);

        var pluginVm = new PluginInfoViewModel(
            name: "TestPlugin",
            version: "1.0.0",
            dllFileName: "TestPlugin.dll",
            sdkVersion: "1.5.0",
            components: new List<PluginComponentViewModel>(),
            configFields: new List<PluginConfigFieldViewModel> { topLevelGroupVm },
            description: "Test plugin description");
        var settingsVm = new SettingsViewModel();
        settingsVm.Plugins.Plugins.Clear();
        settingsVm.Plugins.Plugins.Add(pluginVm);

        var results = SettingsWindowSearchExtensions.BuildAllEntries(vm: settingsVm);
        var nestedItem = results.Single(result => result.Label == "NestedKey");
        nestedItem.Activate?.Invoke(settingsVm);

        Assert.AreEqual(topLevelGroupVm, pluginVm.SelectedConfigGroup);
    }

    [TestMethod]
    public void ActivateResult_SwitchesToDetailsTab_WhenComponentIsRevealed()
    {
        var settings = new UserSettings();
        var component = new PluginComponentViewModel("c1", PluginComponentType.Action, "MyComponent", true);
        var pluginVm = new PluginInfoViewModel(
            name: "TestPlugin",
            version: "1.0.0",
            dllFileName: "TestPlugin.dll",
            sdkVersion: "1.5.0",
            components: new List<PluginComponentViewModel> { component },
            configFields: new List<PluginConfigFieldViewModel>(),
            description: "Test plugin description");

        pluginVm.IsConfigTab = true; // start on Config tab

        var settingsVm = new SettingsViewModel();
        settingsVm.Plugins.Plugins.Clear();
        settingsVm.Plugins.Plugins.Add(pluginVm);
        settingsVm.Plugins.IsRuntimeStatusTab = true;

        var results = SettingsWindowSearchExtensions.BuildAllEntries(vm: settingsVm);
        var componentItem = results.FirstOrDefault(r => r.Label == "MyComponent");

        Assert.IsNotNull(componentItem);
        componentItem.Activate?.Invoke(settingsVm);

        Assert.AreEqual(pluginVm, settingsVm.Plugins.SelectedPlugin);
        Assert.IsFalse(pluginVm.IsConfigTab, "Expected IsConfigTab to be false when revealing a component.");
        Assert.IsFalse(settingsVm.Plugins.IsRuntimeStatusTab,
            "plugin component search results must switch away from the runtime status tab");
    }

    [TestMethod]
    public void BuildAllEntries_IncludesPluginActionHotkeys_WithHotkeyShortcut()
    {
        var settingsVm = new SettingsViewModel();
        var results = SettingsWindowSearchExtensions.BuildAllEntries(vm: settingsVm);

        var pluginActionItem = results.FirstOrDefault(r => r.Section == "Hotkeys" && r.Reveal?.ListElementName == "PluginActionGroupsList");

        if (pluginActionItem != null)
        {
            Assert.IsNotNull(pluginActionItem.Activate);
            pluginActionItem.Activate?.Invoke(settingsVm);
            Assert.AreEqual("PluginActions", settingsVm.Hotkeys.SelectedTab);
        }
        else
        {
            // If no plugins are loaded in test context, verify the method executes cleanly without throwing
            Assert.IsTrue(results.Any(r => r.Section == "Hotkeys"));
        }
    }

    // SettingsWindow.JumpToEntry resolves an index against the list BuildAllEntries produces -- NOT against
    // SettingsSearchIndex.Entries. The two differ by however many entries carry an IsVisible predicate,
    // because the evaluateConditionalVisibility: false build JumpToEntry uses skips those outright. A caller
    // holding only the raw index list (the legacy-prefix notice) therefore has to map through the same rule,
    // and getting it wrong is invisible: the balloon opened a different setting several rows down the page.
    [TestMethod]
    public void JumpToEntryIndexFor_MatchesTheEntrysPositionInTheBuiltList()
    {
        var built = BuiltEntries();
        Assert.IsNotEmpty(built);

        // Rows that share a label key are skipped: several do ("Network_IndexStatus" appears under three
        // tabs), and the mapping resolves a key to its FIRST reachable slot, which the next test pins.
        var duplicates = built
            .GroupBy(entry => entry.LabelKey, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ToHashSet(StringComparer.Ordinal);

        for (var i = 0; i < built.Count; i++)
        {
            if (duplicates.Contains(built[i].LabelKey))
                continue;

            Assert.AreEqual(i, SettingsWindowSearchExtensions.JumpToEntryIndexFor(built[i].LabelKey),
                $"'{built[i].LabelKey}' must resolve to its own slot in the built list");
        }
    }

    [TestMethod]
    public void JumpToEntryIndexFor_DuplicateLabelKey_ResolvesToTheFirstReachableRow()
    {
        var first = BuiltEntries().FindIndex(entry => entry.LabelKey == "Network_IndexStatus");

        Assert.IsGreaterThanOrEqualTo(0, first);
        Assert.AreEqual(first, SettingsWindowSearchExtensions.JumpToEntryIndexFor("Network_IndexStatus"));
    }

    [TestMethod]
    public void JumpToEntryIndexFor_TheTokenPrefixRow_ResolvesToItsBuiltSlot()
    {
        var builtIndex = SettingsWindowSearchExtensions.JumpToEntryIndexFor("General_GlobalTokenPrefix");

        Assert.IsGreaterThanOrEqualTo(0, builtIndex);
        Assert.AreEqual("General_GlobalTokenPrefix", BuiltEntries()[builtIndex].LabelKey);

        // Conditional rows are omitted from the built list, so any unconditional row after the first
        // conditional entry must sit at a smaller built index than its raw SettingsSearchIndex position.
        var firstConditionalRaw = SettingsSearchIndex.Entries.ToList().FindIndex(entry => entry.IsVisible != null);
        Assert.IsGreaterThanOrEqualTo(0, firstConditionalRaw);
        var laterEntry = SettingsSearchIndex.Entries.Skip(firstConditionalRaw + 1).First(entry => entry.IsVisible == null);
        var rawIndex = SettingsSearchIndex.Entries.ToList().FindIndex(entry => entry.LabelKey == laterEntry.LabelKey);
        var laterBuilt = SettingsWindowSearchExtensions.JumpToEntryIndexFor(laterEntry.LabelKey);

        Assert.IsLessThan(rawIndex, laterBuilt, "conditional entries precede this row, so the built index must be smaller");
        Assert.AreEqual(laterEntry.LabelKey, BuiltEntries()[laterBuilt].LabelKey);
    }

    [TestMethod]
    public void JumpToEntryIndexFor_ConditionalEntry_HasNoBuiltIndex()
    {
        // A conditional row is never part of the list JumpToEntry resolves against, so it must report "not
        // reachable by index" rather than a slot that belongs to some other row.
        var conditional = SettingsSearchIndex.Entries.First(entry => entry.IsVisible != null);

        Assert.AreEqual(-1, SettingsWindowSearchExtensions.JumpToEntryIndexFor(conditional.LabelKey));
    }

    [TestMethod]
    public void JumpToEntryIndexFor_UnknownKey_IsMinusOne()
        => Assert.AreEqual(-1, SettingsWindowSearchExtensions.JumpToEntryIndexFor("No_Such_Key"));

    // The launch panel's tab menu and the settings search both need to land on one source's own
    // checkbox row, not just the page -- so every data source carries its own reveal entry.
    [TestMethod]
    public void BuildAllEntries_GivesEachLaunchSourceItsOwnRevealEntry()
    {
        var settingsVm = new SettingsViewModel();
        settingsVm.QuickLaunch.Sources.Clear();
        var history = new QuickLaunchSourceOptionViewModel("TestPlugin.dll::QuickPanelTabProvider::HistoryTabProvider", "History", true);
        settingsVm.QuickLaunch.Sources.Add(history);

        var results = SettingsWindowSearchExtensions.BuildAllEntries(vm: settingsVm);

        var targetItem = results.Single(r => r.Reveal?.GroupItem == history);
        Assert.AreEqual("Windows", targetItem.Section);
        Assert.AreEqual("History", targetItem.Label);
        Assert.AreEqual("TabQuickLaunch/QuickLaunchSourcesList", targetItem.Reveal!.ListElementName);

        settingsVm.Navigation.WindowsTab = "QuickSearch";
        settingsVm.QuickLaunch.SelectedSection = "Items";
        targetItem.Activate!(settingsVm);
        Assert.AreEqual("QuickLaunch", settingsVm.Navigation.WindowsTab);
        Assert.AreEqual("Sources", settingsVm.QuickLaunch.SelectedSection);
    }

    // The same rule BuildAllEntries applies when it is asked for the statics only (see its
    // evaluateConditionalVisibility parameter).
    private static List<SettingsSearchEntry> BuiltEntries()
        => SettingsSearchIndex.Entries.Where(entry => entry.IsVisible == null).ToList();
}
