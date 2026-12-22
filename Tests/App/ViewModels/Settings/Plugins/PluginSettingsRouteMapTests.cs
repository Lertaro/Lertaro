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
}
