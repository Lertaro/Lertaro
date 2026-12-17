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
    public static IReadOnlyList<SettingsSearchEntry> Entries { get; } = new List<SettingsSearchEntry>
    {
        // Service Status -- not wrapped in a ScrollViewer, so BringIntoView is a no-op; the row anchors
        // still drive the highlight flash.
        new("Settings_Service", "Service"),
        new("Service_Title", "Service"),
        new("Service_ActionInstall", "Service", TargetElementName: "RowActionInstall",
            IsVisible: vm => vm.Service.InstallButtonVisibility == Visibility.Visible),
        new("Service_ClearLog", "Service", TargetElementName: "RowClearLog"),
        new("Service_LogTab_App", "Service", vm => vm.Log.SelectedTab = "App"),
        new("Service_LogTab_Hook", "Service", vm => vm.Log.SelectedTab = "Hook"),
        new("Service_LogTab_Service", "Service", vm => vm.Log.SelectedTab = "Service"),

        // Index
        new("Settings_Index", "Index"),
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

        // General
        new("Settings_General", "General"),
        new("General_SysTitle", "General", vm => vm.General.SelectedTab = "System", "TabSystem"),
        new("General_Startup", "General", vm => vm.General.SelectedTab = "System", "TabSystem/RowStartup", "General_SysTitle",
            AliasKey: "SettingsAlias_Startup"),
        new("General_ElevatedHook", "General", vm => vm.General.SelectedTab = "System", "TabSystem/RowElevatedHook", "General_SysTitle",
            DescriptionKey: "General_ElevatedHookHint", AliasKey: "SettingsAlias_ElevatedHook"),
        new("General_AutoCheckUpdates", "General", vm => vm.General.SelectedTab = "System", "TabSystem/RowAutoCheckUpdates", "General_SysTitle",
            AliasKey: "SettingsAlias_Updates"),
        new("General_AutoSilentUpdate", "General", vm => vm.General.SelectedTab = "System", "TabSystem/RowAutoSilentUpdate", "General_SysTitle",
            AliasKey: "SettingsAlias_Updates"),
        new("General_GitHubMirrors", "General", vm => vm.General.SelectedTab = "System", "TabSystem/RowGitHubMirrors", "General_SysTitle",
            DescriptionKey: "General_GitHubMirrorsHint", AliasKey: "SettingsAlias_UpdateMirrors"),
        new("General_GitLabToken", "General", vm => vm.General.SelectedTab = "System", "TabSystem/RowGitLabToken", "General_SysTitle",
            DescriptionKey: "General_GitLabTokenHint", AliasKey: "SettingsAlias_UpdateMirrors"),
        new("General_GitHubToken", "General", vm => vm.General.SelectedTab = "System", "TabSystem/RowGitHubToken", "General_SysTitle",
            DescriptionKey: "General_GitHubTokenHint", AliasKey: "SettingsAlias_UpdateMirrors"),
        new("General_HardwareAcceleration", "General", vm => vm.General.SelectedTab = "System", "TabSystem/RowHardwareAcceleration", "General_SysTitle",
            AliasKey: "SettingsAlias_HardwareAcceleration"),
        new("General_HideTrayIcon", "General", vm => vm.General.SelectedTab = "System", "TabSystem/RowHideTrayIcon", "General_SysTitle",
            AliasKey: "SettingsAlias_HideTrayIcon"),
        new("General_EnableEverythingIpc", "General", vm => vm.General.SelectedTab = "System", "TabSystem/RowEnableEverythingIpc", "General_SysTitle",
            DescriptionKey: "General_EnableEverythingIpcDesc", AliasKey: "SettingsAlias_EverythingIpc"),
        new("General_EnableFuzzyMatch", "General", vm => vm.General.SelectedTab = "System", "TabSystem/RowEnableFuzzyMatch", "General_SysTitle",
            DescriptionKey: "General_EnableFuzzyMatchDesc", AliasKey: "SettingsAlias_FuzzyMatch"),
        new("General_OrFirstPrecedence", "General", vm => vm.General.SelectedTab = "System", "TabSystem/RowOrFirstPrecedence", "General_SysTitle",
            DescriptionKey: "General_OrFirstPrecedenceDesc", AliasKey: "SettingsAlias_OrFirstPrecedence"),
        new("General_KeepSearchText", "General", vm => vm.General.SelectedTab = "System", "TabSystem/RowKeepSearchText", "General_SysTitle",
            DescriptionKey: "General_KeepSearchTextHint", AliasKey: "SettingsAlias_KeepSearchText"),
        new("General_ShowOpenedFoldersInInlineSearch", "General", vm => vm.General.SelectedTab = "System", "TabSystem/RowShowOpenedFoldersInInlineSearch", "General_SysTitle",
            DescriptionKey: "General_ShowOpenedFoldersInInlineSearchDesc", AliasKey: "SettingsAlias_InlineSearch"),
        new("General_AutoFollowFileManagerInDialogs", "General", vm => vm.General.SelectedTab = "System", "TabSystem/RowAutoFollowFileManagerInDialogs", "General_SysTitle",
            DescriptionKey: "General_AutoFollowFileManagerInDialogsDesc", AliasKey: "SettingsAlias_AutoFollowDialog"),
        new("General_InlineSearchWindowWidth", "General", vm => vm.General.SelectedTab = "System", "TabSystem/RowInlineSearchWidth", "General_SysTitle",
            DescriptionKey: "General_InlineSearchWindowWidthDesc", AliasKey: "SettingsAlias_InlineSearch"),
        new("General_InlineSearchWindowMaxRows", "General", vm => vm.General.SelectedTab = "System", "TabSystem/RowInlineSearchMaxRows", "General_SysTitle",
            DescriptionKey: "General_InlineSearchWindowMaxRowsDesc", AliasKey: "SettingsAlias_InlineSearch"),
        new("General_InlineSearchDialogMaxRows", "General", vm => vm.General.SelectedTab = "System", "TabSystem/RowInlineSearchDialogMaxRows", "General_SysTitle",
            DescriptionKey: "General_InlineSearchDialogMaxRowsDesc", AliasKey: "SettingsAlias_InlineSearch"),
        new("General_GlobalTokenPrefix", "General", vm => vm.General.SelectedTab = "System", "TabSystem/RowGlobalTokenPrefix", "General_SysTitle",
            DescriptionKey: "General_GlobalTokenPrefixDesc", AliasKey: "SettingsAlias_QueryTokens"),
        new("General_LogLevel", "General", vm => vm.General.SelectedTab = "System", "TabSystem/RowLogLevel", "General_SysTitle"),
        new("General_EnableRankingDetailsExport", "General", vm => vm.General.SelectedTab = "System", "TabSystem/RowEnableRankingDetailsExport", "General_SysTitle",
            DescriptionKey: "General_EnableRankingDetailsExportDesc"),
        new("General_LangSelect", "General", vm => vm.General.SelectedTab = "System", "TabSystem/RowLangSelect", "General_SysTitle",
            AliasKey: "SettingsAlias_Language"),
        new("General_OpenFoldersInNewExplorerTabs", "General", vm => vm.General.SelectedTab = "System", "TabSystem/RowOpenFoldersInNewExplorerTabs", "General_SysTitle",
            DescriptionKey: "General_OpenFoldersInNewExplorerTabsHint", AliasKey: "SettingsAlias_FileManager"),
        new("General_DefaultFileManagerEnabled", "General", vm => vm.General.SelectedTab = "System", "TabSystem/RowDefaultFileManagerEnabled", "General_SysTitle",
            DescriptionKey: "General_DefaultFileManagerHint", AliasKey: "SettingsAlias_FileManager"),
        new("General_DefaultFileManagerPath", "General", vm => vm.General.SelectedTab = "System", "TabSystem/RowDefaultFileManagerPath", "General_SysTitle",
            IsVisible: vm => vm.General.FileManager.Enabled, AliasKey: "SettingsAlias_FileManager"),
        new("General_DefaultFileManagerParameter", "General", vm => vm.General.SelectedTab = "System", "TabSystem/RowDefaultFileManagerParameter", "General_SysTitle",
            IsVisible: vm => vm.General.FileManager.Enabled, AliasKey: "SettingsAlias_FileManager"),
        new("General_LayoutTitle", "General", vm => vm.General.SelectedTab = "Layout", "TabLayout",
            DescriptionKey: "General_LayoutHint", AliasKey: "SettingsAlias_QuickSearchWindow"),
        new("General_LayoutSectionTitle", "General", vm => vm.General.SelectedTab = "Layout", "TabLayout/RowLayoutSectionTitle", "General_LayoutTitle"),
        new("General_LayoutWidth", "General", vm => vm.General.SelectedTab = "Layout", "TabLayout/RowLayoutWidth", "General_LayoutTitle", "General_LayoutSectionTitle"),
        new("General_LayoutHeight", "General", vm => vm.General.SelectedTab = "Layout", "TabLayout/RowLayoutHeight", "General_LayoutTitle", "General_LayoutSectionTitle"),
        new("General_LayoutDefaultDisplay", "General", vm => vm.General.SelectedTab = "Layout", "TabLayout/RowLayoutDefaultDisplay", "General_LayoutTitle", "General_LayoutSectionTitle",
            DescriptionKey: "General_DefaultSearchDisplayHint", AliasKey: "SettingsAlias_MonitorDisplay"),
        new("General_LayoutShowClock", "General", vm => vm.General.SelectedTab = "Layout", "TabLayout/RowLayoutShowClock", "General_LayoutTitle", "General_LayoutSectionTitle",
            AliasKey: "SettingsAlias_ShowClock"),
        new("General_LayoutReopenFullWindowOnHotkey", "General", vm => vm.General.SelectedTab = "Layout", "TabLayout/RowLayoutReopenFullWindow", "General_LayoutTitle", "General_LayoutSectionTitle"),
        new("General_LayoutLockPosition", "General", vm => vm.General.SelectedTab = "Layout", "TabLayout/RowLayoutLockPosition", "General_LayoutTitle", "General_LayoutSectionTitle",
            DescriptionKey: "General_LayoutLockPositionHint", AliasKey: "SettingsAlias_LockPosition"),
        new("General_LayoutAutoFillClipboard", "General", vm => vm.General.SelectedTab = "Layout", "TabLayout/RowLayoutAutoFillClipboard", "General_LayoutTitle", "General_LayoutSectionTitle",
            DescriptionKey: "General_LayoutAutoFillClipboardHint", AliasKey: "SettingsAlias_AutoFillClipboard"),
        new("General_LayoutShowCategoryFilter", "General", vm => vm.General.SelectedTab = "Layout", "TabLayout/RowLayoutShowCategoryFilter", "General_LayoutTitle", "General_LayoutSectionTitle",
            DescriptionKey: "General_LayoutShowCategoryFilterHint"),
        new("General_LayoutRememberFilter", "General", vm => vm.General.SelectedTab = "Layout", "TabLayout/RowLayoutRememberFilter", "General_LayoutTitle", "General_LayoutSectionTitle",
            DescriptionKey: "General_LayoutRememberFilterHint"),
        new("General_LayoutReset", "General", vm => vm.General.SelectedTab = "Layout", "TabLayout/RowLayoutReset", "General_LayoutTitle", "General_LayoutSectionTitle"),
        new("General_ResultTypeOrderTitle", "General", vm => vm.General.SelectedTab = "Layout", "TabLayout/RowResultTypeOrderList", "General_LayoutTitle",
            DescriptionKey: "General_ResultTypeOrderHint", AliasKey: "SettingsAlias_ResultTypeOrder"),
        new("General_ResultTypeTrigger", "General", vm => vm.General.SelectedTab = "Layout", "TabLayout/ResultTypes/RowResultTypeTrigger", "General_LayoutTitle",
            DescriptionKey: "General_ResultTypeTriggerTooltip", AliasKey: "SettingsAlias_ResultTypeOrder"),
        new("General_PreviewWindowTitle", "General", vm => vm.General.SelectedTab = "PreviewWindow", "TabPreviewWindow",
            DescriptionKey: "General_PreviewWindowHint", AliasKey: "SettingsAlias_PreviewWindow"),
        new("General_PreviewWindowWidth", "General", vm => vm.General.SelectedTab = "PreviewWindow", "TabPreviewWindow/RowPreviewWindowWidth", "General_PreviewWindowTitle"),
        new("General_PreviewWindowHeight", "General", vm => vm.General.SelectedTab = "PreviewWindow", "TabPreviewWindow/RowPreviewWindowHeight", "General_PreviewWindowTitle"),
        new("General_PreviewWindowReset", "General", vm => vm.General.SelectedTab = "PreviewWindow", "TabPreviewWindow/RowPreviewWindowReset", "General_PreviewWindowTitle"),
        new("General_SearchWindowTitle", "General", vm => vm.General.SelectedTab = "SearchWindow", "TabSearchWindow",
            DescriptionKey: "General_SearchWindowHint", AliasKey: "SettingsAlias_FullSearchWindow"),
        new("General_SearchWindowWidth", "General", vm => vm.General.SelectedTab = "SearchWindow", "TabSearchWindow/RowSearchWindowWidth", "General_SearchWindowTitle"),
        new("General_SearchWindowHeight", "General", vm => vm.General.SelectedTab = "SearchWindow", "TabSearchWindow/RowSearchWindowHeight", "General_SearchWindowTitle"),
        new("General_SearchWindowDefaultDisplay", "General", vm => vm.General.SelectedTab = "SearchWindow", "TabSearchWindow/RowSearchWindowDefaultDisplay", "General_SearchWindowTitle",
            DescriptionKey: "General_DefaultSearchDisplayHint", AliasKey: "SettingsAlias_MonitorDisplay"),
        new("General_SearchWindowReset", "General", vm => vm.General.SelectedTab = "SearchWindow", "TabSearchWindow/RowSearchWindowReset", "General_SearchWindowTitle"),
        new("General_SearchWindowSingleInstance", "General", vm => vm.General.SelectedTab = "SearchWindow", "TabSearchWindow/RowSearchWindowSingleInstance", "General_SearchWindowTitle",
            DescriptionKey: "General_SearchWindowSingleInstanceHint"),
        new("General_SearchWindowCloseOnRepeatHotkey", "General", vm => vm.General.SelectedTab = "SearchWindow", "TabSearchWindow/RowSearchWindowCloseOnRepeatHotkey", "General_SearchWindowTitle",
            DescriptionKey: "General_SearchWindowCloseOnRepeatHotkeyHint"),
        new("General_SidebarGroupOrderTitle", "General", vm => vm.General.SelectedTab = "SearchWindow", "TabSearchWindow/RowSidebarGroupOrderList", "General_SearchWindowTitle",
            DescriptionKey: "General_SidebarGroupOrderHint"),
        new("General_ColumnOrderTitle", "General", vm => vm.General.SelectedTab = "SearchWindow", "TabSearchWindow/RowColumnOrderList", "General_SearchWindowTitle",
            DescriptionKey: "General_ColumnOrderHint"),
        new("General_ActionMenuGroupOrderTitle", "General", vm => vm.General.SelectedTab = "SearchWindow", "TabSearchWindow/RowActionMenuGroupOrderList", "General_SearchWindowTitle",
            DescriptionKey: "General_ActionMenuGroupOrderHint"),
        new("General_QuickNavTitle", "General", vm => vm.General.SelectedTab = "QuickNavigation", "TabQuickNavigation",
            DescriptionKey: "General_QuickNavHint", AliasKey: "SettingsAlias_QuickNavigation"),
        new("General_QuickNavListTitle", "General", vm => vm.General.SelectedTab = "QuickNavigation", "TabQuickNavigation/RowQuickNavList", "General_QuickNavTitle",
            AliasKey: "SettingsAlias_QuickNavigation"),
        new("General_PreviewProvidersTitle", "General", vm => vm.General.SelectedTab = "PreviewProviders", "TabPreviewProviders",
            DescriptionKey: "General_PreviewProvidersHint", AliasKey: "SettingsAlias_PreviewWindow"),
        new("General_PreviewProvidersListTitle", "General", vm => vm.General.SelectedTab = "PreviewProviders", "TabPreviewProviders/RowPreviewProvidersList", "General_PreviewProvidersTitle",
            DescriptionKey: "General_PreviewProvidersHint"),
        new("General_ThumbnailProvidersListTitle", "General", vm => vm.General.SelectedTab = "PreviewProviders", "TabPreviewProviders/RowThumbnailProvidersList", "General_PreviewProvidersTitle",
            DescriptionKey: "General_ThumbnailProvidersHint"),

        // Appearance
        new("Settings_Appearance", "Appearance", DescriptionKey: "Appearance_Hint", AliasKey: "SettingsAlias_Appearance"),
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
        new("Appearance_FontGroupTitle", "Appearance", TargetElementName: "RowUiFontSettings",
            DescriptionKey: "Appearance_FontHint", AliasKey: "SettingsAlias_Font"),

        // Hotkeys
        new("Settings_Hotkeys", "Hotkeys", AliasKey: "SettingsAlias_Hotkeys"),
        new("Hotkeys_Tab_Global", "Hotkeys", vm => vm.Hotkeys.SelectedTab = "Global", "TabGlobal"),
        // Row targets below carry a "TabGlobal/" prefix: those rows live in HotkeyGlobalTabSection's own
        // XAML NameScope (see HotkeySettingsPage.xaml), a separate scope from the page hosting it, same
        // "outer/inner" FindName-hop pattern as the History tab entries further down.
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
        // The quick panel's own blacklist is edited here, beside the global one it adds to, so it is
        // found under Hotkeys rather than on the panel's page.
        new("QuickPanel_BlacklistTitle", "Hotkeys", vm => vm.Hotkeys.SelectedTab = "Blacklist", "TabBlacklist/RowQuickPanelBlacklist", "Settings_Blacklist"),

        // Plugins (component-level results come from the live Plugins model, see SettingsWindow.xaml.cs)
        new("Settings_Plugins", "Plugins"),
        new("Plugins_TabManagement", "Plugins", vm => vm.Plugins.IsRuntimeStatusTab = false, "TabManagement"),
        new("Plugins_TabRuntimeStatus", "Plugins", vm => vm.Plugins.IsRuntimeStatusTab = true, "TabRuntimeStatus"),

        // Favorites
        new("Settings_Favorites", "Favorites"),
        new("Favorites_Title", "Favorites"),
        new("Favorites_AddCardTitle", "Favorites", TargetElementName: "RowAddCardTitle"),
        new("Favorites_FieldName", "Favorites", TargetElementName: "RowFieldName", TabLabelKey: "Favorites_AddCardTitle"),
        new("Favorites_FieldPath", "Favorites", TargetElementName: "RowFieldPath", TabLabelKey: "Favorites_AddCardTitle"),
        new("Favorites_FieldHotkey", "Favorites", TargetElementName: "FavoriteItems/RowFieldHotkey", TabLabelKey: "Favorites_ListTitle",
            IsVisible: vm => vm.Favorites.Items.Any(item => !item.IsEditing)),
        new("Common_ClearInvalid", "Favorites", TargetElementName: "BtnClearInvalid", IsVisible: vm => vm.Favorites.HasItems),
        new("Favorites_ClearList", "Favorites", TargetElementName: "BtnClearFavorites", IsVisible: vm => vm.Favorites.HasItems),
        new("Favorites_ListTitle", "Favorites", TargetElementName: "RowListTitle"),

        // Quick launch
        new("Settings_QuickLaunch", "QuickLaunch"),
        new("QuickLaunch_Enabled", "QuickLaunch", TargetElementName: "RowQuickLaunchEnabled"),
        new("QuickLaunch_ShowShortcutBadges", "QuickLaunch", TargetElementName: "RowQuickLaunchShowShortcutBadges"),
        new("QuickLaunch_ItemsTitle", "QuickLaunch", vm => vm.QuickLaunch.SelectedSection = "Items", "RowQuickLaunchItemsTitle"),
        new("QuickLaunch_ClearList", "QuickLaunch", vm => vm.QuickLaunch.SelectedSection = "Items", "BtnClearQuickLaunch", "QuickLaunch_ItemsTitle",
            IsVisible: vm => vm.QuickLaunch.HasItems),
        new("QuickLaunch_SourceTitle", "QuickLaunch", vm => vm.QuickLaunch.SelectedSection = "Sources", "RowQuickLaunchSourceTitle"),

        // History -- Enable/Clear All live inside the shared HistoryListControl, instantiated once per
        // tab; "Outer/Inner" targets one extra FindName hop into that instance's own XAML NameScope.
        new("Settings_History", "History"),
        new("Settings_History_Tab_Search", "History", vm => vm.History.SelectedTab = "Search", "TabSearchHistory"),
        new("Settings_History_Enable", "History", vm => vm.History.SelectedTab = "Search", "TabSearchHistory/ChkEnable", "Settings_History_Tab_Search"),
        new("Settings_History_Clear_All", "History", vm => vm.History.SelectedTab = "Search", "TabSearchHistory/BtnClearAll", "Settings_History_Tab_Search"),
        new("Settings_History_Tab_Keyword", "History", vm => vm.History.SelectedTab = "Keyword", "TabKeywordHistory"),
        new("Settings_History_Enable", "History", vm => vm.History.SelectedTab = "Keyword", "TabKeywordHistory/ChkEnable", "Settings_History_Tab_Keyword"),
        new("Settings_History_Clear_All", "History", vm => vm.History.SelectedTab = "Keyword", "TabKeywordHistory/BtnClearAll", "Settings_History_Tab_Keyword"),
        new("Settings_History_Tab_Associations", "History", vm => vm.History.SelectedTab = "Associations", "TabQueryAssociations"),
        new("Settings_History_Enable", "History", vm => vm.History.SelectedTab = "Associations", "TabQueryAssociations/ChkEnable", "Settings_History_Tab_Associations"),
        new("Settings_History_Clear_All", "History", vm => vm.History.SelectedTab = "Associations", "TabQueryAssociations/BtnClearAll", "Settings_History_Tab_Associations"),

        new("Settings_QuickPanel", "QuickPanel", AliasKey: "SettingsAlias_QuickPanel"),
        new("QuickPanel_Enabled", "QuickPanel", TargetElementName: "RowQuickPanelEnabled", AliasKey: "SettingsAlias_QuickPanel"),
        new("QuickPanel_ThumbnailSize", "QuickPanel", TargetElementName: "RowQuickPanelThumbnailSize"),
        new("QuickPanel_Workspaces", "QuickPanel", ShowSources),
        new("QuickPanel_AddWorkspace", "QuickPanel", ShowSources, "BtnAddWorkspace", "QuickPanel_Workspaces"),
        new("QuickPanel_DuplicateWorkspace", "QuickPanel", ShowSources, "BtnDuplicateWorkspace", "QuickPanel_Workspaces", IsVisible: HasWorkspace),
        new("QuickPanel_WorkspaceName", "QuickPanel", ShowSources, "RowQuickPanelWorkspaceName", "QuickPanel_Workspaces", IsVisible: HasWorkspace),
        new("QuickPanel_WorkspaceEnabledTooltip", "QuickPanel", ShowSources, "ListQuickPanelWorkspaces/RowWorkspaceEnabled", "QuickPanel_Workspaces", IsVisible: HasWorkspace),
        new("QuickPanel_ProcessesDesc", "QuickPanel", vm => { vm.QuickPanel.SelectedSection = "Workspaces"; vm.QuickPanel.SelectedSubTab = "Processes"; },
            "WorkspaceTabs/RowQuickPanelProcesses", "QuickPanel_Workspaces", "QuickPanel_TabProcesses", HasWorkspace),
        new("QuickPanel_TabSources", "QuickPanel", ShowSources, "WorkspaceTabs/SourceSection", "QuickPanel_Workspaces", IsVisible: HasWorkspace),
        new("QuickPanel_AddFolder", "QuickPanel", ShowSources, "WorkspaceTabs/SourceSection/BtnAddFolder", "QuickPanel_Workspaces", "QuickPanel_TabSources", HasWorkspace),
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
        new("QuickPanel_PluginTabs", "QuickPanel", vm => vm.QuickPanel.SelectedSection = "PluginTabs", IsVisible: vm => vm.QuickPanel.HasPluginTabs),
        new("QuickPanel_ViewList", "QuickPanel", vm => vm.QuickPanel.SelectedSection = "PluginTabs", "QuickPanelPluginTabsList/RowPluginTabViewList",
            "QuickPanel_PluginTabs", IsVisible: vm => vm.QuickPanel.HasPluginTabs),

        // LocalSend
        new("Settings_LocalSend_Title", "LocalSend"),
        new("Settings_LocalSend_Enable", "LocalSend", TargetElementName: "RowLocalSendEnable"),
        new("Settings_LocalSend_DeviceAlias", "LocalSend", TargetElementName: "RowLocalSendDeviceAlias"),
        new("Settings_LocalSend_DiscoveryTimeout", "LocalSend", TargetElementName: "RowLocalSendDiscoveryTimeout"),
        new("Settings_LocalSend_Port", "LocalSend", TargetElementName: "RowLocalSendPort"),
        new("Settings_LocalSend_ReceivePin", "LocalSend", TargetElementName: "RowLocalSendReceivePin"),
        new("Settings_LocalSend_EnableHttps", "LocalSend", TargetElementName: "RowLocalSendEnableHttps"),
        new("Settings_LocalSend_CreateChecksums", "LocalSend", TargetElementName: "RowLocalSendCreateChecksums"),
        new("Settings_LocalSend_VerifyChecksums", "LocalSend", TargetElementName: "RowLocalSendVerifyChecksums"),
        new("Settings_LocalSend_QuickSave", "LocalSend", TargetElementName: "RowLocalSendQuickSave"),
        new("Settings_LocalSend_DownloadDir", "LocalSend", TargetElementName: "RowLocalSendDownloadDir", IsVisible: vm => vm.LocalSend.QuickSave),

        // About
        new("Settings_About", "About"),
        new("About_Homepage", "About", TargetElementName: "RowHomepage"),
        new("About_UserGuide", "About", TargetElementName: "RowUserGuide"),
        new("About_CheckUpdate", "About", TargetElementName: "BtnCheckUpdate", DescriptionKey: "About_UpdateStatusHint", AliasKey: "SettingsAlias_Updates"),
        new("About_ExportConfig", "About", TargetElementName: "BtnExportConfig", TabLabelKey: "About_ConfigSection", AliasKey: "SettingsAlias_ConfigBackup"),
        new("About_ImportConfig", "About", TargetElementName: "BtnImportConfig", TabLabelKey: "About_ConfigSection", AliasKey: "SettingsAlias_ConfigBackup"),
        new("About_RestoreConfig", "About", TargetElementName: "BtnRestoreConfig", TabLabelKey: "About_ConfigSection", AliasKey: "SettingsAlias_ConfigBackup"),
        new("About_UserDataDir", "About", TargetElementName: "RowUserConfigDir"),
        new("About_MachineDataDir", "About", TargetElementName: "RowSystemConfigDir"),
    };

    private static bool HasWorkspace(SettingsViewModel vm) => vm.QuickPanel.SelectedTab != null;

    private static void ShowSources(SettingsViewModel vm)
    {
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

        return new(label, "QuickPanel", vm =>
        {
            ShowSources(vm);
            if (expand && First(vm) is { } source)
                source.IsExpanded = true;
        }, "WorkspaceTabs/SourceSection/ListQuickPanelSources/" + target,
            "QuickPanel_Workspaces", "QuickPanel_TabSources", vm => First(vm) != null);
    }
}

// A single row shown in the search results list -- either a static Entries match or a live match
// against a plugin-populated collection (Plugins' own components, Hotkeys' Plugin Actions tab, Startup
// Panel's Plugin Tabs sub-tab -- see SettingsSearchDynamicReveal). SectionLabel is the fully-composed,
// already-translated breadcrumb ("Section", "Section > Tab", or "Section > Tab > SubTab") shown as the
// row's subtitle.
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

// Locates a runtime list item that has no named XAML element of its own (unlike TargetElementName):
// ListElementName is the x:Name of the outer ItemsControl (e.g. "PluginsList",
// "PluginActionGroupsList", "PluginTabGroupsList"); GroupItem is the group-level view model whose
// container ItemContainerGenerator.ContainerFromItem locates; ChildItem, when set, narrows further to
// one row within that group's own visual tree (found by walking for a descendant whose DataContext is
// this instance) -- left null to reveal the whole group instead of one specific row inside it.
public sealed record SettingsSearchDynamicReveal(string ListElementName, object GroupItem, object? ChildItem = null);
