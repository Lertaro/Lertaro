using System.Collections.ObjectModel;
using System.Windows.Input;
using Lertaro.App.Helpers;
using Lertaro.App.Services;
using Lertaro.App.ViewModels.Search;
using Lertaro.Core;
using Lertaro.Core.SearchIndex;
using Lertaro.PluginSdk.Abstractions.Plugins;

namespace Lertaro.App.ViewModels.Settings.Plugins;

/// <summary>
/// ViewModel for the Plugin Management settings page.
/// Loads installed plugins and exposes their sub-components with enable/disable toggles.
/// </summary>
public class PluginManagementViewModel : ViewModelBase
{
    private readonly System.ComponentModel.PropertyChangedEventHandler _translationHandler;

    private readonly UserSettings _userSettings;
    private readonly ProjectedPluginStore? _projectedStore;

    private readonly Func<char>? _getTokenPrefix;

    /// <summary>Every trigger error in this page's config fields, for the Settings window's Apply gate.</summary>
    internal IEnumerable<string> ValidationErrors => Plugins.SelectMany(p => p.ConfigFields).SelectMany(f => f.Validation.Errors);
    internal IEnumerable<PluginConfigFieldViewModel> LoadedFields => Plugins.SelectMany(p => p.ConfigFields).SelectMany(f => f.Validation.LoadedFields());

    public PluginManagementViewModel(UserSettings userSettings, ProjectedPluginStore? projectedStore = null, Func<char>? getTokenPrefix = null)
    {
        _userSettings = userSettings;
        _projectedStore = projectedStore;
        _getTokenPrefix = getTokenPrefix;
        // Filled by LoadAsync, not here. Building the list is a reflection scan -- AppDomain.GetAssemblies plus
        // two GetTypes() passes per plugin DLL, then a component and a config-field view model for each -- and
        // doing it in the constructor put that whole cost on the UI thread the moment the page opened, which is
        // the pause before the plugin list appears.
        Plugins = new ObservableCollection<PluginInfoViewModel>();
        ShowPluginManagementCommand = new RelayCommand(() => IsRuntimeStatusTab = false);
        ShowRuntimeStatusCommand = new RelayCommand(() => IsRuntimeStatusTab = true);

        // Dynamically refresh the plugin list when language changes to dynamically apply localized plugin names
        _translationHandler = (s, e) =>
        {
            // Keeping the selection across a rebuild means matching on the one stable identifier a
            // rebuilt view model shares with the old one -- the instances themselves are all new.
            var selectedDll = SelectedPlugin?.DllFileName;
            var newList = PluginLoaderHelper.BuildPluginList(_userSettings);
            RestoreEnablementEdits(Plugins, newList);
            Plugins.Clear();
            foreach (var p in newList)
            {
                AttachTokenPrefix(p);
                Plugins.Add(p);
            }
            // Rebuild only if the runtime tab has actually been opened (see EnsureRuntimeStatusesBuilt);
            // otherwise the next time it is shown rebuilds from the new list anyway.
            if (_runtimeStatusesBuilt) RebuildRuntimeStatuses();
            ApplyPluginSort();
            SelectedPlugin = Plugins.FirstOrDefault(p => p.DllFileName == selectedDll) ?? Plugins.FirstOrDefault();
            OnPropertyChanged(nameof(IsEmpty));
            OnPropertyChanged(nameof(DevGuideUri));
            OnPropertyChanged(nameof(PluginSortLabel));
        };
        TranslationManager.Instance.PropertyChanged += _translationHandler;
    }

    public ObservableCollection<PluginInfoViewModel> Plugins { get; }

    private Task? _loadTask;

    // The page and an SDK settings jump can race to request the same scan. Both need the
    // populated collection and initial selection before they can use the result.
    public Task LoadAsync() => _loadTask ??= LoadPluginsAsync();

    private async Task LoadPluginsAsync()
    {
        var list = await Task.Run(() => PluginLoaderHelper.BuildPluginList(_userSettings)).ConfigureAwait(true);
        if (_projectedStore != null)
            list = _projectedStore.MergeIntoLoadedList(list);

        foreach (var plugin in list)
        {
            AttachTokenPrefix(plugin);
            Plugins.Add(plugin);
        }

        // The default sort splits enabled from disabled, so reconcile the freshly built list to it once here --
        // BuildPluginList only returns plain name order. Selecting happens after the sort, so the initial
        // selection lands on the first enabled plugin rather than whatever sorted first by name.
        ApplyPluginSort();
        _selectedPlugin = Plugins.FirstOrDefault();
        OnPropertyChanged(nameof(SelectedPlugin));
        OnPropertyChanged(nameof(IsEmpty));
    }

    private void AttachTokenPrefix(PluginInfoViewModel plugin)
    {
        if (_getTokenPrefix == null) return;
        foreach (var field in plugin.ConfigFields)
            field.GetTokenPrefix = _getTokenPrefix;
    }
    private readonly List<PluginRuntimeStatusItemViewModel> _allRuntimeStatuses = new();
    public ObservableCollection<PluginRuntimeStatusItemViewModel> RuntimeStatuses { get; } = new();

    private string _runtimeStatusSearchText = string.Empty;
    public string RuntimeStatusSearchText
    {
        get => _runtimeStatusSearchText;
        set
        {
            if (!SetProperty(ref _runtimeStatusSearchText, value)) return;
            if (_runtimeStatusesBuilt) ApplyRuntimeStatusFilterAndSort();
            else RebuildRuntimeStatuses();
        }
    }

    private void RebuildRuntimeStatuses()
    {
        _allRuntimeStatuses.Clear();
        _allRuntimeStatuses.AddRange(Plugins.Select(static p => new PluginRuntimeStatusItemViewModel(p)));
        _runtimeStatusesBuilt = true;
        ApplyRuntimeStatusFilterAndSort();
    }

    // The tab is hidden by default and building a VM per plugin (each reading a performance snapshot)
    // was pure cost for a page the user may never open, so it is deferred to the first actual display.
    private bool _runtimeStatusesBuilt;

    /// <summary>Builds the runtime-status rows if they have not been built yet.</summary>
    public void EnsureRuntimeStatusesBuilt()
    {
        if (!_runtimeStatusesBuilt) RebuildRuntimeStatuses();
    }

    internal void SortRuntimeStatuses(string column)
    {
        (RuntimeStatusSortColumn, RuntimeStatusSortDescending) =
            SearchResultSortCycle.Advance(RuntimeStatusSortColumn, RuntimeStatusSortDescending, column);

        ApplyRuntimeStatusFilterAndSort();
    }

    public bool RuntimeStatusSearchTimedOut { get; private set => SetProperty(ref field, value); }

    private void ApplyRuntimeStatusFilterAndSort()
    {
        var query = FuzzyQuery.Parse(RuntimeStatusSearchText.Trim());
        var filtered = _allRuntimeStatuses.Where(status => query.IsEmpty || query.IsMatch(status.Name));
        filtered = RuntimeStatusSortColumn switch
        {
            nameof(PluginRuntimeStatusItemViewModel.Name) => RuntimeStatusSortDescending
                ? filtered.OrderByDescending(status => status.Name, StringComparer.CurrentCultureIgnoreCase)
                : filtered.OrderBy(status => status.Name, StringComparer.CurrentCultureIgnoreCase),
            nameof(PluginRuntimeStatusItemViewModel.InvocationCount) => RuntimeStatusSortDescending
                ? filtered.OrderByDescending(status => status.InvocationCount)
                : filtered.OrderBy(status => status.InvocationCount),
            nameof(PluginRuntimeStatusItemViewModel.AverageElapsedMilliseconds) => RuntimeStatusSortDescending
                ? filtered.OrderByDescending(status => status.AverageElapsedMilliseconds)
                : filtered.OrderBy(status => status.AverageElapsedMilliseconds),
            nameof(PluginRuntimeStatusItemViewModel.LastElapsedMilliseconds) => RuntimeStatusSortDescending
                ? filtered.OrderByDescending(status => status.LastElapsedMilliseconds)
                : filtered.OrderBy(status => status.LastElapsedMilliseconds),
            nameof(PluginRuntimeStatusItemViewModel.MaxElapsedMilliseconds) => RuntimeStatusSortDescending
                ? filtered.OrderByDescending(status => status.MaxElapsedMilliseconds)
                : filtered.OrderBy(status => status.MaxElapsedMilliseconds),
            nameof(PluginRuntimeStatusItemViewModel.AllocatedMegabytes) => RuntimeStatusSortDescending
                ? filtered.OrderByDescending(status => status.AllocatedMegabytes)
                : filtered.OrderBy(status => status.AllocatedMegabytes),
            nameof(PluginRuntimeStatusItemViewModel.ExceptionCount) => RuntimeStatusSortDescending
                ? filtered.OrderByDescending(status => status.ExceptionCount)
                : filtered.OrderBy(status => status.ExceptionCount),
            _ => filtered
        };
        var rows = SettingsSearchIndex.CollectMatches(filtered, out var timedOut);
        SyncRuntimeStatusCollection(RuntimeStatuses, rows);
        RuntimeStatusSearchTimedOut = timedOut;
    }
    internal static void SyncRuntimeStatusCollection(
        ObservableCollection<PluginRuntimeStatusItemViewModel> current,
        IReadOnlyList<PluginRuntimeStatusItemViewModel> desired)
    {
        for (var i = current.Count - 1; i >= 0; i--)
        {
            if (!desired.Contains(current[i]))
                current.RemoveAt(i);
        }

        for (var i = 0; i < desired.Count; i++)
        {
            if (i < current.Count && ReferenceEquals(current[i], desired[i]))
                continue;

            var currentIndex = current.IndexOf(desired[i]);
            if (currentIndex >= 0)
                current.Move(currentIndex, i);
            else
                current.Insert(i, desired[i]);
        }
    }

    public string RuntimeStatusSortColumn { get; private set; } = string.Empty;
    public bool RuntimeStatusSortDescending { get; private set; } = true;

    private bool _isRuntimeStatusTab;
    public bool IsRuntimeStatusTab
    {
        get => _isRuntimeStatusTab;
        set
        {
            if (!SetProperty(ref _isRuntimeStatusTab, value)) return;
            // Build on first display, not at construction -- see EnsureRuntimeStatusesBuilt.
            if (value) EnsureRuntimeStatusesBuilt();
            OnPropertyChanged(nameof(IsPluginManagementTab));
        }
    }

    public bool IsPluginManagementTab => !IsRuntimeStatusTab;
    public ICommand ShowPluginManagementCommand { get; }
    public ICommand ShowRuntimeStatusCommand { get; }

    public void RefreshRuntimeStatus()
    {
        EnsureRuntimeStatusesBuilt();
        foreach (var status in _allRuntimeStatuses)
            status.Refresh();
        ApplyRuntimeStatusFilterAndSort();
    }

    // Single sortable column: it toggles the enabled/disabled split on (default) or off, leaving plain name
    // order. The header text follows the mode. TogglePluginSort is the header's click handler;
    // ApplyPluginSort reorders Plugins in place with Move so the selected row keeps its VM and stays
    // selected.
    private bool _disabledLast = true;

    /// <summary>The column header text for the current sort rule: "enabled" while disabled plugins are sunk
    /// to the bottom, "name" while the list is in plain name order.</summary>
    public string PluginSortLabel => TranslationManager.Instance[_disabledLast ? "Plugins_ColumnEnabled" : "Plugins_ColumnName"];

    /// <summary>Raised after the list is reordered, so the view can scroll the selection back into view.</summary>
    public event Action? PluginsReordered;

    public void TogglePluginSort()
    {
        _disabledLast = !_disabledLast;
        OnPropertyChanged(nameof(PluginSortLabel));
        ApplyPluginSort();
    }

    /// <summary>Pure ordering for the plugin list: display-name order, with the core plugin leading each
    /// block and the pinned galleries always last.</summary>
    internal static List<PluginInfoViewModel> SortPluginsList(
        IReadOnlyList<PluginInfoViewModel> plugins, bool disabledLast) =>
        // The pinned key goes first so those two galleries land last in BOTH modes, including behind a
        // disabled plugin. Disabled plugins then sink below every active one (false < true), each side
        // still in name order -- and the leading key sits inside that split, so a disabled core plugin
        // leads the disabled tail rather than the whole list. In the name-first mode there is no split.
        plugins
            .OrderBy(PluginLoaderHelper.SortsLast)
            .ThenBy(p => disabledLast && p.IsFullyDisabled)
            .ThenBy(p => PluginLoaderHelper.SortsFirst(p) ? 0 : 1)
            .ThenBy(p => p, PluginLoaderHelper.DisplayNameOrder())
            .ToList();

    private void ApplyPluginSort()
    {
        var sorted = SortPluginsList(Plugins, _disabledLast);
        for (var i = 0; i < sorted.Count; i++)
        {
            var current = Plugins.IndexOf(sorted[i]);
            if (current != i)
                Plugins.Move(current, i);
        }

        PluginsReordered?.Invoke();
    }

    private PluginInfoViewModel? _selectedPlugin;

    /// <summary>
    /// The plugin whose details the right-hand pane shows.
    /// </summary>
    /// <remarks>
    /// Replaces the per-card expand/collapse this page used to have. With one plugin shown at a time
    /// there is nothing left for a card to expand INTO, so the concept went rather than being kept as a
    /// second, redundant way to say "this is the one I am looking at".
    ///
    /// Switching away keeps any config the previous plugin had staged. Edits are only written by the
    /// Settings window's Apply/OK, and a user looking at another plugin in between must not lose what
    /// they typed -- so the pane just changes hands, and the previous plugin's rows are dropped only if
    /// it had no actual edit (see PluginConfigTabState.Closed). Cancel is what reverts, via
    /// SettingsViewModel.Cleanup.
    /// </remarks>
    public PluginInfoViewModel? SelectedPlugin
    {
        get => _selectedPlugin;
        set
        {
            if (ReferenceEquals(_selectedPlugin, value)) return;

            // Drops the outgoing plugin's rows where that is safe (no staged edit); never its edits.
            _selectedPlugin?.CloseConfigRowsForSelectionChange();

            SetProperty(ref _selectedPlugin, value);
        }
    }

    public bool IsEmpty => Plugins.Count == 0;

    public string HostSdkVersion { get; } = typeof(IPlugin).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";

    // The dev guide link's target differs per locale (/zh-CN/ prefix), so it's derived from the
    // same translated URL string the link displays -- see AboutSettingsPage.UserGuideUri for the
    // same pattern applied to the user manual link.
    public Uri? DevGuideUri => Uri.TryCreate(TranslationManager.Instance["Plugins_DevGuideUrl"], UriKind.Absolute, out var uri) ? uri : null;

    public void Save()
    {
        SavePluginEnablement(_userSettings, Plugins);

        // Apply only the components the user actually toggled on this page (IsDirty), merged into the
        // CURRENT disabled list rather than replacing it wholesale -- Plugins is a snapshot taken when
        // the Settings window opened, so a blind replace would silently revert any component disabled
        // or re-enabled through another channel since then (e.g. a Startup Panel tab's x button, or the
        // Startup Panel settings page's own re-enable checkbox).
        var disabled = new HashSet<string>(_userSettings.DisabledPluginComponents, StringComparer.OrdinalIgnoreCase);

        foreach (var c in Plugins.SelectMany(p => p.RawComponents).Where(c => c.IsToggleable && c.IsDirty))
        {
            if (c.IsEnabled)
                disabled.Remove(c.ComponentId);
            else
                disabled.Add(c.ComponentId);
        }

        // Close admission before clearing requests or stopping producers: a worker already delivering can
        // still call Show during the later component refresh. Re-enabling reopens admission before restart.
        // A plugin with no components cannot be fully disabled here.
        foreach (var plugin in Plugins)
        {
            var componentIds = plugin.RawComponents.Select(component => component.ComponentId).ToList();
            if (componentIds.Count == 0) continue;
            Services.Notifications.NotificationService.SetPluginEnabled(
                plugin.DllFileName, !componentIds.All(disabled.Contains));
        }

        _userSettings.DisabledPluginComponents = disabled.ToList();

        // Every plugin the user edited is written here, not just the one on screen: staged edits survive
        // switching plugins (see SelectedPlugin), so the Settings window's Apply/OK is the one commit
        // point for all of them.
        PluginConfigCommitSupport.CommitPending(Plugins);

        // Toggling a component deliberately does not reorder the list live (that read as jumping); the
        // position is reconciled here, on Apply/OK, against the currently selected sort rule.
        ApplyPluginSort();
    }

    public void Cleanup() => TranslationManager.Instance.PropertyChanged -= _translationHandler;

    internal static void RestoreEnablementEdits(IEnumerable<PluginInfoViewModel> previous, IEnumerable<PluginInfoViewModel> current)
    {
        foreach (var edited in previous)
        {
            var replacement = current.FirstOrDefault(p => p.DllFileName.Equals(edited.DllFileName, StringComparison.OrdinalIgnoreCase));
            if (replacement == null) continue;
            if (edited.IsPluginEnablementDirty) replacement.IsPluginEnabled = edited.IsPluginEnabled;
            foreach (var component in edited.RawComponents.Where(c => c.IsToggleable))
            {
                var target = replacement.RawComponents.FirstOrDefault(c => c.ComponentId.Equals(component.ComponentId, StringComparison.OrdinalIgnoreCase));
                if (target != null && (component.IsDirty || edited.IsPluginEnablementDirty)) target.IsEnabled = component.IsEnabled;
            }
        }
    }

    internal static void SavePluginEnablement(UserSettings settings, IEnumerable<PluginInfoViewModel> plugins)
    {
        var disabled = new HashSet<string>(settings.DisabledPluginAssemblies, StringComparer.OrdinalIgnoreCase);
        foreach (var plugin in plugins.Where(p => p.IsPluginEnablementDirty))
        {
            if (plugin.IsPluginEnabled)
            {
                disabled.Remove(plugin.DllFileName);
                if (plugin.RawComponents.Count == 0)
                    settings.DisabledPluginComponents.RemoveAll(c => c.StartsWith(plugin.DllFileName + "::", StringComparison.OrdinalIgnoreCase));
            }
            else disabled.Add(plugin.DllFileName);
        }
        foreach (var plugin in plugins.Where(p => p.RawComponents.Any(c => c.IsToggleable)))
        {
            if (plugin.RawComponents.Where(c => c.IsToggleable).All(c => !c.IsEnabled)) disabled.Add(plugin.DllFileName);
            else disabled.Remove(plugin.DllFileName);
        }
        settings.DisabledPluginAssemblies = disabled.ToList();
    }
}
