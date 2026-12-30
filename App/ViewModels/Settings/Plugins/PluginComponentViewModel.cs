using Lertaro.App.Services;

namespace Lertaro.App.ViewModels.Settings.Plugins;

/// <summary>
/// Represents a single sub-component of a plugin (action, provider, etc.) that can be enabled/disabled.
/// Split out of PluginInfoViewModel to give the standalone component view model its own file.
/// </summary>
public class PluginComponentViewModel : ViewModelBase
{
    private bool _isEnabled;
    private PluginInfoViewModel? _owner;

    public PluginComponentViewModel(string componentId, PluginComponentType componentType, string displayName, bool isEnabled, string description = "")
    {
        ComponentId = componentId;
        ComponentType = componentType;
        DisplayName = displayName;
        _isEnabled = isEnabled;
        Description = description;
    }

    /// <summary>The plugin this component belongs to; lets a configurable plugin point its component at its own Config tab.</summary>
    internal void AttachOwner(PluginInfoViewModel owner) => _owner = owner;

    /// <summary>The stable unique ID used to persist the disabled state.</summary>
    public string ComponentId { get; }

    /// <summary>The category/type of this component (strongly-typed enum).</summary>
    public PluginComponentType ComponentType { get; }

    public string DisplayName { get; }

    public string Description { get; }

    public bool HasDescription => !string.IsNullOrWhiteSpace(Description);

    private (string Route, string ScopeLabelKey)? MappedRoute =>
        PluginSettingsRouteMap.ResolveComponentSettingsRoute(ComponentId, ComponentType);

    private bool OpensPluginConfig =>
        _owner?.HasEditableConfigFields == true
        && !PluginSettingsRouteMap.PrefersPrimaryRouteOverPluginConfig(ComponentId, ComponentType);

    /// <summary>Primary Settings route where this component's behavior or hotkeys can be configured.</summary>
    public string? SettingsRoute => OpensPluginConfig ? null : MappedRoute?.Route;

    public bool HasSettingsRoute => !string.IsNullOrEmpty(SettingsRoute);

    /// <summary>True when the component's settings live in its own plugin's Config tab rather than a primary page.</summary>
    public bool OpensPluginConfigTab => OpensPluginConfig;

    /// <summary>Short localized badge naming the Settings area/window where this component takes effect.</summary>
    public string ScopeLabel => OpensPluginConfig
        ? TranslationManager.Instance["Plugins_ComponentScope_PluginConfig"]
        : PluginSettingsRouteMap.TranslateOrEmpty(MappedRoute?.ScopeLabelKey);

    public bool HasScopeLabel => !string.IsNullOrWhiteSpace(ScopeLabel);

    /// <summary>
    /// Whether the user can toggle this component on/off.
    /// TranslationProvider and ThemeProvider components are shown read-only and cannot be disabled.
    /// </summary>
    public bool IsToggleable => ComponentType != PluginComponentType.TranslationProvider && ComponentType != PluginComponentType.ThemeProvider;

    /// <summary>Set once the user actually flips this checkbox. Lets Save() apply only components the
    /// user touched in this page, instead of blindly re-asserting this snapshot's IsEnabled for every
    /// component -- which would clobber changes made through other channels (e.g. closing a Startup
    /// Panel tab's x button, or the Startup Panel settings page's own re-enable checkbox) in the same
    /// Settings window session.</summary>
    public bool IsDirty { get; private set; }

    public bool IsEnabled
    {
        get => _isEnabled;
        set
        {
            if (SetProperty(ref _isEnabled, value))
                IsDirty = true;
        }
    }
}
