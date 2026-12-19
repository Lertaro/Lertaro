namespace Lertaro.Core;

/// <summary>
/// Components that ship switched off. Their disabled state is recorded once in
/// <see cref="UserSettings.DisabledPluginComponents"/>, so the plugin management page shows them
/// unchecked and a user who enables one keeps that choice across loads. The version bump is what lets
/// existing settings files pick up the default without re-disabling a component the user later enabled.
/// </summary>
public static class DefaultDisabledComponents
{
    public const int CurrentVersion = 1;

    /// <summary>The desktop half of Explorer inline search, split out so accidental desktop typing does not summon the card.</summary>
    public const string ExplorerDesktopInlineSearchAdapterId =
        "Lertaro.Plugins.CoreExtensions.dll::InlineSearchAdapter::ExplorerDesktopInlineSearchAdapter";

    public static void Ensure(UserSettings settings)
    {
        if (settings.DisabledComponentDefaultsVersion >= CurrentVersion) return;

        settings.DisabledPluginComponents ??= new();
        if (!settings.DisabledPluginComponents.Contains(ExplorerDesktopInlineSearchAdapterId, StringComparer.OrdinalIgnoreCase))
            settings.DisabledPluginComponents.Add(ExplorerDesktopInlineSearchAdapterId);
        settings.DisabledComponentDefaultsVersion = CurrentVersion;
    }
}
