using System.Text.Json;

namespace Lertaro.Core.Tests.Settings;

[TestClass]
public sealed class DefaultDisabledComponentsTests
{
    [TestMethod]
    public void Ensure_LegacySettings_DisablesDesktopInlineSearchOnce()
    {
        var settings = new UserSettings();

        DefaultDisabledComponents.Ensure(settings);

        Assert.AreEqual(DefaultDisabledComponents.CurrentVersion, settings.DisabledComponentDefaultsVersion);
        CollectionAssert.Contains(settings.DisabledPluginComponents, DefaultDisabledComponents.ExplorerDesktopInlineSearchAdapterId);
    }

    [TestMethod]
    public void Ensure_AlreadyMigratedSettings_KeepsUserEnabledDesktopInlineSearch()
    {
        var settings = new UserSettings
        {
            DisabledComponentDefaultsVersion = DefaultDisabledComponents.CurrentVersion
        };

        DefaultDisabledComponents.Ensure(settings);

        Assert.IsEmpty(settings.DisabledPluginComponents);
    }

    [TestMethod]
    public void Ensure_ExistingDisabledIdInDifferentCase_IsNotDuplicated()
    {
        var settings = new UserSettings
        {
            DisabledPluginComponents = [DefaultDisabledComponents.ExplorerDesktopInlineSearchAdapterId.ToLowerInvariant()]
        };

        DefaultDisabledComponents.Ensure(settings);

        Assert.HasCount(1, settings.DisabledPluginComponents);
    }

    [TestMethod]
    public void TryParse_LegacyJsonDisablesDesktopInlineSearchButCurrentJsonPreservesExplicitChoice()
    {
        var legacy = UserSettings.TryParse("""{"DisabledPluginComponents":[]}""");
        Assert.IsNotNull(legacy);
        Assert.AreEqual(DefaultDisabledComponents.CurrentVersion, legacy.DisabledComponentDefaultsVersion);
        CollectionAssert.Contains(legacy.DisabledPluginComponents, DefaultDisabledComponents.ExplorerDesktopInlineSearchAdapterId);

        var currentJson = JsonSerializer.Serialize(new UserSettings
        {
            DisabledComponentDefaultsVersion = DefaultDisabledComponents.CurrentVersion
        });
        var current = UserSettings.TryParse(currentJson);
        Assert.IsNotNull(current);
        CollectionAssert.DoesNotContain(current.DisabledPluginComponents, DefaultDisabledComponents.ExplorerDesktopInlineSearchAdapterId);
    }
}
