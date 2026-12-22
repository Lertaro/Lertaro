using System.Windows;
using Lertaro.App.ViewModels.Settings;
using Lertaro.App.ViewModels.Settings.QuickPanel;

namespace Lertaro.App.Helpers;

// Maps translated settings labels to activation targets. Activate selects required tabs;
// TargetElementName supports nested "outer/inner" FindName paths. Breadcrumb keys name ancestor tabs and
// are omitted when the entry itself names that tab. IsVisible hides targets whose controls are
// unavailable. Add each new setting here and give its XAML row a matching x:Name.
public sealed record SettingsSearchEntry(
    string LabelKey,
    string Section,
    Action<SettingsViewModel>? Activate = null,
    string? TargetElementName = null,
    string? TabLabelKey = null,
    string? SubTabLabelKey = null,
    Func<SettingsViewModel, bool>? IsVisible = null,
    string? DescriptionKey = null,
    string? AliasKey = null);

public static class SettingsSearchIndex
{
    private static void SelectDialogFolders(SettingsViewModel vm)
    {
        vm.Navigation.LibraryTab = "History";
        vm.History.SelectedTab = "DialogFolders";
    }

    // Finish the deferred filter before publishing any rows. A timeout invalidates the whole search.
    internal static List<T> CollectMatches<T>(IEnumerable<T> matches, out bool timedOut)
    {
        try
        {
            timedOut = false;
            return matches.ToList();
        }
        catch (Core.SearchIndex.SearchRegexTimeoutException)
        {
            timedOut = true;
            return [];
        }
    }

    public static IReadOnlyList<SettingsSearchEntry> Entries { get; } = new List<SettingsSearchEntry>
    {
        // Home
        new("Settings_Home", "Home", DescriptionKey: "Home_Hint"),

        // Search & Ranking
        new("Settings_Search", "Search", DescriptionKey: "Search_SettingsHint"),
        new("Search_TabMatching", "Search", vm => vm.Navigation.SearchTab = "Matching", "TabSearchMatching"),
        new("General_EnableFuzzyMatch", "Search", vm => vm.Navigation.SearchTab = "Matching", "RowEnableFuzzyMatch", "Search_TabMatching",
            DescriptionKey: "General_EnableFuzzyMatchDesc", AliasKey: "SettingsAlias_FuzzyMatch"),
        new("General_KeepSearchText", "Search", vm => vm.Navigation.SearchTab = "Matching", "RowKeepSearchText", "Search_TabMatching",
            DescriptionKey: "General_KeepSearchTextHint", AliasKey: "SettingsAlias_KeepSearchText"),
        new("General_ResultTypeOrderTitle", "Search", vm => vm.Navigation.SearchTab = "Matching", "RowResultTypeOrderList", "Search_TabMatching",
            DescriptionKey: "General_ResultTypeOrderHint", AliasKey: "SettingsAlias_ResultTypeOrder"),
        new("General_ResultTypeTrigger", "Search", vm => vm.Navigation.SearchTab = "Matching", "ResultTypes/RowResultTypeTrigger", "Search_TabMatching",
            DescriptionKey: "General_ResultTypeTriggerTooltip", AliasKey: "SettingsAlias_ResultTypeOrder"),
        new("Search_TabAppSources", "Search", vm => vm.Navigation.SearchTab = "AppSources", "TabSearchAppSources",
            DescriptionKey: "Search_CardPortableDesc", AliasKey: "CoreExtensions_Alias_CustomFolders"),
        new("Search_CardPortableTitle", "Search", vm => vm.Navigation.SearchTab = "AppSources", "RowProjectedPortableApps", "Search_TabAppSources",
            DescriptionKey: "Search_CardPortableDesc", AliasKey: "CoreExtensions_Alias_CustomFolders"),
        new("General_OrFirstPrecedence", "Search", vm => vm.Navigation.SearchTab = "Matching", "RowOrFirstPrecedence", "Search_TabMatching",
            DescriptionKey: "General_OrFirstPrecedenceDesc", AliasKey: "SettingsAlias_OrFirstPrecedence"),
        new("General_GlobalTokenPrefix", "Search", vm => vm.Navigation.SearchTab = "Matching", "RowGlobalTokenPrefix", "Search_TabMatching",
            DescriptionKey: "General_GlobalTokenPrefixDesc", AliasKey: "SettingsAlias_QueryTokens"),
        new("Search_TabFilters", "Search", vm => vm.Navigation.SearchTab = "Filters", "TabSearchFilters"),
        new("CoreExtensions_Config_SearchFiltersGroupLabel", "Search", vm => vm.Navigation.SearchTab = "Filters", "RowProjectedBuiltInFilters", "Search_TabFilters",
            AliasKey: "CoreExtensions_Alias_CustomFilters"),
        new("CoreExtensions_Config_CustomFiltersGroupLabel", "Search", vm => vm.Navigation.SearchTab = "Filters", "RowProjectedCustomFilters", "Search_TabFilters",
            DescriptionKey: "CoreExtensions_Config_CustomFiltersDesc", AliasKey: "CoreExtensions_Alias_CustomFilters"),
        new("Search_TabCommands", "Search", vm => vm.Navigation.SearchTab = "Commands", "TabSearchCommands"),
        new("Command_Name", "Search", vm => vm.Navigation.SearchTab = "Commands", "RowProjectedCommands", "Search_TabCommands"),
        new("CoreExtensions_Config_SearchSettingsTriggerLabel", "Search", vm => vm.Navigation.SearchTab = "Commands", "RowProjectedSettingsTrigger", "Search_TabCommands",
            DescriptionKey: "CoreExtensions_Config_SearchSettingsTriggerDesc", AliasKey: "CoreExtensions_Alias_SearchSettingsTrigger"),
        new("Settings_SearchSyntax", "Search", vm => vm.Navigation.SearchTab = "Syntax", "TabSearchSyntax",
            DescriptionKey: "SearchSyntax_Hint", AliasKey: "SettingsAlias_SearchSyntax"),
        new("SearchSyntax_Tab_Regex", "Search", vm => { vm.Navigation.SearchTab = "Syntax"; vm.Navigation.SearchSyntaxChapter = "Regex"; }, "TabSearchSyntax", "Settings_SearchSyntax",
            DescriptionKey: "SearchSyntax_Hint", AliasKey: "SettingsAlias_SearchSyntaxRegex"),
        new("SearchSyntax_Tab_SortFilter", "Search", vm => { vm.Navigation.SearchTab = "Syntax"; vm.Navigation.SearchSyntaxChapter = "SortFilter"; }, "TabSearchSyntax", "Settings_SearchSyntax",
            DescriptionKey: "SearchSyntax_Hint"),
        new("SearchSyntax_Tab_Tokens", "Search", vm => { vm.Navigation.SearchTab = "Syntax"; vm.Navigation.SearchSyntaxChapter = "Tokens"; }, "TabSearchSyntax", "Settings_SearchSyntax",
            DescriptionKey: "SearchSyntax_Hint", AliasKey: "SettingsAlias_QueryTokens"),
        new("SearchSyntax_Tab_PathJump", "Search", vm => { vm.Navigation.SearchTab = "Syntax"; vm.Navigation.SearchSyntaxChapter = "PathJump"; }, "TabSearchSyntax", "Settings_SearchSyntax",
            DescriptionKey: "SearchSyntax_Hint"),

        // Windows & Interaction
        new("Settings_Windows", "Windows", DescriptionKey: "Windows_Hint"),
        new("General_LayoutTitle", "Windows", vm => vm.Navigation.WindowsTab = "QuickSearch", "TabLayout",
            DescriptionKey: "Windows_BannerQuickSearchDesc", AliasKey: "SettingsAlias_QuickSearchWindow"),
        new("General_LayoutSectionTitle", "Windows", vm => vm.Navigation.WindowsTab = "QuickSearch", "TabLayout/RowLayoutSectionTitle", "General_LayoutTitle"),
        new("General_LayoutWidth", "Windows", vm => vm.Navigation.WindowsTab = "QuickSearch", "TabLayout/RowLayoutWidth", "General_LayoutTitle", "General_LayoutSectionTitle"),
        new("General_LayoutHeight", "Windows", vm => vm.Navigation.WindowsTab = "QuickSearch", "TabLayout/RowLayoutHeight", "General_LayoutTitle", "General_LayoutSectionTitle"),
        new("General_LayoutDefaultDisplay", "Windows", vm => vm.Navigation.WindowsTab = "QuickSearch", "TabLayout/RowLayoutDefaultDisplay", "General_LayoutTitle", "General_LayoutSectionTitle",
            DescriptionKey: "General_DefaultSearchDisplayHint", AliasKey: "SettingsAlias_MonitorDisplay"),
        new("General_LayoutShowClock", "Windows", vm => vm.Navigation.WindowsTab = "QuickSearch", "TabLayout/RowLayoutShowClock", "General_LayoutTitle", "General_LayoutSectionTitle",
            AliasKey: "SettingsAlias_ShowClock"),
        new("General_LayoutReopenFullWindowOnHotkey", "Windows", vm => vm.Navigation.WindowsTab = "QuickSearch", "TabLayout/RowLayoutReopenFullWindow", "General_LayoutTitle", "General_LayoutSectionTitle"),
        new("General_LayoutLockPosition", "Windows", vm => vm.Navigation.WindowsTab = "QuickSearch", "TabLayout/RowLayoutLockPosition", "General_LayoutTitle", "General_LayoutSectionTitle",
            DescriptionKey: "General_LayoutLockPositionHint", AliasKey: "SettingsAlias_LockPosition"),
        new("General_LayoutAutoFillClipboard", "Windows", vm => vm.Navigation.WindowsTab = "QuickSearch", "TabLayout/RowLayoutAutoFillClipboard", "General_LayoutTitle", "General_LayoutSectionTitle",
            DescriptionKey: "General_LayoutAutoFillClipboardHint", AliasKey: "SettingsAlias_AutoFillClipboard"),
        new("General_LayoutShowCategoryFilter", "Windows", vm => vm.Navigation.WindowsTab = "QuickSearch", "TabLayout/RowLayoutShowCategoryFilter", "General_LayoutTitle", "General_LayoutSectionTitle",
            DescriptionKey: "General_LayoutShowCategoryFilterHint"),
        new("General_LayoutRememberFilter", "Windows", vm => vm.Navigation.WindowsTab = "QuickSearch", "TabLayout/RowLayoutRememberFilter", "General_LayoutTitle", "General_LayoutSectionTitle",
            DescriptionKey: "General_LayoutRememberFilterHint"),
        new("General_LayoutReset", "Windows", vm => vm.Navigation.WindowsTab = "QuickSearch", "TabLayout/RowLayoutReset", "General_LayoutTitle", "General_LayoutSectionTitle"),

        new("General_SearchWindowTitle", "Windows", vm => vm.Navigation.WindowsTab = "FullSearch", "TabSearchWindow",
            DescriptionKey: "Windows_BannerFullSearchDesc", AliasKey: "SettingsAlias_FullSearchWindow"),
        new("General_SearchWindowWidth", "Windows", vm => vm.Navigation.WindowsTab = "FullSearch", "TabSearchWindow/RowSearchWindowWidth", "General_SearchWindowTitle"),
        new("General_SearchWindowHeight", "Windows", vm => vm.Navigation.WindowsTab = "FullSearch", "TabSearchWindow/RowSearchWindowHeight", "General_SearchWindowTitle"),
        new("General_SearchWindowDefaultDisplay", "Windows", vm => vm.Navigation.WindowsTab = "FullSearch", "TabSearchWindow/RowSearchWindowDefaultDisplay", "General_SearchWindowTitle",
            DescriptionKey: "General_DefaultSearchDisplayHint", AliasKey: "SettingsAlias_MonitorDisplay"),
        new("General_SearchWindowReset", "Windows", vm => vm.Navigation.WindowsTab = "FullSearch", "TabSearchWindow/RowSearchWindowReset", "General_SearchWindowTitle"),
        new("General_SearchWindowSingleInstance", "Windows", vm => vm.Navigation.WindowsTab = "FullSearch", "TabSearchWindow/RowSearchWindowSingleInstance", "General_SearchWindowTitle",
            DescriptionKey: "General_SearchWindowSingleInstanceHint"),
        new("General_SearchWindowCloseOnRepeatHotkey", "Windows", vm => vm.Navigation.WindowsTab = "FullSearch", "TabSearchWindow/RowSearchWindowCloseOnRepeatHotkey", "General_SearchWindowTitle",
            DescriptionKey: "General_SearchWindowCloseOnRepeatHotkeyHint"),
        new("General_SidebarGroupOrderTitle", "Windows", vm => vm.Navigation.WindowsTab = "FullSearch", "TabSearchWindow/RowSidebarGroupOrderList", "General_SearchWindowTitle",
            DescriptionKey: "General_SidebarGroupOrderHint"),
        new("General_ColumnOrderTitle", "Windows", vm => vm.Navigation.WindowsTab = "FullSearch", "TabSearchWindow/RowColumnOrderList", "General_SearchWindowTitle",
            DescriptionKey: "General_ColumnOrderHint"),
        new("General_ActionMenuGroupOrderTitle", "Windows", vm => vm.Navigation.WindowsTab = "FullSearch", "TabSearchWindow/RowActionMenuGroupOrderList", "General_SearchWindowTitle",
            DescriptionKey: "General_ActionMenuGroupOrderHint"),

        new("Windows_TabInlineSearch", "Windows", vm => vm.Navigation.WindowsTab = "InlineSearch", "TabInlineSearch",
            DescriptionKey: "Windows_BannerInlineSearchDesc", AliasKey: "SettingsAlias_InlineSearch"),
        new("General_ShowOpenedFoldersInInlineSearch", "Windows", vm => vm.Navigation.WindowsTab = "InlineSearch", "TabInlineSearch/RowShowOpenedFoldersInInlineSearch", "Windows_TabInlineSearch",
            DescriptionKey: "General_ShowOpenedFoldersInInlineSearchDesc", AliasKey: "SettingsAlias_InlineSearch"),
        new("General_AutoFollowFileManagerInDialogs", "Windows", vm => vm.Navigation.WindowsTab = "InlineSearch", "TabInlineSearch/RowAutoFollowFileManagerInDialogs", "Windows_TabInlineSearch",
            DescriptionKey: "General_AutoFollowFileManagerInDialogsDesc", AliasKey: "SettingsAlias_AutoFollowDialog"),
        new("CoreExtensions_Config_InlineSearchGroupLabel", "Windows", vm => vm.Navigation.WindowsTab = "InlineSearch", "TabInlineSearch/RowProjectedInlineBehavior", "Windows_TabInlineSearch",
            AliasKey: "CoreExtensions_Alias_InlineSearchAlwaysOpen"),
        new("General_InlineSearchWindowWidth", "Windows", vm => vm.Navigation.WindowsTab = "InlineSearch", "TabInlineSearch/RowInlineSearchWidth", "Windows_TabInlineSearch",
            DescriptionKey: "General_InlineSearchWindowWidthDesc", AliasKey: "SettingsAlias_InlineSearch"),
        new("General_InlineSearchWindowMaxRows", "Windows", vm => vm.Navigation.WindowsTab = "InlineSearch", "TabInlineSearch/RowInlineSearchMaxRows", "Windows_TabInlineSearch",
            DescriptionKey: "General_InlineSearchWindowMaxRowsDesc", AliasKey: "SettingsAlias_InlineSearch"),
        new("General_InlineSearchDialogMaxRows", "Windows", vm => vm.Navigation.WindowsTab = "InlineSearch", "TabInlineSearch/RowInlineSearchDialogMaxRows", "Windows_TabInlineSearch",
            DescriptionKey: "General_InlineSearchDialogMaxRowsDesc", AliasKey: "SettingsAlias_InlineSearch"),
        new("InlineSearch_PlacementLabel", "Windows", vm => vm.Navigation.WindowsTab = "InlineSearch", "TabInlineSearch/RowInlineSearchPlacement", "Windows_TabInlineSearch",
            DescriptionKey: "InlineSearch_PlacementDesc", AliasKey: "SettingsAlias_InlineSearchPlacement"),
        new("General_OpenFoldersInNewExplorerTabs", "Windows", vm => vm.Navigation.WindowsTab = "InlineSearch", "TabInlineSearch/RowOpenFoldersInNewExplorerTabs", "Windows_TabInlineSearch",
            DescriptionKey: "General_OpenFoldersInNewExplorerTabsHint", AliasKey: "SettingsAlias_FileManager"),
        new("General_DefaultFileManagerEnabled", "Windows", vm => vm.Navigation.WindowsTab = "InlineSearch", "TabInlineSearch/RowDefaultFileManagerEnabled", "Windows_TabInlineSearch",
            DescriptionKey: "General_DefaultFileManagerHint", AliasKey: "SettingsAlias_FileManager"),
        new("General_DefaultFileManagerPath", "Windows", vm => vm.Navigation.WindowsTab = "InlineSearch", "TabInlineSearch/RowDefaultFileManagerPath", "Windows_TabInlineSearch",
            IsVisible: vm => vm.General.FileManager.Enabled, AliasKey: "SettingsAlias_FileManager"),
        new("General_DefaultFileManagerParameter", "Windows", vm => vm.Navigation.WindowsTab = "InlineSearch", "TabInlineSearch/RowDefaultFileManagerParameter", "Windows_TabInlineSearch",
            IsVisible: vm => vm.General.FileManager.Enabled, AliasKey: "SettingsAlias_FileManager"),

        new("General_PreviewWindowTitle", "Windows", vm => vm.Navigation.WindowsTab = "Preview", "TabPreviewWindow",
            DescriptionKey: "Windows_BannerPreviewDesc", AliasKey: "SettingsAlias_PreviewWindow"),
        new("General_PreviewWindowWidth", "Windows", vm => vm.Navigation.WindowsTab = "Preview", "TabPreviewWindow/RowPreviewWindowWidth", "Windows_TabPreview"),
        new("General_PreviewWindowHeight", "Windows", vm => vm.Navigation.WindowsTab = "Preview", "TabPreviewWindow/RowPreviewWindowHeight", "Windows_TabPreview"),
        new("General_PreviewWindowReset", "Windows", vm => vm.Navigation.WindowsTab = "Preview", "TabPreviewWindow/RowPreviewWindowReset", "Windows_TabPreview"),
        new("General_PreviewProvidersTitle", "Windows", vm => vm.Navigation.WindowsTab = "Preview", "TabPreviewProviders",
            DescriptionKey: "General_PreviewProvidersHint", AliasKey: "SettingsAlias_PreviewWindow"),
        new("General_PreviewProvidersListTitle", "Windows", vm => vm.Navigation.WindowsTab = "Preview", "TabPreviewProviders/RowPreviewProvidersList", "Windows_TabPreview",
            DescriptionKey: "General_PreviewProvidersHint"),
        new("General_ThumbnailProvidersListTitle", "Windows", vm => vm.Navigation.WindowsTab = "Preview", "TabPreviewProviders/RowThumbnailProvidersList", "Windows_TabPreview",
            DescriptionKey: "General_ThumbnailProvidersHint"),
        new("Windows_CardThumbnailExtTitle", "Windows", vm => vm.Navigation.WindowsTab = "Preview", "RowProjectedThumbnailExt", "Windows_TabPreview",
            AliasKey: "CoreExtensions_Alias_ThumbnailExtensions"),

        new("Settings_QuickPanel", "Windows", vm => vm.Navigation.WindowsTab = "QuickPanel", "TabQuickPanel",
            DescriptionKey: "Windows_BannerQuickPanelDesc", AliasKey: "SettingsAlias_QuickPanel"),
        new("QuickPanel_Enabled", "Windows", vm => vm.Navigation.WindowsTab = "QuickPanel", "TabQuickPanel/RowQuickPanelEnabled", "Settings_QuickPanel",
            AliasKey: "SettingsAlias_QuickPanel"),
        new("QuickPanel_ThumbnailSize", "Windows", vm => vm.Navigation.WindowsTab = "QuickPanel", "TabQuickPanel/RowQuickPanelThumbnailSize", "Settings_QuickPanel"),
        new("QuickPanel_Workspaces", "Windows", ShowSources, TabLabelKey: "Settings_QuickPanel"),
        new("QuickPanel_AddWorkspace", "Windows", ShowSources, "TabQuickPanel/BtnAddWorkspace", "Settings_QuickPanel", "QuickPanel_Workspaces"),
        new("QuickPanel_DuplicateWorkspace", "Windows", ShowSources, "TabQuickPanel/BtnDuplicateWorkspace", "Settings_QuickPanel", "QuickPanel_Workspaces", HasWorkspace),
        new("QuickPanel_WorkspaceName", "Windows", ShowSources, "TabQuickPanel/RowQuickPanelWorkspaceName", "Settings_QuickPanel", "QuickPanel_Workspaces", HasWorkspace),
        new("QuickPanel_WorkspaceEnabledTooltip", "Windows", ShowSources, "TabQuickPanel/ListQuickPanelWorkspaces/RowWorkspaceEnabled", "Settings_QuickPanel", "QuickPanel_Workspaces", HasWorkspace),
        new("QuickPanel_ProcessesDesc", "Windows", vm => { vm.Navigation.WindowsTab = "QuickPanel"; vm.QuickPanel.SelectedSection = "Workspaces"; vm.QuickPanel.SelectedSubTab = "Processes"; },
            "TabQuickPanel/WorkspaceTabs/RowQuickPanelProcesses", "Settings_QuickPanel", "QuickPanel_TabProcesses", HasWorkspace),
        new("QuickPanel_TabSources", "Windows", ShowSources, "TabQuickPanel/WorkspaceTabs/SourceSection", "Settings_QuickPanel", "QuickPanel_Workspaces", HasWorkspace),
        new("QuickPanel_AddFolder", "Windows", ShowSources, "TabQuickPanel/WorkspaceTabs/SourceSection/BtnAddFolder", "Settings_QuickPanel", "QuickPanel_TabSources", HasWorkspace),
        Source("QuickPanel_SourceVisibleTooltip", "RowSourceIsVisible", expand: false),
        Source("QuickPanel_SourceName", "RowSourceDisplayName", expand: false),
        Source("QuickPanel_SourceDisplay", "RowSourceKind", row => row.IsFolderSource),
        Source("QuickPanel_ViewList", "RowSourceShowAsList"),
        Source("QuickPanel_SortByModified", "RowSourceSortByModified", row => !row.IsRecentFiles),
        Source("QuickPanel_AcceptsDrops", "RowSourceAcceptsDrops", row => row.IsFolderSource),
        Source("QuickPanel_SourcePath", "RowSourcePath", row => row.IsFolderSource),
        Source("QuickPanel_FilterPattern", "RowSourceFilterPattern", row => row.IsFolderSource),
        Source("QuickPanel_Recursive", "RowSourceRecursive", row => row.IsFolderSource && !row.IsRecentFiles),
        Source("QuickPanel_SourceLimit", "RowSourceMaxItems", row => row.IsFolderSource),
        Source("QuickPanel_MaxAge", "RowSourceMaxAgeMinutes", row => row.IsFolderSource && row.IsRecentFiles),
        new("QuickPanel_PluginTabs", "Windows", vm => { vm.Navigation.WindowsTab = "QuickPanel"; vm.QuickPanel.SelectedSection = "PluginTabs"; },
            TabLabelKey: "Settings_QuickPanel", IsVisible: vm => vm.QuickPanel.HasPluginTabs),
        new("QuickPanel_ViewList", "Windows", vm => { vm.Navigation.WindowsTab = "QuickPanel"; vm.QuickPanel.SelectedSection = "PluginTabs"; },
            "TabQuickPanel/QuickPanelPluginTabsList/RowPluginTabViewList", "Settings_QuickPanel", "QuickPanel_PluginTabs",
            IsVisible: vm => vm.QuickPanel.HasPluginTabs),
        new("Windows_CardRecentFilesTitle", "Windows", vm => vm.Navigation.WindowsTab = "QuickPanel", "RowProjectedRecentFiles", "Settings_QuickPanel",
            AliasKey: "CoreExtensions_Alias_RecentFiles"),

        new("General_QuickNavTitle", "Windows", vm => vm.Navigation.WindowsTab = "QuickNavigation", "TabQuickNavigation",
            DescriptionKey: "Windows_BannerQuickNavDesc", AliasKey: "SettingsAlias_QuickNavigation"),
        new("General_QuickNavListTitle", "Windows", vm => vm.Navigation.WindowsTab = "QuickNavigation", "TabQuickNavigation/RowQuickNavList", "General_QuickNavTitle",
            AliasKey: "SettingsAlias_QuickNavigation"),

        // Index & Content Search
        new("Settings_Index", "Index", DescriptionKey: "Index_Hint"),
        new("Settings_LocalDrive", "Index", vm => vm.LocalDrive.SelectedTab = "Local", "TabLocal"),
        new("Index_Enable", "Index", vm => vm.LocalDrive.SelectedTab = "Local", "TabLocal/IndexRows/RowIndexEnabled", "Settings_LocalDrive",
            IsVisible: vm => vm.LocalDrive.LocalDrives.Count > 0),
        new("Local_IndexStatus", "Index", vm => vm.LocalDrive.SelectedTab = "Local", "TabLocal/RowLocalRebuild", "Settings_LocalDrive"),
        new("Local_RebuildBtn", "Index", vm => vm.LocalDrive.SelectedTab = "Local", "TabLocal/RowLocalRebuild", "Settings_LocalDrive"),
        new("Settings_NetworkDrive", "Index", vm => vm.LocalDrive.SelectedTab = "Network", "TabNetwork"),
        new("Index_Enable", "Index", vm => vm.LocalDrive.SelectedTab = "Network", "TabNetwork/IndexRows/RowIndexEnabled", "Settings_NetworkDrive",
            IsVisible: vm => vm.NetworkDrive.NetworkDrives.Count > 0),
        new("Index_RefreshMode", "Index", vm => vm.LocalDrive.SelectedTab = "Network", "TabNetwork/IndexRows/RowRefreshMode", "Settings_NetworkDrive",
            IsVisible: vm => vm.NetworkDrive.NetworkDrives.Count > 0),
        new("Network_IndexStatus", "Index", vm => vm.LocalDrive.SelectedTab = "Network", "TabNetwork/RowNetworkRebuild", "Settings_NetworkDrive"),
        new("Network_RebuildBtn", "Index", vm => vm.LocalDrive.SelectedTab = "Network", "TabNetwork/RowNetworkRebuild", "Settings_NetworkDrive"),
        new("Network_WslSectionTitle", "Index", vm => vm.LocalDrive.SelectedTab = "Wsl", "TabWsl",
            IsVisible: vm => vm.NetworkDrive.IsWslPanelVisible),
        new("Index_Enable", "Index", vm => vm.LocalDrive.SelectedTab = "Wsl", "TabWsl/IndexRows/RowIndexEnabled", "Network_WslSectionTitle",
            IsVisible: vm => vm.NetworkDrive.IsWslPanelVisible),
        new("Index_RefreshMode", "Index", vm => vm.LocalDrive.SelectedTab = "Wsl", "TabWsl/IndexRows/RowRefreshMode", "Network_WslSectionTitle",
            IsVisible: vm => vm.NetworkDrive.IsWslPanelVisible),
        new("Network_IndexStatus", "Index", vm => vm.LocalDrive.SelectedTab = "Wsl", "TabWsl/RowWslRebuild", "Network_WslSectionTitle",
            IsVisible: vm => vm.NetworkDrive.IsWslPanelVisible),
        new("Network_RebuildBtn", "Index", vm => vm.LocalDrive.SelectedTab = "Wsl", "TabWsl/RowWslRebuild", "Network_WslSectionTitle",
            IsVisible: vm => vm.NetworkDrive.IsWslPanelVisible),
        new("Settings_FolderIndex", "Index", vm => vm.LocalDrive.SelectedTab = "Folders", "TabFolders"),
        new("Index_Enable", "Index", vm => vm.LocalDrive.SelectedTab = "Folders", "TabFolders/IndexRows/RowIndexEnabled", "Settings_FolderIndex",
            IsVisible: vm => vm.NetworkDrive.HasFolderIndexes),
        new("Index_RefreshMode", "Index", vm => vm.LocalDrive.SelectedTab = "Folders", "TabFolders/IndexRows/RowRefreshMode", "Settings_FolderIndex",
            IsVisible: vm => vm.NetworkDrive.HasFolderIndexes),
        new("Network_IndexStatus", "Index", vm => vm.LocalDrive.SelectedTab = "Folders", "TabFolders/RowFolderRebuild", "Settings_FolderIndex"),
        new("Network_RebuildBtn", "Index", vm => vm.LocalDrive.SelectedTab = "Folders", "TabFolders/RowFolderRebuild", "Settings_FolderIndex"),
        new("Folder_AddBtn", "Index", vm => vm.LocalDrive.SelectedTab = "Folders", "TabFolders/RowFolderRebuild", "Settings_FolderIndex"),
        new("Index_ContentSearchTitle", "Index", vm => vm.LocalDrive.SelectedTab = "ContentSearch", "RowProjectedContentSearchCore", "Index_TabContentSearch",
            DescriptionKey: "Index_ContentSearchDesc", AliasKey: "ContentSearch_Alias_Folders"),
        new("Index_ContentSearchAdvancedTitle", "Index", vm => vm.LocalDrive.SelectedTab = "ContentSearch", "RowProjectedContentSearchAdvanced", "Index_TabContentSearch",
            AliasKey: "ContentSearch_Alias_Limits"),
        new("Settings_Exclusions", "Index", vm => { vm.LocalDrive.SelectedTab = "Exclusions"; vm.Exclusions.Filter = "All"; }, "TabExclusions/SubTabExclusionsAll",
            DescriptionKey: "Exclusions_Hint", AliasKey: "SettingsAlias_Exclusions"),
        new("Exclusions_SearchExclude", "Index", vm => { vm.LocalDrive.SelectedTab = "Exclusions"; vm.Exclusions.Filter = "Exclude"; }, "TabExclusions/SubTabExclusionsExclude", "Settings_Exclusions",
            AliasKey: "SettingsAlias_ExcludeRule"),
        new("Exclusions_SearchLow", "Index", vm => { vm.LocalDrive.SelectedTab = "Exclusions"; vm.Exclusions.Filter = "Low"; }, "TabExclusions/SubTabExclusionsLow", "Settings_Exclusions",
            AliasKey: "SettingsAlias_LowPriorityRule"),
        new("Exclusions_SearchNormal", "Index", vm => { vm.LocalDrive.SelectedTab = "Exclusions"; vm.Exclusions.Filter = "Normal"; }, "TabExclusions/SubTabExclusionsNormal", "Settings_Exclusions"),
        new("Exclusions_SearchHigh", "Index", vm => { vm.LocalDrive.SelectedTab = "Exclusions"; vm.Exclusions.Filter = "High"; }, "TabExclusions/SubTabExclusionsHigh", "Settings_Exclusions",
            AliasKey: "SettingsAlias_HighPriorityRule"),
        new("Exclusions_AlwaysTop", "Index", vm => { vm.LocalDrive.SelectedTab = "Exclusions"; vm.Exclusions.Filter = "High"; },
            "TabExclusions/IndexRows/RowAlwaysTop", "Settings_Exclusions", "Exclusions_SearchHigh",
            vm => vm.Exclusions.Rules.Any(rule => rule.CanPin && !rule.IsEditing),
            DescriptionKey: "Exclusions_AlwaysTopTooltip", AliasKey: "SettingsAlias_AlwaysTop"),

        // Hotkeys
        new("Settings_Hotkeys", "Hotkeys", AliasKey: "SettingsAlias_Hotkeys"),
        new("Hotkeys_Tab_Global", "Hotkeys", vm => vm.Hotkeys.SelectedTab = "Global", "TabGlobal"),
        new("Hotkeys_GroupGlobal", "Hotkeys", vm => vm.Hotkeys.SelectedTab = "Global", "TabGlobal/RowGroupGlobal", "Hotkeys_Tab_Global"),
        new("Hotkeys_ToggleLabel", "Hotkeys", vm => vm.Hotkeys.SelectedTab = "Global", "TabGlobal/RowToggleHotkey", "Hotkeys_Tab_Global",
            AliasKey: "SettingsAlias_ToggleHotkey"),
        new("Hotkeys_OpenFullWindowByDefault", "Hotkeys", vm => vm.Hotkeys.SelectedTab = "Global", "TabGlobal/RowOpenFullWindowByDefault", "Hotkeys_Tab_Global"),
        new("Hotkeys_AllowInFullscreen", "Hotkeys", vm => vm.Hotkeys.SelectedTab = "Global", "TabGlobal/RowAllowHotkeysInFullscreen", "Hotkeys_Tab_Global",
            AliasKey: "SettingsAlias_FullscreenHotkey"),
        new("Hotkeys_QuickSwitchLabel", "Hotkeys", vm => vm.Hotkeys.SelectedTab = "Global", "TabGlobal/RowQuickSwitch", "Hotkeys_Tab_Global",
            AliasKey: "SettingsAlias_QuickSwitch"),
        new("Hotkeys_SelectionTitle", "Hotkeys", vm => vm.Hotkeys.SelectedTab = "Global", "TabGlobal/RowSelectionTitle", "Hotkeys_Tab_Global"),
        new("Hotkeys_SelectNextItem", "Hotkeys", vm => vm.Hotkeys.SelectedTab = "Global", "TabGlobal/RowSelectNext", "Hotkeys_Tab_Global"),
        new("Hotkeys_SelectPreviousItem", "Hotkeys", vm => vm.Hotkeys.SelectedTab = "Global", "TabGlobal/RowSelectPrevious", "Hotkeys_Tab_Global"),
        new("Hotkeys_SelectJumpItem", "Hotkeys", vm => vm.Hotkeys.SelectedTab = "Global", "TabGlobal/RowSelectJump", "Hotkeys_Tab_Global"),
        new("Hotkeys_SelectActions", "Hotkeys", vm => vm.Hotkeys.SelectedTab = "Global", "TabGlobal/RowSelectActions", "Hotkeys_Tab_Global"),
        new("Hotkeys_SelectComplete", "Hotkeys", vm => vm.Hotkeys.SelectedTab = "Global", "TabGlobal/RowSelectComplete", "Hotkeys_Tab_Global"),
        new("Hotkeys_SelectQuickLook", "Hotkeys", vm => vm.Hotkeys.SelectedTab = "Global", "TabGlobal/RowSelectQuickLook", "Hotkeys_Tab_Global",
            AliasKey: "SettingsAlias_PreviewWindow"),
        new("Hotkeys_CycleCategory", "Hotkeys", vm => vm.Hotkeys.SelectedTab = "Global", "TabGlobal/RowCycleCategory", "Hotkeys_Tab_Global"),
        new("Hotkeys_KeywordHistoryPrevious", "Hotkeys", vm => vm.Hotkeys.SelectedTab = "Global", "TabGlobal/RowKeywordHistoryPrevious", "Hotkeys_Tab_Global"),
        new("Hotkeys_KeywordHistoryNext", "Hotkeys", vm => vm.Hotkeys.SelectedTab = "Global", "TabGlobal/RowKeywordHistoryNext", "Hotkeys_Tab_Global"),
        new("Hotkeys_KeywordHistoryDelete", "Hotkeys", vm => vm.Hotkeys.SelectedTab = "Global", "TabGlobal/RowKeywordHistoryDelete", "Hotkeys_Tab_Global"),
        new("Hotkeys_OpenFullWindow", "Hotkeys", vm => vm.Hotkeys.SelectedTab = "Global", "TabGlobal/RowOpenFullWindow", "Hotkeys_Tab_Global"),
        new("Hotkeys_LocalSendSendWindow", "Hotkeys", vm => vm.Hotkeys.SelectedTab = "Global", "TabGlobal/RowLocalSendSendWindow", "Hotkeys_Tab_Global"),
        new("Hotkeys_StayOpen", "Hotkeys", vm => vm.Hotkeys.SelectedTab = "Global", "TabGlobal/RowStayOpen", "Hotkeys_Tab_Global"),
        new("Hotkeys_QuickPanel", "Hotkeys", vm => vm.Hotkeys.SelectedTab = "Global", "TabGlobal/RowQuickPanel", "Hotkeys_Tab_Global",
            AliasKey: "SettingsAlias_QuickPanel"),
        new("Hotkeys_GroupQuickNav", "Hotkeys", vm => vm.Hotkeys.SelectedTab = "Global", "TabGlobal/RowGroupQuickNav", "Hotkeys_Tab_Global",
            AliasKey: "SettingsAlias_QuickNavigation"),
        new("Hotkeys_QuickNavDoubleClick", "Hotkeys", vm => vm.Hotkeys.SelectedTab = "Global", "TabGlobal/RowQuickNavDoubleClick", "Hotkeys_Tab_Global",
            AliasKey: "SettingsAlias_QuickNavigation"),
        new("Hotkeys_QuickNavMiddleClick", "Hotkeys", vm => vm.Hotkeys.SelectedTab = "Global", "TabGlobal/RowQuickNavMiddleClick", "Hotkeys_Tab_Global",
            AliasKey: "SettingsAlias_QuickNavigation"),
        new("Hotkeys_QuickNavHotkey", "Hotkeys", vm => vm.Hotkeys.SelectedTab = "Global", "TabGlobal/RowQuickNavHotkey", "Hotkeys_Tab_Global",
            AliasKey: "SettingsAlias_QuickNavigation"),
        new("Hotkeys_Tab_PluginActions", "Hotkeys", vm => vm.Hotkeys.SelectedTab = "PluginActions", "TabPluginActions"),
        new("Settings_Blacklist", "Hotkeys", vm => vm.Hotkeys.SelectedTab = "Blacklist", "TabBlacklist",
            AliasKey: "SettingsAlias_Blacklist"),
        new("Blacklist_GlobalTitle", "Hotkeys", vm => vm.Hotkeys.SelectedTab = "Blacklist", "TabBlacklist/RowBlacklistGlobal", "Settings_Blacklist"),
        new("QuickPanel_BlacklistTitle", "Windows", vm => vm.Navigation.WindowsTab = "QuickPanel", "RowQuickPanelBlacklist", "Windows_TabQuickPanel",
            DescriptionKey: "QuickPanel_BlacklistDesc", AliasKey: "SettingsAlias_Blacklist"),

        // Library & History
        new("Settings_Library", "Library", DescriptionKey: "Library_Hint"),
        new("Settings_Favorites", "Library", vm => vm.Navigation.LibraryTab = "Favorites", "TabFavorites"),
        new("Favorites_Title", "Library", vm => vm.Navigation.LibraryTab = "Favorites", "TabFavorites"),
        new("Favorites_AddCardTitle", "Library", vm => vm.Navigation.LibraryTab = "Favorites", "TabFavorites/RowAddCardTitle", "Settings_Favorites"),
        new("Favorites_FieldName", "Library", vm => vm.Navigation.LibraryTab = "Favorites", "TabFavorites/RowFieldName", "Settings_Favorites", "Favorites_AddCardTitle"),
        new("Favorites_FieldPath", "Library", vm => vm.Navigation.LibraryTab = "Favorites", "TabFavorites/RowFieldPath", "Settings_Favorites", "Favorites_AddCardTitle"),
        new("Favorites_FieldHotkey", "Library", vm => vm.Navigation.LibraryTab = "Favorites", "TabFavorites/FavoriteItems/RowFieldHotkey", "Settings_Favorites", "Favorites_ListTitle",
            IsVisible: vm => vm.Favorites.Items.Any(item => !item.IsEditing)),
        new("Common_ClearInvalid", "Library", vm => vm.Navigation.LibraryTab = "Favorites", "TabFavorites/BtnClearInvalid", "Settings_Favorites", IsVisible: vm => vm.Favorites.HasItems),
        new("Favorites_ClearList", "Library", vm => vm.Navigation.LibraryTab = "Favorites", "TabFavorites/BtnClearFavorites", "Settings_Favorites", IsVisible: vm => vm.Favorites.HasItems),
        new("Favorites_ListTitle", "Library", vm => vm.Navigation.LibraryTab = "Favorites", "TabFavorites/RowListTitle", "Settings_Favorites"),

        new("Settings_QuickLaunch", "Windows", vm => vm.Navigation.WindowsTab = "QuickLaunch", "TabQuickLaunch"),
        new("QuickLaunch_Enabled", "Windows", vm => vm.Navigation.WindowsTab = "QuickLaunch", "TabQuickLaunch/RowQuickLaunchEnabled", "Settings_QuickLaunch"),
        new("QuickLaunch_ShowShortcutBadges", "Windows", vm => vm.Navigation.WindowsTab = "QuickLaunch", "TabQuickLaunch/RowQuickLaunchShowShortcutBadges", "Settings_QuickLaunch"),
        new("QuickLaunch_ItemsTitle", "Windows", vm => { vm.Navigation.WindowsTab = "QuickLaunch"; vm.QuickLaunch.SelectedSection = "Items"; }, "TabQuickLaunch/RowQuickLaunchItemsTitle", "Settings_QuickLaunch"),
        new("QuickLaunch_ClearList", "Windows", vm => { vm.Navigation.WindowsTab = "QuickLaunch"; vm.QuickLaunch.SelectedSection = "Items"; }, "TabQuickLaunch/BtnClearQuickLaunch", "Settings_QuickLaunch", "QuickLaunch_ItemsTitle",
            IsVisible: vm => vm.QuickLaunch.HasItems),
        new("QuickLaunch_SourceTitle", "Windows", vm => { vm.Navigation.WindowsTab = "QuickLaunch"; vm.QuickLaunch.SelectedSection = "Sources"; }, "TabQuickLaunch/RowQuickLaunchSourceTitle", "Settings_QuickLaunch"),

        new("Settings_History", "Library", vm => vm.Navigation.LibraryTab = "History", "TabHistory"),
        new("Settings_History_Tab_Search", "Library", vm => { vm.Navigation.LibraryTab = "History"; vm.History.SelectedTab = "Search"; }, "TabHistory/TabSearchHistory", "Settings_History"),
        new("Settings_History_Enable", "Library", vm => { vm.Navigation.LibraryTab = "History"; vm.History.SelectedTab = "Search"; }, "TabHistory/TabSearchHistory/ChkEnable", "Settings_History", "Settings_History_Tab_Search"),
        new("Settings_History_Clear_All", "Library", vm => { vm.Navigation.LibraryTab = "History"; vm.History.SelectedTab = "Search"; }, "TabHistory/TabSearchHistory/BtnClearAll", "Settings_History", "Settings_History_Tab_Search"),
        new("Settings_History_Tab_Keyword", "Library", vm => { vm.Navigation.LibraryTab = "History"; vm.History.SelectedTab = "Keyword"; }, "TabHistory/TabKeywordHistory", "Settings_History"),
        new("Settings_History_Enable", "Library", vm => { vm.Navigation.LibraryTab = "History"; vm.History.SelectedTab = "Keyword"; }, "TabHistory/TabKeywordHistory/ChkEnable", "Settings_History", "Settings_History_Tab_Keyword"),
        new("Settings_History_Clear_All", "Library", vm => { vm.Navigation.LibraryTab = "History"; vm.History.SelectedTab = "Keyword"; }, "TabHistory/TabKeywordHistory/BtnClearAll", "Settings_History", "Settings_History_Tab_Keyword"),
        new("Settings_History_Tab_Associations", "Library", vm => { vm.Navigation.LibraryTab = "History"; vm.History.SelectedTab = "Associations"; }, "TabHistory/TabQueryAssociations", "Settings_History"),
        new("Settings_History_Enable", "Library", vm => { vm.Navigation.LibraryTab = "History"; vm.History.SelectedTab = "Associations"; }, "TabHistory/TabQueryAssociations/ChkEnable", "Settings_History", "Settings_History_Tab_Associations"),
        new("Settings_History_Clear_All", "Library", vm => { vm.Navigation.LibraryTab = "History"; vm.History.SelectedTab = "Associations"; }, "TabHistory/TabQueryAssociations/BtnClearAll", "Settings_History", "Settings_History_Tab_Associations"),
        new("Settings_History_Tab_DialogFolders", "Library", SelectDialogFolders, "TabHistory/TabDialogFolders", "Settings_History", DescriptionKey: "Settings_History_DialogFoldersHint"),
        new("Settings_History_Enable", "Library", SelectDialogFolders, "TabHistory/TabDialogFolders/ChkEnable", "Settings_History", "Settings_History_Tab_DialogFolders"),
        new("Settings_History_DialogFolderLimit", "Library", SelectDialogFolders, "TabHistory/TabDialogFolders/FolderLimit", "Settings_History", "Settings_History_Tab_DialogFolders"),
        new("Settings_History_Clear_All", "Library", SelectDialogFolders, "TabHistory/TabDialogFolders/BtnClearAll", "Settings_History", "Settings_History_Tab_DialogFolders"),

        // LocalSend
        new("Settings_LocalSend_Title", "LocalSend", DescriptionKey: "Settings_LocalSend_Description", AliasKey: "SettingsAlias_LocalSend"),
        new("Settings_LocalSend_Enable", "LocalSend", TargetElementName: "RowLocalSendEnable", DescriptionKey: "Settings_LocalSend_EnableDesc", AliasKey: "SettingsAlias_LocalSend"),
        new("Settings_LocalSend_DeviceAlias", "LocalSend", TargetElementName: "RowLocalSendDeviceAlias"),
        new("Settings_LocalSend_DiscoveryTimeout", "LocalSend", TargetElementName: "RowLocalSendDiscoveryTimeout"),
        new("Settings_LocalSend_Port", "LocalSend", TargetElementName: "RowLocalSendPort"),
        new("Settings_LocalSend_ReceivePin", "LocalSend", TargetElementName: "RowLocalSendReceivePin"),
        new("Settings_LocalSend_EnableHttps", "LocalSend", TargetElementName: "RowLocalSendEnableHttps"),
        new("Settings_LocalSend_CreateChecksums", "LocalSend", TargetElementName: "RowLocalSendCreateChecksums"),
        new("Settings_LocalSend_VerifyChecksums", "LocalSend", TargetElementName: "RowLocalSendVerifyChecksums"),
        new("Settings_LocalSend_QuickSave", "LocalSend", TargetElementName: "RowLocalSendQuickSave"),
        new("Settings_LocalSend_DownloadDir", "LocalSend", TargetElementName: "RowLocalSendDownloadDir", IsVisible: vm => vm.LocalSend.QuickSave),

        // Plugins
        new("Settings_Plugins", "Plugins"),
        new("Plugins_TabManagement", "Plugins", vm => vm.Plugins.IsRuntimeStatusTab = false, "TabManagement"),
        new("Plugins_TabRuntimeStatus", "Plugins", vm => vm.Plugins.IsRuntimeStatusTab = true, "TabRuntimeStatus"),

        // Appearance & Language
        new("Settings_Appearance", "Appearance", DescriptionKey: "Appearance_Hint", AliasKey: "SettingsAlias_Appearance"),
        new("General_LangSelect", "Appearance", TargetElementName: "RowLangSelect", AliasKey: "SettingsAlias_Language"),
        new("Appearance_ModeGroupTitle", "Appearance", TargetElementName: "RowThemeModeCards", AliasKey: "SettingsAlias_Appearance"),
        new("Appearance_ModeLight", "Appearance", TargetElementName: "RowThemeModeCards", TabLabelKey: "Appearance_ModeGroupTitle"),
        new("Appearance_ModeDark", "Appearance", TargetElementName: "RowThemeModeCards", TabLabelKey: "Appearance_ModeGroupTitle", AliasKey: "SettingsAlias_DarkMode"),
        new("Appearance_ModeFollowSystem", "Appearance", TargetElementName: "RowThemeModeCards", TabLabelKey: "Appearance_ModeGroupTitle"),
        new("General_ThemeSelect", "Appearance", TargetElementName: "RowThemeCards",
            IsVisible: vm => vm.Appearance.IsManualThemeEnabled, AliasKey: "SettingsAlias_Appearance"),
        new("General_ThemeLightSelect", "Appearance", TargetElementName: "RowThemeLightCards",
            IsVisible: vm => vm.Appearance.FollowSystem),
        new("General_ThemeDarkSelect", "Appearance", TargetElementName: "RowThemeDarkCards",
            IsVisible: vm => vm.Appearance.FollowSystem),
        new("Appearance_FontSizeGroupTitle", "Appearance", TargetElementName: "RowUiFontSize",
            DescriptionKey: "Appearance_FontSizeHint", AliasKey: "SettingsAlias_FontSize"),
        new("Appearance_FontGroupTitle", "Appearance", TargetElementName: "RowUiFontSettings",
            DescriptionKey: "Appearance_FontHint", AliasKey: "SettingsAlias_Font"),

        // System & Maintenance
        new("Settings_System", "System", DescriptionKey: "System_Hint"),
        new("System_TabStartupUpdates", "System", vm => vm.Navigation.SystemTab = "StartupUpdates", "TabStartupUpdates"),
        new("General_Startup", "System", vm => vm.Navigation.SystemTab = "StartupUpdates", "TabStartupUpdates/RowStartup", "System_TabStartupUpdates",
            AliasKey: "SettingsAlias_Startup"),
        new("General_HideTrayIcon", "System", vm => vm.Navigation.SystemTab = "StartupUpdates", "TabStartupUpdates/RowHideTrayIcon", "System_TabStartupUpdates",
            AliasKey: "SettingsAlias_HideTrayIcon"),
        new("General_ElevatedHook", "System", vm => vm.Navigation.SystemTab = "StartupUpdates", "TabStartupUpdates/RowElevatedHook", "System_TabStartupUpdates",
            DescriptionKey: "General_ElevatedHookHint", AliasKey: "SettingsAlias_ElevatedHook"),
        new("General_AutoCheckUpdates", "System", vm => vm.Navigation.SystemTab = "StartupUpdates", "TabStartupUpdates/RowAutoCheckUpdates", "System_TabStartupUpdates",
            AliasKey: "SettingsAlias_Updates"),
        new("General_AutoSilentUpdate", "System", vm => vm.Navigation.SystemTab = "StartupUpdates", "TabStartupUpdates/RowAutoSilentUpdate", "System_TabStartupUpdates",
            AliasKey: "SettingsAlias_Updates"),
        new("General_GitHubMirrors", "System", vm => vm.Navigation.SystemTab = "StartupUpdates", "TabStartupUpdates/RowGitHubMirrors", "System_TabStartupUpdates",
            DescriptionKey: "General_GitHubMirrorsHint", AliasKey: "SettingsAlias_UpdateMirrors"),
        new("General_GitHubToken", "System", vm => vm.Navigation.SystemTab = "StartupUpdates", "TabStartupUpdates/RowGitHubToken", "System_TabStartupUpdates",
            DescriptionKey: "General_GitHubTokenHint", AliasKey: "SettingsAlias_UpdateMirrors"),
        new("General_GitLabToken", "System", vm => vm.Navigation.SystemTab = "StartupUpdates", "TabStartupUpdates/RowGitLabToken", "System_TabStartupUpdates",
            DescriptionKey: "General_GitLabTokenHint", AliasKey: "SettingsAlias_UpdateMirrors"),

        new("System_TabDiagnostics", "System", vm => vm.Navigation.SystemTab = "Diagnostics", "TabDiagnostics"),
        new("General_EnableEverythingIpc", "System", vm => vm.Navigation.SystemTab = "Diagnostics", "TabDiagnostics/RowEnableEverythingIpc", "System_TabDiagnostics",
            DescriptionKey: "General_EnableEverythingIpcDesc", AliasKey: "SettingsAlias_EverythingIpc"),
        new("General_HardwareAcceleration", "System", vm => vm.Navigation.SystemTab = "Diagnostics", "TabDiagnostics/RowHardwareAcceleration", "System_TabDiagnostics",
            AliasKey: "SettingsAlias_HardwareAcceleration"),
        new("General_LogLevel", "System", vm => vm.Navigation.SystemTab = "Diagnostics", "TabDiagnostics/RowLogLevel", "System_TabDiagnostics"),
        new("General_EnableRankingDetailsExport", "System", vm => vm.Navigation.SystemTab = "Diagnostics", "TabDiagnostics/RowEnableRankingDetailsExport", "System_TabDiagnostics",
            DescriptionKey: "General_EnableRankingDetailsExportDesc"),
        new("Settings_Service", "System", vm => vm.Navigation.SystemTab = "Diagnostics", "TabDiagnostics/SubPageService", "System_TabDiagnostics"),
        new("Service_Title", "System", vm => vm.Navigation.SystemTab = "Diagnostics", "TabDiagnostics/SubPageService", "System_TabDiagnostics"),
        new("Service_ActionInstall", "System", vm => vm.Navigation.SystemTab = "Diagnostics", "TabDiagnostics/SubPageService/RowActionInstall", "System_TabDiagnostics",
            IsVisible: vm => vm.Service.InstallButtonVisibility == Visibility.Visible),
        new("Service_ClearLog", "System", vm => vm.Navigation.SystemTab = "Diagnostics", "TabDiagnostics/SubPageService/RowClearLog", "System_TabDiagnostics"),
        new("Service_LogTab_App", "System", vm => { vm.Navigation.SystemTab = "Diagnostics"; vm.Log.SelectedTab = "App"; }, TabLabelKey: "System_TabDiagnostics"),
        new("Service_LogTab_Hook", "System", vm => { vm.Navigation.SystemTab = "Diagnostics"; vm.Log.SelectedTab = "Hook"; }, TabLabelKey: "System_TabDiagnostics"),
        new("Service_LogTab_Service", "System", vm => { vm.Navigation.SystemTab = "Diagnostics"; vm.Log.SelectedTab = "Service"; }, TabLabelKey: "System_TabDiagnostics"),

        new("Settings_About", "System", vm => vm.Navigation.SystemTab = "BackupAbout", "TabBackupAbout"),
        new("About_Homepage", "System", vm => vm.Navigation.SystemTab = "BackupAbout", "TabBackupAbout/RowHomepage", "System_TabBackupAbout"),
        new("About_UserGuide", "System", vm => vm.Navigation.SystemTab = "BackupAbout", "TabBackupAbout/RowUserGuide", "System_TabBackupAbout"),
        new("About_CheckUpdate", "System", vm => vm.Navigation.SystemTab = "BackupAbout", "TabBackupAbout/BtnCheckUpdate", "System_TabBackupAbout",
            DescriptionKey: "About_UpdateStatusHint", AliasKey: "SettingsAlias_Updates"),
        new("About_ExportConfig", "System", vm => vm.Navigation.SystemTab = "BackupAbout", "TabBackupAbout/BtnExportConfig", "System_TabBackupAbout", "About_ConfigSection",
            AliasKey: "SettingsAlias_ConfigBackup"),
        new("About_ImportConfig", "System", vm => vm.Navigation.SystemTab = "BackupAbout", "TabBackupAbout/BtnImportConfig", "System_TabBackupAbout", "About_ConfigSection",
            AliasKey: "SettingsAlias_ConfigBackup"),
        new("About_RestoreConfig", "System", vm => vm.Navigation.SystemTab = "BackupAbout", "TabBackupAbout/BtnRestoreConfig", "System_TabBackupAbout", "About_ConfigSection",
            AliasKey: "SettingsAlias_ConfigBackup"),
        new("About_UserDataDir", "System", vm => vm.Navigation.SystemTab = "BackupAbout", "TabBackupAbout/RowUserConfigDir", "System_TabBackupAbout"),
        new("About_MachineDataDir", "System", vm => vm.Navigation.SystemTab = "BackupAbout", "TabBackupAbout/RowSystemConfigDir", "System_TabBackupAbout"),
    };

    private static bool HasWorkspace(SettingsViewModel vm) => vm.QuickPanel.SelectedTab != null;

    private static void ShowSources(SettingsViewModel vm)
    {
        vm.Navigation.WindowsTab = "QuickPanel";
        vm.QuickPanel.SelectedSection = "Workspaces";
        vm.QuickPanel.SelectedSubTab = "Sources";
    }

    // Match the first applicable row in the current workspace. Expanding options is UI-only;
    // selecting another workspace would change the saved active workspace.
    private static SettingsSearchEntry Source(string label, string target,
        Func<QuickPanelSourceRowViewModel, bool>? matches = null, bool expand = true)
    {
        QuickPanelSourceRowViewModel? First(SettingsViewModel vm) =>
            vm.QuickPanel.SelectedTab?.Sources.FirstOrDefault(row => matches == null || matches(row));

        return new(label, "Windows", vm =>
        {
            ShowSources(vm);
            if (expand && First(vm) is { } source)
                source.IsExpanded = true;
        }, "TabQuickPanel/WorkspaceTabs/SourceSection/ListQuickPanelSources/" + target,
            "Settings_QuickPanel", "QuickPanel_TabSources", vm => First(vm) != null);
    }
}

public sealed record SettingsSearchResultItem(
    string Label,
    string SectionLabel,
    string Section,
    Action<SettingsViewModel>? Activate,
    string? TargetElementName = null,
    SettingsSearchDynamicReveal? Reveal = null,
    string Description = "",
    string Aliases = "",
    string? MatchedAlias = null);

public sealed record SettingsSearchDynamicReveal(string ListElementName, object GroupItem, object? ChildItem = null);
