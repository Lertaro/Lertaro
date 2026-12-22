using System.Windows;
using System.Windows.Input;
using Lertaro.App.Helpers;
using Lertaro.App.Services;
using Lertaro.App.ViewModels.Settings;
using Lertaro.App.ViewModels.Settings.Plugins;
using Lertaro.App.ViewModels.Settings.QuickPanel;
using Lertaro.App.ViewModels.Search;
using Lertaro.Core;

namespace Lertaro.App;

// Provides the Settings title-bar search box and result popup. SettingsWindowSearchActivationHelper
// activates results.
internal static class SettingsWindowSearchExtensions
{
    public static void CloseSearchPopup(this SettingsWindow window) => window.SearchResultsPopup.IsOpen = false;

    internal static string BuildBreadcrumb(SettingsSearchEntry entry)
    {
        var sectionKey = entry.Section switch
        {
            "LocalSend" => "Settings_LocalSend_Title",
            "Appearance" => "Settings_AppearanceLang",
            "Index" => "Settings_IndexAndContent",
            _ => $"Settings_{entry.Section}"
        };
        var parts = new List<string> { TranslationManager.Instance[sectionKey] };
        if (entry.TabLabelKey != null)
            parts.Add(TranslationManager.Instance[entry.TabLabelKey]);
        if (entry.SubTabLabelKey != null)
            parts.Add(TranslationManager.Instance[entry.SubTabLabelKey]);
        return string.Join(" › ", parts);
    }

    // The SDK omits conditional rows. Every dynamic index (including hotkeys and quick panel)
    // depends on the plugin block, and activation needs the actual objects bound to this window.
    internal static async Task<SettingsSearchResultItem?> ResolveEntryAsync(SettingsViewModel vm, int index)
    {
        if (index < 0) return null;

        var entries = BuildStaticEntries(null);
        if (index >= entries.Count)
        {
            await vm.Plugins.LoadAsync();
            AddDynamicEntries(entries, vm);
        }
        return entries.ElementAtOrDefault(index);
    }

    /// <summary>
    /// The index <see cref="SettingsWindow.JumpToEntry"/> expects for the static entry with this label key,
    /// or -1 when there is none.
    /// </summary>
    /// <remarks>
    /// That index is the entry's position in the list <see cref="BuildAllEntries"/> produces, NOT its
    /// position in <see cref="SettingsSearchIndex.Entries"/>. The two differ by however many entries with an
    /// IsVisible predicate precede the target, because the evaluateConditionalVisibility: false build that
    /// JumpToEntry and the SDK feed both use skips those outright. A caller holding only the raw index list
    /// (see LegacySettingsNoticeService) therefore has to map through this rule rather than pass a raw
    /// position, or it lands on a later row entirely.
    /// </remarks>
    internal static int JumpToEntryIndexFor(string labelKey)
    {
        var index = 0;
        foreach (var entry in SettingsSearchIndex.Entries)
        {
            if (entry.IsVisible != null)
            {
                // Conditional entries hold no slot in the build JumpToEntry resolves against, so a target
                // of that shape is not reachable by index at all.
                if (entry.LabelKey == labelKey)
                    return -1;

                continue;
            }

            if (entry.LabelKey == labelKey)
                return index;

            index++;
        }

        return -1;
    }

    internal static List<SettingsSearchResultItem> BuildAllEntries(SettingsViewModel? vm, bool evaluateConditionalVisibility = true)
    {
        var entries = BuildStaticEntries(evaluateConditionalVisibility ? vm : null);
        AddDynamicEntries(entries, vm, loadPluginsIfNeeded: true);
        return entries;
    }

    // Used on live typing inside the Settings window: never triggers a synchronous full-assembly plugin
    // reflection scan on the first keystroke (issue #186). Primary settings and projected CoreExtensions/
    // ContentSearch anchors are already in the static index; third-party plugin entries appear as soon as
    // Plugins has been visited or prewarmed.
    internal static List<SettingsSearchResultItem> BuildLiveSearchEntries(SettingsViewModel? vm)
    {
        var entries = BuildStaticEntries(vm);
        AddDynamicEntries(entries, vm, loadPluginsIfNeeded: false);
        return entries;
    }

    private static string TryTranslate(string? key) =>
        !string.IsNullOrEmpty(key) && TranslationManager.Instance.TryGet(key, out var value) ? value : string.Empty;

    private static List<SettingsSearchResultItem> BuildStaticEntries(SettingsViewModel? vm)
    {
        var results = new List<SettingsSearchResultItem>();
        foreach (var entry in SettingsSearchIndex.Entries)
        {
            if (entry.IsVisible != null && (vm == null || !entry.IsVisible(vm)))
                continue;

            results.Add(new SettingsSearchResultItem(
                TranslationManager.Instance[entry.LabelKey],
                BuildBreadcrumb(entry),
                entry.Section,
                entry.Activate,
                entry.TargetElementName,
                Description: TryTranslate(entry.DescriptionKey),
                Aliases: TryTranslate(entry.AliasKey)));
        }

        return results;
    }

    private static void AddDynamicEntries(List<SettingsSearchResultItem> results, SettingsViewModel? vm, bool loadPluginsIfNeeded = true)
    {
        var pluginsSectionLabel = TranslationManager.Instance["Settings_Plugins"];
        var plugins = loadPluginsIfNeeded
            ? (vm?.Plugins.Plugins ?? (IEnumerable<PluginInfoViewModel>)PluginLoaderHelper.BuildPluginList(UserSettings.Load()))
            : (IEnumerable<PluginInfoViewModel>?)vm?.ExistingPlugins?.Plugins ?? [];
        // SDK navigation uses positions in the canonical list. The live page may sink disabled
        // plugins or change its display sort; retain its VM instances, but not that display order.
        foreach (var plugin in PluginLoaderHelper.SortForDisplay(plugins))
        {
            var capturedPlugin = plugin;
            void RevealPlugin(SettingsViewModel settings)
            {
                settings.Plugins.IsRuntimeStatusTab = false;
                settings.Plugins.SelectedPlugin = capturedPlugin;
                capturedPlugin.IsConfigTab = false;
            }

            results.Add(new SettingsSearchResultItem(plugin.Name, pluginsSectionLabel, "Plugins", RevealPlugin,
                Reveal: new SettingsSearchDynamicReveal("PluginsList", capturedPlugin),
                Description: plugin.Description));

            var componentNames = plugin.RawComponents.ToLookup(c => c.DisplayName);
            foreach (var component in plugin.RawComponents)
            {
                var breadcrumb = $"{pluginsSectionLabel} › {plugin.Name}";
                if (componentNames[component.DisplayName].Count() > 1)
                    breadcrumb += " › " + TranslationManager.Instance[$"Plugins_Type{component.ComponentType}"];

                results.Add(new SettingsSearchResultItem(component.DisplayName, breadcrumb, "Plugins", RevealPlugin,
                    Reveal: new SettingsSearchDynamicReveal(string.Empty, component),
                    Description: component.Description));
            }

            var configTabLabel = TranslationManager.Instance["Common_Configure"];

            void AddConfigFields(IEnumerable<PluginConfigFieldViewModel> fields, string parentBreadcrumb, PluginConfigFieldViewModel? ownerGroup = null)
            {
                foreach (var field in fields)
                {
                    // Skip fields/groups projected onto primary Settings pages so search never shows
                    // duplicate entries (the canonical entry lives in SettingsSearchIndex).
                    if (ProjectedPluginStore.IsProjectedConfigField(capturedPlugin.DllFileName, field.SchemaField.Key))
                        continue;

                    // Keep the top-level tab as the reveal target even when the schema nests a
                    // second Group inside it. The nested group is only a visual section, not one of
                    // PluginInfoViewModel.ConfigGroups, so targeting it would leave the wrong tab
                    // selected after a settings search result is activated.
                    var currentGroup = field.IsGroup && ownerGroup == null ? field : ownerGroup;
                    var label = field.Label;
                    if (!string.IsNullOrWhiteSpace(label))
                    {
                        var breadcrumb = string.IsNullOrWhiteSpace(field.GroupName) || field.IsGroup
                            ? parentBreadcrumb
                            : $"{parentBreadcrumb} › {field.GroupName}";

                        var capturedGroup = currentGroup;
                        void RevealPluginConfig(SettingsViewModel settings)
                        {
                            settings.Plugins.IsRuntimeStatusTab = false;
                            settings.Plugins.SelectedPlugin = capturedPlugin;
                            capturedPlugin.IsConfigTab = true;
                            if (capturedGroup != null && capturedPlugin.ConfigGroups.Contains(capturedGroup))
                            {
                                capturedPlugin.SelectedConfigGroup = capturedGroup;
                            }
                        }

                        results.Add(new SettingsSearchResultItem(label, breadcrumb, "Plugins", RevealPluginConfig,
                            Reveal: new SettingsSearchDynamicReveal(string.Empty, field),
                            Description: field.Description,
                            Aliases: field.SearchAliases));
                    }

                    if (field.Children is { Count: > 0 })
                    {
                        AddConfigFields(field.Children, parentBreadcrumb, currentGroup);
                    }
                }
            }

            if (plugin.ConfigFields is { Count: > 0 })
            {
                AddConfigFields(plugin.ConfigFields, $"{pluginsSectionLabel} › {plugin.Name} › {configTabLabel}");
            }
        }

        var hotkeysSectionLabel = TranslationManager.Instance["Settings_Hotkeys"];
        var pluginActionsTabLabel = TranslationManager.Instance["Hotkeys_Tab_PluginActions"];
        var pluginActionGroups = vm?.Hotkeys.PluginActionGroups ?? (IEnumerable<PluginActionGroupViewModel>)HotkeyPluginActionGroupBuilder.Build(UserSettings.Load().Hotkeys.PluginActionHotkeys);
        foreach (var group in pluginActionGroups)
        {
            var capturedGroup = group;
            void SelectPluginActionsTab(SettingsViewModel v) => v.Hotkeys.SelectedTab = "PluginActions";

            results.Add(new SettingsSearchResultItem(group.PluginName, $"{hotkeysSectionLabel} › {pluginActionsTabLabel}", "Hotkeys", SelectPluginActionsTab,
                Reveal: new SettingsSearchDynamicReveal("PluginActionGroupsList", capturedGroup)));

            foreach (var action in group.Items)
            {
                var searchLabel = string.IsNullOrWhiteSpace(action.HotkeyValue)
                    ? action.DisplayName
                    : $"{action.DisplayName} ({action.HotkeyValue})";

                results.Add(new SettingsSearchResultItem(searchLabel, $"{hotkeysSectionLabel} › {pluginActionsTabLabel} › {group.PluginName}", "Hotkeys", SelectPluginActionsTab,
                    Reveal: new SettingsSearchDynamicReveal("PluginActionGroupsList", capturedGroup, action)));
            }
        }

        var windowsSectionLabel = TranslationManager.Instance["Settings_Windows"];
        var quickPanelSectionLabel = TranslationManager.Instance["Settings_QuickPanel"];
        var quickPanelPluginTabsLabel = TranslationManager.Instance["QuickPanel_PluginTabs"];
        var quickPanelPluginTabs = vm?.QuickPanel.PluginTabs ?? QuickPanelPluginTabCatalog.Available(UserSettings.Load().QuickPanel);
        foreach (var pluginTab in quickPanelPluginTabs)
        {
            var capturedTab = pluginTab;
            void SelectPluginTabSection(SettingsViewModel v)
            {
                v.Navigation.WindowsTab = "QuickPanel";
                v.QuickPanel.SelectedSection = "PluginTabs";
            }

            results.Add(new SettingsSearchResultItem(capturedTab.Name, $"{windowsSectionLabel} › {quickPanelSectionLabel} › {quickPanelPluginTabsLabel}", "Windows", SelectPluginTabSection,
                Reveal: new SettingsSearchDynamicReveal("TabQuickPanel/QuickPanelPluginTabsList", capturedTab)));
        }
        // The launch panel's tabs are configured per source here, and the quick search window's tab
        // strip offers "related settings" jumps landing on exactly this row -- so each source gets its
        // own entry, not just the section heading.
        var quickLaunchSectionLabel = TranslationManager.Instance["Settings_QuickLaunch"];
        var quickLaunchSourcesLabel = TranslationManager.Instance["QuickLaunch_SourceTitle"];
        var quickLaunchSources = vm?.QuickLaunch.Sources ?? (IEnumerable<QuickLaunchSourceOptionViewModel>)QuickLaunchSourceFallback();
        foreach (var source in quickLaunchSources)
        {
            var capturedSource = source;
            void SelectSourcesSection(SettingsViewModel v)
            {
                v.Navigation.WindowsTab = "QuickLaunch";
                v.QuickLaunch.SelectedSection = "Sources";
            }

            results.Add(new SettingsSearchResultItem(capturedSource.Name, $"{windowsSectionLabel} › {quickLaunchSectionLabel} › {quickLaunchSourcesLabel}", "Windows", SelectSourcesSection,
                Reveal: new SettingsSearchDynamicReveal("TabQuickLaunch/QuickLaunchSourcesList", capturedSource)));
        }
    }

    private static List<QuickLaunchSourceOptionViewModel> QuickLaunchSourceFallback()
    {
        var disabled = UserSettings.Load().QuickLaunch.DisabledSourceIds;
        return QuickLaunchSourceCatalog.Providers
            .Select(provider =>
            {
                var id = QuickLaunchSourceCatalog.GetId(provider);
                return new QuickLaunchSourceOptionViewModel(id, provider.Name,
                    !disabled.Contains(id, StringComparer.OrdinalIgnoreCase));
            })
            .ToList();
    }

    public static void OnSettingsSearchTextChanged(this SettingsWindow window)
    {
        var query = window.TxtSettingsSearch.Text?.Trim() ?? string.Empty;
        if (query.Length == 0)
        {
            window.CloseSearchPopup();
            return;
        }

        var vm = window.DataContext as SettingsViewModel;
        var results = RankSearchResults(query, BuildLiveSearchEntries(vm), out var timedOut);

        window.TxtSearchNoResults.SetCurrentValue(System.Windows.Controls.TextBlock.TextProperty,
            TranslationManager.Instance[timedOut ? "Search_RegexTimeout" : "Settings_SearchNoResults"]);
        window.LstSearchResults.ItemsSource = results;
        window.LstSearchResults.Visibility = results.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        window.PanelSearchNoResults.Visibility = results.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        window.SearchResultsPopup.IsOpen = true;
        window.LstSearchResults.SelectedIndex = results.Count > 0 ? 0 : -1;
        window.ScrollSelectedResultIntoView();
    }

    public static void OnSettingsSearchKeyDown(this SettingsWindow window, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            if (window.LstSearchResults.SelectedItem is SettingsSearchResultItem item)
                window.ActivateSearchResult(item);
            e.Handled = true;
        }
        else if (e.Key == Key.Down && window.LstSearchResults.Items.Count > 0)
        {
            window.LstSearchResults.SelectedIndex = (window.LstSearchResults.SelectedIndex + 1) % window.LstSearchResults.Items.Count;
            window.ScrollSelectedResultIntoView();
            e.Handled = true;
        }
        else if (e.Key == Key.Up && window.LstSearchResults.Items.Count > 0)
        {
            var count = window.LstSearchResults.Items.Count;
            window.LstSearchResults.SelectedIndex = (window.LstSearchResults.SelectedIndex - 1 + count) % count;
            window.ScrollSelectedResultIntoView();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            window.TxtSettingsSearch.Text = string.Empty;
            e.Handled = true;
        }
    }

    private static void ScrollSelectedResultIntoView(this SettingsWindow window)
    {
        if (window.LstSearchResults.SelectedItem != null)
            window.LstSearchResults.ScrollIntoView(window.LstSearchResults.SelectedItem);
    }

    public static void OnSettingsSearchResultsMouseUp(this SettingsWindow window, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left && e.OriginalSource is FrameworkElement { DataContext: SettingsSearchResultItem item })
            window.ActivateSearchResult(item);
    }

    internal static List<SettingsSearchResultItem> RankSearchResults(
        string query, IEnumerable<SettingsSearchResultItem> entries) =>
        SettingsSearchRanker.Rank(query, entries);

    internal static List<SettingsSearchResultItem> RankSearchResults(
        string query, IEnumerable<SettingsSearchResultItem> entries, out bool timedOut) =>
        SettingsSearchRanker.Rank(query, entries, out timedOut);
}
