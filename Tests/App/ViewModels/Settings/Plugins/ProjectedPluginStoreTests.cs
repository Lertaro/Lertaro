using Lertaro.App.ViewModels.Settings.Plugins;
using Lertaro.Core;
using Lertaro.PluginSdk.Abstractions;

namespace Lertaro.App.Tests.ViewModels.Settings.Plugins;

[TestClass]
public sealed class ProjectedPluginStoreTests
{
    private static PluginInfoViewModel CreateSamplePlugin(string dllName, UserSettings settings)
    {
        var groupField = new PluginConfigField
        {
            Key = "CustomFoldersGroup",
            LabelKey = "Custom Folders",
            FieldType = ConfigFieldType.Group,
            SubFields =
            [
                new PluginConfigField
                {
                    Key = "CustomFolders",
                    LabelKey = "Folders",
                    FieldType = ConfigFieldType.StringList,
                    DefaultValue = new List<string>()
                },
                new PluginConfigField
                {
                    Key = "ExtraFlag",
                    LabelKey = "Extra",
                    FieldType = ConfigFieldType.Boolean,
                    DefaultValue = true
                }
            ]
        };
        var triggerField = new PluginConfigField
        {
            Key = "SearchSettingsTrigger",
            LabelKey = "Trigger",
            FieldType = ConfigFieldType.Text,
            DefaultValue = "set"
        };

        var fields = new List<PluginConfigFieldViewModel>
        {
            new("Lertaro.Plugins.CoreExtensions", groupField, settings),
            new("Lertaro.Plugins.CoreExtensions", triggerField, settings)
        };
        return new PluginInfoViewModel("Core Extensions", "1.0.0", dllName, "1.0.0", [], fields);
    }

    [TestMethod]
    public void GetOrLoad_CachesSinglePluginAndMergesIntoScannedList()
    {
        var settings = new UserSettings();
        var loadCalls = 0;
        var store = new ProjectedPluginStore(settings, (dll, s) =>
        {
            loadCalls++;
            return CreateSamplePlugin(dll, s);
        });

        var first = store.GetOrLoad(ProjectedPluginStore.CoreExtensionsDll);
        var second = store.GetOrLoad(ProjectedPluginStore.CoreExtensionsDll);

        Assert.IsNotNull(first);
        Assert.AreSame(first, second);
        Assert.AreEqual(1, loadCalls);

        var freshScanCopy = CreateSamplePlugin(ProjectedPluginStore.CoreExtensionsDll, settings);
        var other = CreateSamplePlugin("Lertaro.Plugins.Other.dll", settings);
        var merged = store.MergeIntoLoadedList([freshScanCopy, other]);

        Assert.AreSame(first, merged[0]);
        Assert.AreSame(other, merged[1]);
    }

    [TestMethod]
    public void ResolveFields_FiltersByGroupAndFieldKeysInRequestedOrder()
    {
        var settings = new UserSettings();
        var plugin = CreateSamplePlugin(ProjectedPluginStore.CoreExtensionsDll, settings);

        var groupChildren = ProjectedPluginStore.ResolveFields(plugin, groupKey: "CustomFoldersGroup");
        Assert.HasCount(2, groupChildren);
        Assert.AreEqual("CustomFolders", groupChildren[0].SchemaField.Key);
        Assert.AreEqual("ExtraFlag", groupChildren[1].SchemaField.Key);

        var picked = ProjectedPluginStore.ResolveFields(plugin, fieldKeys: ["SearchSettingsTrigger", "CustomFolders"]);
        Assert.HasCount(2, picked);
        Assert.AreEqual("SearchSettingsTrigger", picked[0].SchemaField.Key);
        Assert.AreEqual("CustomFolders", picked[1].SchemaField.Key);
    }

    [TestMethod]
    public void PluginInfoViewModel_SeparatesProjectedFieldsFromEditablePluginConfig()
    {
        var settings = new UserSettings();
        var projectedPlugin = CreateSamplePlugin(ProjectedPluginStore.CoreExtensionsDll, settings);
        Assert.IsTrue(projectedPlugin.HasProjectedConfigFields);
        Assert.HasCount(2, projectedPlugin.ProjectedConfigFields);
        Assert.IsFalse(projectedPlugin.HasEditableConfigFields);

        var thirdPartyPlugin = CreateSamplePlugin("Lertaro.Plugins.Other.dll", settings);
        Assert.IsFalse(thirdPartyPlugin.HasProjectedConfigFields);
        Assert.IsTrue(thirdPartyPlugin.HasEditableConfigFields);
    }

    [TestMethod]
    public void ResolvePluginStatus_AndEnablePlugin_HandleDisabledPendingAndMissingStates()
    {
        var settings = new UserSettings
        {
            DisabledPluginAssemblies = [ProjectedPluginStore.ContentSearchDll]
        };
        var disabledStub = new PluginInfoViewModel(
            "ContentSearch", "1.0.0", ProjectedPluginStore.ContentSearchDll, "1.0.0", [], [], isPluginEnabled: false);
        var store = new ProjectedPluginStore(settings, (dll, _) =>
            dll.Equals(ProjectedPluginStore.ContentSearchDll, StringComparison.OrdinalIgnoreCase) ? disabledStub : null);

        Assert.AreEqual(ProjectedPluginStatus.Missing, store.ResolvePluginStatus("Missing.dll"));
        Assert.AreEqual(ProjectedPluginStatus.Disabled, store.ResolvePluginStatus(ProjectedPluginStore.ContentSearchDll));

        Assert.IsTrue(store.EnablePlugin(ProjectedPluginStore.ContentSearchDll));
        Assert.AreEqual(ProjectedPluginStatus.PendingEnable, store.ResolvePluginStatus(ProjectedPluginStore.ContentSearchDll));

        store.CommitPendingConfigs();
        Assert.IsFalse(settings.DisabledPluginAssemblies.Contains(ProjectedPluginStore.ContentSearchDll));
    }
}
