using Lertaro.App.ViewModels.Settings;
using Lertaro.App.ViewModels.Settings.Plugins;
using Lertaro.Core;
using Lertaro.PluginSdk.Abstractions;

namespace Lertaro.App.Tests.ViewModels.Settings.Plugins;

[TestClass]
public sealed class PluginSettingsRouteMapTests
{
    [TestMethod]
    public void EveryComponentType_HasAGroupDescriptionKey()
    {
        foreach (var type in Enum.GetValues<PluginComponentType>())
        {
            var key = PluginSettingsRouteMap.ResolveComponentGroupDescriptionKey(type);
            Assert.IsFalse(string.IsNullOrEmpty(key), $"missing group description key for {type}");
        }
    }

    [TestMethod]
    public void ComponentSettingsRoute_MapsSpecificBuiltInsAndGeneralTypesToValidRoutes()
    {
        var cases = new (string ComponentId, PluginComponentType Type, string ExpectedRoute)[]
        {
            ("Lertaro.Plugins.CoreExtensions.dll::SearchableItemProvider::StartMenuAppItemProvider", PluginComponentType.SearchableItemProvider, "Search/AppSources"),
            ("Lertaro.Plugins.CoreExtensions.dll::InstantProvider::CommandInstantProvider", PluginComponentType.InstantProvider, "Search/Commands"),
            ("Lertaro.Plugins.CoreExtensions.dll::InstantProvider::SearchSettingsInstantProvider", PluginComponentType.InstantProvider, "Search/Commands"),
            ("Lertaro.Plugins.ContentSearch.dll::InstantProvider::ContentSearchInstantProvider", PluginComponentType.InstantProvider, "Index/ContentSearch"),
            ("Lertaro.Plugins.CoreExtensions.dll::InlineSearchAdapter::ExplorerInlineSearchAdapter", PluginComponentType.InlineSearchAdapter, "Windows/InlineSearch"),
            ("Lertaro.Plugins.CoreExtensions.dll::FilePreviewProvider::ImagePreviewProvider", PluginComponentType.FilePreviewProvider, "Windows/Preview"),
            ("Lertaro.Plugins.CoreExtensions.dll::QuickPanelTabProvider::RecentFilesTabProvider", PluginComponentType.QuickPanelTabProvider, "Windows/QuickPanel"),
            ("Lertaro.Plugins.CoreExtensions.dll::Action::CopyPathAction", PluginComponentType.Action, "Hotkeys/PluginActions"),
            ("Lertaro.Plugins.CoreExtensions.dll::FilterProvider::TypeFilterProvider", PluginComponentType.FilterProvider, "Search/Filters")
        };

        foreach (var (id, type, expectedRoute) in cases)
        {
            var vm = new PluginComponentViewModel(id, type, "Test", true, "Desc");
            Assert.AreEqual(expectedRoute, vm.SettingsRoute, $"unexpected route for {id}");
            Assert.IsTrue(vm.HasSettingsRoute);

            var (section, _) = SettingsNavigationState.ResolveRoute(vm.SettingsRoute);
            Assert.IsFalse(string.IsNullOrEmpty(section));
        }
    }

    [TestMethod]
    public void ProjectedConfigLinks_PointEachCoreExtensionsGroupToItsExactSubPage()
    {
        var settings = new UserSettings();
        var fields = new[]
        {
            ("CustomFoldersGroup", "Search/AppSources"),
            ("SearchFiltersGroup", "Search/Filters"),
            ("CommandGroup", "Search/Commands"),
            ("InlineSearchGroup", "Windows/InlineSearch"),
            ("ThumbnailGroup", "Windows/Preview"),
            ("RecentFilesGroup", "Windows/QuickPanel")
        };

        var fieldVms = fields
            .Select(f => new PluginConfigFieldViewModel(
                "Lertaro.Plugins.CoreExtensions",
                new PluginConfigField { Key = f.Item1, LabelKey = f.Item1, FieldType = ConfigFieldType.Group },
                settings))
            .ToList();

        var plugin = new PluginInfoViewModel("Core Extensions", "1.0.0", ProjectedPluginStore.CoreExtensionsDll, "1.0.0", [], fieldVms);

        Assert.HasCount(fields.Length, plugin.ProjectedConfigLinks);
        for (var i = 0; i < fields.Length; i++)
            Assert.AreEqual(fields[i].Item2, plugin.ProjectedConfigLinks[i].Route);
    }

    private static PluginConfigFieldViewModel EditableField(string pluginId, string key)
    {
        var settings = new UserSettings();
        return new PluginConfigFieldViewModel(
            pluginId,
            new PluginConfigField { Key = key, FieldType = ConfigFieldType.Text, DefaultValue = "" },
            settings);
    }

    [TestMethod]
    public void ConfigurablePluginComponents_OpenPluginConfigTabInsteadOfGenericPrimaryPage()
    {
        var webSearchComponent = new PluginComponentViewModel(
            "Lertaro.Plugins.WebSearch.dll::InstantProvider::WebSearchInstantProvider",
            PluginComponentType.InstantProvider, "Web Search", true);
        var webSearch = new PluginInfoViewModel(
            "Web Search", "1.0.0", "Lertaro.Plugins.WebSearch.dll", "1.0.0",
            [webSearchComponent], [EditableField("Lertaro.Plugins.WebSearch", "SearchSources")]);

        Assert.IsNull(webSearchComponent.SettingsRoute);
        Assert.IsFalse(webSearchComponent.HasSettingsRoute);
        Assert.IsTrue(webSearchComponent.OpensPluginConfigTab);
        Assert.IsTrue(webSearchComponent.HasScopeLabel);
        Assert.IsTrue(webSearch.HasEditableConfigFields);

        // Action hotkeys belong to the Hotkeys page even when the owning plugin has its own config tab.
        var arkeAction = new PluginComponentViewModel(
            "Lertaro.Plugins.Arke.dll::Action::ArkeOpenAction",
            PluginComponentType.Action, "Open in Arke", true);
        var arke = new PluginInfoViewModel(
            "Arke", "1.0.0", "Lertaro.Plugins.Arke.dll", "1.0.0",
            [arkeAction], [EditableField("Lertaro.Plugins.Arke", "EnableInlineSearch")]);

        Assert.AreEqual("Hotkeys/PluginActions", arkeAction.SettingsRoute);
        Assert.IsFalse(arkeAction.OpensPluginConfigTab);
    }

    [TestMethod]
    public void CalendarTextProvider_OpensCalendarPluginConfigInsteadOfQuickSearchPage()
    {
        var calendarText = new PluginComponentViewModel(
            "Lertaro.Plugins.Calendar.dll::CalendarTextProvider::CalendarTextProvider",
            PluginComponentType.CalendarTextProvider, "Calendar text", true);
        var plugin = new PluginInfoViewModel(
            "Calendar", "1.0.0", "Lertaro.Plugins.Calendar.dll", "1.0.0",
            [calendarText], [EditableField("Lertaro.Plugins.Calendar", "LunarInClock")]);

        Assert.IsNull(calendarText.SettingsRoute);
        Assert.IsTrue(calendarText.OpensPluginConfigTab);
    }

    [TestMethod]
    public void ComponentsWithoutAnyConfig_HaveNoConfigureLink()
    {
        var calculator = new PluginComponentViewModel(
            "Lertaro.Plugins.CoreExtensions.dll::InstantProvider::CalculatorInstantProvider",
            PluginComponentType.InstantProvider, "Calculator", true);
        var projectedOnly = new PluginConfigFieldViewModel(
            "Lertaro.Plugins.CoreExtensions",
            new PluginConfigField { Key = "CommandGroup", FieldType = ConfigFieldType.Group },
            new UserSettings());
        var coreExtensions = new PluginInfoViewModel(
            "Core Extensions", "1.0.0", ProjectedPluginStore.CoreExtensionsDll, "1.0.0",
            [calculator], [projectedOnly]);

        Assert.IsNull(calculator.SettingsRoute);
        Assert.IsFalse(calculator.OpensPluginConfigTab);
        Assert.IsFalse(coreExtensions.HasEditableConfigFields);
        Assert.IsNull(coreExtensions.ProjectedSettingsRoute);

        var systemSettings = new PluginComponentViewModel(
            "Lertaro.Plugins.SystemSettings.dll::SearchableItemProvider::SystemSettingsItemProvider",
            PluginComponentType.SearchableItemProvider, "Windows Settings", true);
        var systemPlugin = new PluginInfoViewModel(
            "System Settings", "1.0.0", "Lertaro.Plugins.SystemSettings.dll", "1.0.0",
            [systemSettings], []);

        Assert.IsNull(systemSettings.SettingsRoute);
        Assert.IsFalse(systemSettings.OpensPluginConfigTab);
        Assert.IsFalse(systemPlugin.HasEditableConfigFields);

        var contentSearch = new PluginInfoViewModel(
            "Content Search", "1.0.0", ProjectedPluginStore.ContentSearchDll, "1.0.0", [], []);
        Assert.AreEqual("Index/ContentSearch", contentSearch.ProjectedSettingsRoute);
    }
}
