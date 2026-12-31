namespace Lertaro.Core.Tests.Settings;

[TestClass]
public sealed class DefaultDisabledPluginsTests
{
    [TestMethod]
    public void FreshSettings_StartsWithAllDefaultDisabledPlugins()
    {
        var settings = new UserSettings();

        CollectionAssert.AreEqual(DefaultDisabledPlugins.Assemblies.ToList(), settings.DisabledPluginAssemblies);
        Assert.AreEqual(0, settings.DefaultDisabledPluginsVersion);
        DefaultDisabledPlugins.Ensure(settings);
        Assert.AreEqual(DefaultDisabledPlugins.CurrentVersion, settings.DefaultDisabledPluginsVersion);
    }

    [TestMethod]
    public void TryParse_OlderProfile_SeedsDefaultsOnceWithoutOverridingLaterEnablement()
    {
        const string reEnabled = "Lertaro.Plugins.Arke.dll";
        var legacy = """{"DisabledPluginAssemblies":["Lertaro.Plugins.Arke.dll"]}""";

        var settings = UserSettings.TryParse(legacy)!;
        CollectionAssert.AreEquivalent(DefaultDisabledPlugins.Assemblies.ToList(), settings.DisabledPluginAssemblies);
        Assert.AreEqual(DefaultDisabledPlugins.CurrentVersion, settings.DefaultDisabledPluginsVersion);

        // Once migrated, a plugin the user turns back on stays enabled across reloads.
        settings.DisabledPluginAssemblies.Remove(reEnabled);
        var reloaded = UserSettings.TryParse(System.Text.Json.JsonSerializer.Serialize(settings))!;
        Assert.DoesNotContain(reEnabled, reloaded.DisabledPluginAssemblies);
        Assert.HasCount(DefaultDisabledPlugins.Assemblies.Count - 1, reloaded.DisabledPluginAssemblies);
    }
}
