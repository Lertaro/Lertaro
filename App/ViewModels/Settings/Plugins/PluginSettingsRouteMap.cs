using Lertaro.App.Services;

namespace Lertaro.App.ViewModels.Settings.Plugins;

/// <summary>
/// Maps plugin component types, individual built-in components, and promoted config fields to their
/// owning primary Settings routes and localized scope/group descriptions so users can see at a glance
/// where each component takes effect and jump straight to where it is configured.
/// </summary>
internal static class PluginSettingsRouteMap
{
    internal static string? ResolveComponentGroupDescriptionKey(PluginComponentType type) => type switch
    {
        PluginComponentType.Action => "Plugins_TypeDesc_ISearchResultAction",
        PluginComponentType.DynamicActionProvider => "Plugins_TypeDesc_IDynamicActionProvider",
        PluginComponentType.InstantProvider => "Plugins_TypeDesc_IInstantResultProvider",
        PluginComponentType.FullSearchFileResultProvider => "Plugins_TypeDesc_IFullSearchFileResultProvider",
        PluginComponentType.SearchableItemProvider => "Plugins_TypeDesc_ISearchableItemProvider",
        PluginComponentType.FilterProvider => "Plugins_TypeDesc_ISidebarFilterProvider",
        PluginComponentType.ColumnProvider => "Plugins_TypeDesc_IResultColumnProvider",
        PluginComponentType.AliasProvider => "Plugins_TypeDesc_IAliasProvider",
        PluginComponentType.ActivePathCollector => "Plugins_TypeDesc_IActivePathCollector",
        PluginComponentType.FileDialogAdapter => "Plugins_TypeDesc_IFileDialogAdapter",
        PluginComponentType.InlineSearchAdapter => "Plugins_TypeDesc_IInlineSearchAdapter",
        PluginComponentType.FilePreviewProvider => "Plugins_TypeDesc_IFilePreviewProvider",
        PluginComponentType.QuickNavigationProvider => "Plugins_TypeDesc_IQuickNavigationProvider",
        PluginComponentType.ThumbnailProvider => "Plugins_TypeDesc_IThumbnailProvider",
        PluginComponentType.QueryTokenProvider => "Plugins_TypeDesc_IQueryTokenProvider",
        PluginComponentType.QuickPanelTabProvider => "Plugins_TypeDesc_IQuickPanelTabProvider",
        PluginComponentType.SearchScopeProvider => "Plugins_TypeDesc_ISearchScopeProvider",
        PluginComponentType.CalendarTextProvider => "Plugins_TypeDesc_ICalendarTextProvider",
        PluginComponentType.TranslationProvider => "Plugins_TypeDesc_ITranslationProvider",
        PluginComponentType.ThemeProvider => "Plugins_TypeDesc_IThemeProvider",
        _ => null
    };

    internal static (string Route, string ScopeLabelKey)? ResolveComponentSettingsRoute(
        string? componentId,
        PluginComponentType type)
    {
        var specific = ResolveNamedComponentRoute(ExtractComponentName(componentId));
        if (specific != null)
            return specific;

        return type switch
        {
            PluginComponentType.Action => ("Hotkeys/PluginActions", "Hotkeys_Tab_PluginActions"),
            PluginComponentType.InlineSearchAdapter or PluginComponentType.FileDialogAdapter or PluginComponentType.ActivePathCollector
                => ("Windows/InlineSearch", "Windows_TabInlineSearch"),
            PluginComponentType.FilePreviewProvider or PluginComponentType.ThumbnailProvider
                => ("Windows/Preview", "Windows_TabPreview"),
            PluginComponentType.QuickNavigationProvider => ("Windows/QuickNavigation", "Windows_TabQuickNav"),
            PluginComponentType.QuickPanelTabProvider => ("Windows/QuickPanel", "Windows_TabQuickPanel"),
            PluginComponentType.FilterProvider or PluginComponentType.QueryTokenProvider
                => ("Search/Filters", "Search_TabFilters"),
            PluginComponentType.ColumnProvider or PluginComponentType.FullSearchFileResultProvider
                => ("Windows/FullSearch", "Windows_TabFullSearch"),
            PluginComponentType.ThemeProvider or PluginComponentType.TranslationProvider
                => ("Appearance", "Settings_AppearanceLang"),
            _ => null
        };
    }

    /// <summary>
    /// A plugin's own config tab sits right beside its Details tab, so a component whose settings live
    /// in that plugin's schema should open that tab instead of a generic primary page that merely
    /// mentions the component type (InstantProvider used to land on Search/Matching for every plugin).
    /// Only routes that genuinely own the component's settings keep priority over the plugin config tab.
    /// </summary>
    internal static bool PrefersPrimaryRouteOverPluginConfig(string? componentId, PluginComponentType type) =>
        ResolveNamedComponentRoute(ExtractComponentName(componentId)) != null
        || type is PluginComponentType.Action or PluginComponentType.ThemeProvider or PluginComponentType.TranslationProvider;

    private static (string Route, string ScopeLabelKey)? ResolveNamedComponentRoute(string componentName) =>
        componentName switch
        {
            "StartMenuAppItemProvider" => ("Search/AppSources", "Search_TabAppSources"),
            "CommandInstantProvider" or "SearchSettingsInstantProvider" => ("Search/Commands", "Search_TabCommands"),
            "ContentSearchInstantProvider" => ("Index/ContentSearch", "Index_ContentSearchTitle"),
            "FavoritesTabProvider" => ("Library/Favorites", "Settings_Favorites"),
            "HistoryTabProvider" => ("Library/History", "Settings_History"),
            "RecentFilesTabProvider" => ("Windows/QuickPanel", "Windows_TabQuickPanel"),
            _ => null
        };

    internal static (string Route, string TargetLabelKey)? ResolveProjectedFieldRoute(
        string? dllFileName,
        string? fieldKey)
    {
        if (string.IsNullOrEmpty(dllFileName) || string.IsNullOrEmpty(fieldKey))
            return null;

        if (dllFileName.Equals(ProjectedPluginStore.CoreExtensionsDll, StringComparison.OrdinalIgnoreCase))
        {
            return fieldKey.ToLowerInvariant() switch
            {
                "customfoldersgroup" => ("Search/AppSources", "Search_TabAppSources"),
                "searchfiltersgroup" or "customfiltersgroup" or "querytokensgroup" => ("Search/Filters", "Search_TabFilters"),
                "commandgroup" or "searchsettingstrigger" => ("Search/Commands", "Search_TabCommands"),
                "inlinesearchgroup" => ("Windows/InlineSearch", "Windows_TabInlineSearch"),
                "thumbnailgroup" => ("Windows/Preview", "Windows_TabPreview"),
                "recentfilesgroup" => ("Windows/QuickPanel", "Windows_TabQuickPanel"),
                _ => ("Search/Matching", "Search_TabMatching")
            };
        }

        if (dllFileName.Equals(ProjectedPluginStore.ContentSearchDll, StringComparison.OrdinalIgnoreCase))
            return ("Index/ContentSearch", "Index_ContentSearchTitle");

        return null;
    }

    internal static string TranslateOrEmpty(string? key) =>
        !string.IsNullOrEmpty(key) && TranslationManager.Instance.TryGet(key, out var text)
            ? text
            : string.Empty;

    private static string ExtractComponentName(string? componentId)
    {
        if (string.IsNullOrEmpty(componentId))
            return string.Empty;

        var idx = componentId.LastIndexOf("::", StringComparison.Ordinal);
        return idx >= 0 ? componentId[(idx + 2)..] : componentId;
    }
}

public sealed record ProjectedConfigLink(
    string Label,
    string Description,
    string Route,
    string TargetPageLabel);
