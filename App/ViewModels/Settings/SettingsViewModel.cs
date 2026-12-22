using System.Windows.Input;
using System.IO;
using Lertaro.App.Helpers;
using Lertaro.App.Services;
using Lertaro.Core;
using System.ComponentModel;
using Lertaro.App.ViewModels.Settings.Plugins;
using Lertaro.Core.Services.Search;

using Lertaro.App.Services.Plugin;
using Lertaro.Core.Wire;
using Lertaro.App.ViewModels.Settings.LocalDrive;
using Lertaro.App.ViewModels.Settings.NetworkDrive;
using Lertaro.App.ViewModels.Settings.General;
namespace Lertaro.App.ViewModels.Settings;

public class SettingsViewModel : ViewModelBase
{
    private readonly SearchService _searchService = new();
    private readonly UserSettings _userSettings = UserSettings.Load();
    private readonly SettingsStatusMonitor _statusMonitor;
    private bool _canApply = true;
    private bool _isBusy;
    private bool _isServiceReady = true;
    private bool _isApplying;
    private bool _retryAfterFailure;
    private string? _applyErrorMessage;
    private int _bindingErrorCount;

    public SettingsViewModel()
    {
        // The rest stay EAGER: their constructors are just command/field wiring and in-memory copies, and
        // ApplyUiState (every 5s, plus up to ~10 status pushes a second while a drive indexes) reads
        // several of them -- deferring those would trade one open cost for a recurring one.
        Service = new ServiceSettingsViewModel(_searchService, RefreshLists);
        LocalDrive = new LocalDriveSettingsViewModel(_searchService, RefreshLists);
        NetworkDrive = new NetworkDriveSettingsViewModel(_searchService, RefreshLists);
        General = new GeneralSettingsViewModel(_userSettings);
        ProjectedPlugins = new ProjectedPluginStore(_userSettings, () => General.DraftTokenPrefix);
        General.PendingTriggerKeywords = () => CollectLoadedPluginFields()
            .Where(field => field.SchemaField.Validation == PluginSdk.Abstractions.ConfigFieldValidation.TriggerKeyword)
            .Select(field => field.Value as string ?? string.Empty);
        General.PropertyChanged += OnGeneralValidationChanged;
        Validation = new SettingsValidationGate(General, () => _plugins, ProjectedPlugins);
        Exclusions = new ExclusionSettingsViewModel(_userSettings);
        Blacklist = new BlacklistSettingsViewModel(_userSettings);
        Hotkeys = new HotkeySettingsViewModel(_userSettings, Blacklist);
        Favorites = new FavoritesSettingsViewModel(_userSettings);
        QuickLaunch = new QuickLaunchSettingsViewModel(_userSettings);
        QuickPanel = new QuickPanel.QuickPanelSettingsViewModel(_userSettings);
        LocalSend = new LocalSend.LocalSendSettingsViewModel(_userSettings);
        RefreshCommand = new RelayCommand(Refresh);
        ApplyCommand = new RelayCommand(() => Apply(), () => CanApply);
        DismissApplyErrorCommand = new RelayCommand(() => ApplyErrorMessage = null);
        _deferred = new DeferredSettingsViewModels(_userSettings, _searchService);
        Navigation = new SettingsNavigationState(_userSettings, () => _userSettings.Save());
        _statusMonitor = new SettingsStatusMonitor(_searchService, ApplyUiState);
        TranslationManager.Instance.PropertyChanged += OnLanguageChanged;
        RefreshLists();
    }

    // The three DEFERRED sub-VMs (log reader, themes, history lists) live in their own holder.
    private readonly DeferredSettingsViewModels _deferred;
    public ServiceLogViewModel Log => _deferred.Log;
    public ThemeSettingsViewModel Appearance => _deferred.Appearance;
    public HistorySettingsViewModel History => _deferred.History;

    // The Quick Panel page is nudged from here rather than subscribing itself: its labels are built in
    // code (the kind dropdown's options, a plugin tab's name) instead of bound through the XAML
    // translation markup that repaints itself, so nothing else would tell them the language moved.
    private void OnLanguageChanged(object? sender, PropertyChangedEventArgs e)
    {
        ApplyUiState();
        Hotkeys.NotifyLanguageChanged();
        QuickPanel.NotifyLanguageChanged();
        QuickLaunch.NotifyLanguageChanged();
        ProjectedPlugins.NotifyLanguageChanged();
        _deferred.ExistingHistory?.NotifyLanguageChanged();
    }

    public ServiceSettingsViewModel Service { get; }
    public LocalDriveSettingsViewModel LocalDrive { get; }
    public NetworkDriveSettingsViewModel NetworkDrive { get; }
    public GeneralSettingsViewModel General { get; }
    public ExclusionSettingsViewModel Exclusions { get; }

    // Lazy, not built alongside the other sub-VMs above -- issue #186: PluginManagementViewModel's ctor
    // runs PluginLoaderHelper.BuildPluginList, which does genuine reflection (AppDomain.GetAssemblies,
    // GetReferencedAssemblies, and two GetTypes() scans per plugin DLL via GetPluginDisplayName/
    // ResolveConfigurable) across every loaded plugin -- unlike every other sub-VM here, which is cheap
    // field/command wiring or LINQ over PluginManager's already-cached collections. Deferring it means a
    // Settings-window open that never visits the Plugins tab (or types a plugin name into the search box,
    // which forces it via the property access in SettingsWindowSearchExtensions.BuildAllEntries) never
    // pays that scan at all.
    private PluginManagementViewModel? _plugins;
    public PluginManagementViewModel Plugins => _plugins ??= new PluginManagementViewModel(_userSettings, ProjectedPlugins, () => General.DraftTokenPrefix);
    internal PluginManagementViewModel? ExistingPlugins => _plugins;
    public ProjectedPluginStore ProjectedPlugins { get; }
    public SettingsNavigationState Navigation { get; }

    public IReadOnlyList<PluginConfigFieldViewModel> ResolveProjectedPluginFields(
        string dllFileName,
        string? groupKey = null,
        IReadOnlyList<string>? fieldKeys = null)
    {
        var plugin = ProjectedPlugins.GetOrLoad(dllFileName, _plugins?.Plugins);
        return ProjectedPluginStore.ResolveFields(plugin, groupKey, fieldKeys);
    }

    public ProjectedPluginStatus ResolveProjectedPluginStatus(string dllFileName) =>
        ProjectedPlugins.ResolvePluginStatus(dllFileName, _plugins?.Plugins);

    public bool EnableProjectedPlugin(string dllFileName) =>
        ProjectedPlugins.EnablePlugin(dllFileName, _plugins?.Plugins);

    public HotkeySettingsViewModel Hotkeys { get; }
    public BlacklistSettingsViewModel Blacklist { get; }
    public FavoritesSettingsViewModel Favorites { get; }
    public QuickLaunchSettingsViewModel QuickLaunch { get; }
    public LocalSend.LocalSendSettingsViewModel LocalSend { get; }

    /// <summary>
    /// The floating panel's own page. Its "tabs" are workspaces, which is not what a tab means in the
    /// panel's own strip -- see QuickPanelSettingsViewModel.
    /// </summary>
    public QuickPanel.QuickPanelSettingsViewModel QuickPanel { get; }
    public ICommand RefreshCommand { get; }
    public ICommand ApplyCommand { get; }
    public ICommand DismissApplyErrorCommand { get; }
    public bool RequiresPluginRestart => PluginManager.Instance.RequiresPluginRestart;

    public string? ApplyErrorMessage
    {
        get => _applyErrorMessage;
        internal set
        {
            if (SetProperty(ref _applyErrorMessage, value))
                OnPropertyChanged(nameof(HasApplyError));
        }
    }

    public bool HasApplyError => !string.IsNullOrEmpty(_applyErrorMessage);

    private bool _pluginRestartStarted;
    public async Task RestartPluginsAfterCloseAsync()
    {
        if (_pluginRestartStarted || System.Windows.Application.Current?.Dispatcher.HasShutdownStarted != false || !RequiresPluginRestart) return;
        _pluginRestartStarted = true;
        try
        {
            foreach (var plugin in PluginManager.Instance.Plugins) await plugin.PrepareForSettingsTransferAsync();
            if (App.HookClient is { } hook) await hook.StopAsync();
            if (!Services.AppLifecycle.AppRestartService.RequestRestart())
                throw new IOException(TranslationManager.Instance["Plugins_RestartFailed"]);
            Logger.Log("[Settings] Plugin activation changed; silently restarting after settings closed.", LogLevel.Info);
        }
        catch (Exception ex)
        {
            Views.Controls.Dialogs.CustomMessageBox.Show(ex.Message, TranslationManager.Instance["Service_Error"],
                System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
        }
    }

    public bool CanApply
    {
        get => _canApply && !_isApplying;
        private set { if (SetProperty(ref _canApply, value)) CommandManager.InvalidateRequerySuggested(); }
    }

    /// <summary>
    /// Reports WPF binding errors without overriding the guard for an in-flight save.
    /// </summary>
    public void SetBindingErrorCount(int count)
    {
        if (_bindingErrorCount == count)
            return;
        _bindingErrorCount = count;
        RefreshCanApply();
    }

    // Deliberately not including ValidationErrors: this is the BUTTON's state, and re-reading the pages'
    // errors here would put that walk on the status-push path (ApplyUiState runs up to ~10x/s while a
    // drive indexes) to keep a cosmetic flag fresh. Apply() refuses on those errors itself, and the page
    // that raised one is already showing it next to the field.
    private void RefreshCanApply() => CanApply = _bindingErrorCount == 0;

    /// <summary>
    /// Every validation error the settings pages are currently showing.
    ///
    /// WPF's Validation.Error only fires for rules expressed in a binding -- IDataErrorInfo, exception
    /// validation, converters -- so a rule a page works out for itself (a trigger character the search
    /// syntax would consume, two plugins claiming the same prefix) never reached Apply, which would then
    /// save a value the page was visibly reporting as broken.
    ///
    /// Only pages already constructed are asked. An unvisited page holds no staged edit and so can report
    /// no error, and going through a lazy property to ask would construct it (see Plugins) purely to be
    /// told so.
    /// </summary>
    public SettingsValidationGate Validation { get; }

    /// <summary>The gate's own list, kept as the name callers and tests already read.</summary>
    public IReadOnlyList<string> ValidationErrors => Validation.Errors;

    public bool IsBusy { get => _isBusy; set => SetProperty(ref _isBusy, value); }

    public bool IsServiceReady
    {
        get => _isServiceReady;
        set => SetProperty(ref _isServiceReady, value);
    }

    private bool _isSaved;

    private IEnumerable<PluginConfigFieldViewModel> CollectLoadedPluginFields() =>
        (_plugins?.LoadedFields ?? []).Concat(ProjectedPlugins.LoadedFields).Distinct();

    private void OnGeneralValidationChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(General.GlobalTokenPrefix)) return;
        foreach (var field in CollectLoadedPluginFields())
            field.RefreshTriggerValidation();
    }

    public void Cleanup()
    {
        General.PropertyChanged -= OnGeneralValidationChanged;
        _statusMonitor.Dispose();
        TranslationManager.Instance.PropertyChanged -= OnLanguageChanged;
        // Null-conditional: a window closed without visiting these tabs must not construct them to dispose.
        _deferred.ExistingLog?.Dispose();
        _searchService.Dispose();
        General.Cleanup();
        _deferred.ExistingAppearance?.Cleanup();
        _deferred.ExistingHistory?.Cleanup();
        LocalDrive.Cleanup();
        NetworkDrive.Cleanup();
        Hotkeys.Cleanup();
        _plugins?.Cleanup();

        if (!_isSaved)
        {
            UserSettings.ForceReload();
            ProjectedPlugins.RollbackAll();
            if (_plugins != null)
            {
                foreach (var plugin in _plugins.Plugins)
                {
                    plugin.RollbackConfig();
                }
            }
        }
    }

    public void Refresh() => RefreshLists();

    public void RefreshLists() => _statusMonitor.RefreshLists();

    public async void Apply() => await ApplyAsync();

    public Task<bool> PendingApply { get; private set; } = Task.FromResult(true);

    public Task<bool> ApplyAsync(bool personalOnly = false) =>
        PendingApply.IsCompleted ? PendingApply = ApplyCoreAsync(personalOnly) : PendingApply;

    private async Task<bool> ApplyCoreAsync(bool personalOnly)
    {
        if (!CanApply)
            return false;
        ApplyErrorMessage = null;

        var errors = ValidationErrors;
        if (errors.Count > 0)
        {
            Logger.Log($"[SettingsViewModel] Apply refused: {errors.Count} setting error(s): {string.Join(" | ", errors)}", LogLevel.Warn);
            Validation.Refuse(errors.Count);
            return false;
        }
        Validation.Clear();
        _isApplying = true;
        OnPropertyChanged(nameof(CanApply));
        try
        {

            var previousNetworkDrives = _userSettings.NetworkDrives
                .Select(d => new NetworkDriveSetting { Id = d.Id, RefreshMode = d.RefreshMode })
                .ToList();
            var previousWslDrives = _userSettings.WslSettings
                .Select(w => new WslSetting { Id = w.Id, RefreshMode = w.RefreshMode })
                .ToList();
            var previousFolderIndexes = _userSettings.FolderIndexes
                .Select(f => new FolderIndexSetting { Path = f.Path, RefreshMode = f.RefreshMode })
                .ToList();
            var previousExclusions = SettingsChangeSnapshot.CaptureExclusions(_userSettings);
            var previousDisabledAliases = _userSettings.DisabledPluginComponents
                .Where(c => c.Contains("::AliasProvider::", StringComparison.OrdinalIgnoreCase))
                .ToList();

            var machineSettings = new MachineSettings
            {
                LocalDrives = LocalDrive.LocalDrives.Where(d => d.IsEnabled && !string.IsNullOrWhiteSpace(d.Id)).Select(d => d.Id).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
            };

            NetworkDriveApplyHelper.ApplyPendingEdits(NetworkDrive, _userSettings);
            var newNetworkDrives = _userSettings.NetworkDrives;
            var newWslDrives = _userSettings.WslSettings;
            var newFolderIndexes = _userSettings.FolderIndexes;
            var localDriveSnapshots = LocalDrive.LocalDrives
                .Select(d => new LocalDriveSnapshot(d.Drive, d.Id, d.IsEnabled))
                .ToList();
            Exclusions.Save();
            General.Apply();
            // _plugins, not the Plugins property: an untouched Plugins tab was never constructed, so it has
            // nothing dirty to save -- going through the property here would force that reflection scan
            // (see the Plugins property's own comment) just to immediately no-op. Projected plugins edited
            // from primary pages commit through ProjectedPlugins directly.
            if (_plugins != null)
                _plugins.Save();
            else
                ProjectedPlugins.CommitPendingConfigs();
            Hotkeys.Apply();
            Blacklist.Save();
            // _deferred.ExistingHistory, not the History property: an untouched History tab was never
            // constructed, so there is nothing
            // staged to save -- going through the property would construct it (loading both history files)
            // purely to write back what it already read.
            _deferred.ExistingHistory?.Save();
            Favorites.Save();
            QuickLaunch.Save();
            QuickPanel.Save();
            LocalSend.Apply();
            if (!_userSettings.Save())
                throw new IOException($"Could not save settings to {UserSettings.SettingsPath}.");
            _isSaved = true;
            SettingsApplyHelpers.RebindFavoriteHotkeys(Favorites);
            Core.Services.LocalSend.LocalSendServiceManager.Instance.ApplySettings(_userSettings);
            App.HookClient?.SendMessage(new IpcMessage { Id = IpcMessageId.ReloadSettings });
            PluginManager.Instance.RefreshDisabledComponents();
            OnPropertyChanged(nameof(RequiresPluginRestart));
            InlineSearchManager.Instance.ExplorerTracker.RefreshActiveWindowAdapters();
            NetworkDrive.ResetPendingEdits();
            // Favorites/quick-launch edits must reach search windows that are already open: the quick
            // window's launch panel otherwise only rebuilds on its next show, and its live result list
            // keeps the rows the previous query read -- see OpenSearchWindowRefresher.
            OpenSearchWindowRefresher.AfterSettingsSaved();
            // A settings export needs no machine/service mutation or elevation. Startup reloads the
            // personal network/folder preferences after the offline snapshot has been taken.
            if (personalOnly) return true;
            var exclusionsChanged = SettingsChangeSnapshot.ExclusionsChanged(previousExclusions, SettingsChangeSnapshot.CaptureExclusions(_userSettings));
            var newDisabledAliases = _userSettings.DisabledPluginComponents
                .Where(c => c.Contains("::AliasProvider::", StringComparison.OrdinalIgnoreCase))
                .ToList();
            var aliasProviderEnabled = previousDisabledAliases.Any(c => !newDisabledAliases.Contains(c, StringComparer.OrdinalIgnoreCase));

            var canManageLocalDrives = LocalDrive.IsUserAdmin && IsServiceReady;
            var saveLocalDrives = LocalDrive.HasPendingEdits;
            if (saveLocalDrives && !canManageLocalDrives)
                throw new IOException("Personal settings were saved, but the local drive selection could not be applied. Check service access and retry.");
            await Task.Run(async () =>
            {
                if (saveLocalDrives)
                {
                    var previousLocalDrives = (await _searchService.GetMachineSettingsAsync()).LocalDrives.ToList();
                    if (SettingsChangeSnapshot.StringListChanged(previousLocalDrives, machineSettings.LocalDrives) &&
                        !await _searchService.SaveMachineSettingsAsync(machineSettings))
                        throw new IOException("The service could not save the local drive selection.");
                }

                if (exclusionsChanged || _retryAfterFailure)
                {
                    _searchService.RefreshNetworkIndexes();
                }
                else if (SettingsApplyHelpers.NetworkSettingsChanged(previousNetworkDrives, newNetworkDrives)
                    || SettingsApplyHelpers.WslSettingsChanged(previousWslDrives, newWslDrives)
                    || SettingsApplyHelpers.FolderIndexesChanged(previousFolderIndexes, newFolderIndexes))
                {
                    await NetworkDriveApplyHelper.ApplyChangesAsync(_searchService, previousNetworkDrives, newNetworkDrives);
                    foreach (var wsl in newWslDrives)
                    {
                        if (!previousWslDrives.Any(w => w.Id.Equals(wsl.Id, StringComparison.OrdinalIgnoreCase)))
                        {
                            var unc = $@"\\wsl$\{wsl.Id}";
                            _searchService.RefreshNetworkDriveIndex(unc);
                        }
                    }
                    // Unlike a network drive, a folder path never needs resolving from the OS, so there's
                    // nothing to wait for -- ConfigureNetworkIndexes() (already called above via
                    // ApplyChangesAsync) already auto-queues an initial refresh for it; this just requests it
                    // directly, same as a newly-added WSL distro above.
                    foreach (var folder in newFolderIndexes)
                    {
                        if (!previousFolderIndexes.Any(f => f.Path.Equals(folder.Path, StringComparison.OrdinalIgnoreCase)))
                            _searchService.RefreshNetworkDriveIndex(folder.Path);
                    }
                }

                if (exclusionsChanged && canManageLocalDrives)
                    await SettingsApplyHelpers.RebuildScanBasedLocalDrivesAsync(_searchService, localDriveSnapshots, machineSettings.LocalDrives);

                if (aliasProviderEnabled)
                    await _searchService.InitializeOrLoadIndexAsync(false);
            });
            LocalDrive.ResetPendingEdits();
            _retryAfterFailure = false;
            return true;
        }
        catch (Exception ex)
        {
            _retryAfterFailure = true;
            Logger.Log($"[Settings] Apply failed: {ex}", LogLevel.Error);
            ApplyErrorMessage = string.Format(TranslationManager.Instance["About_ConfigActionFailed"], ex.Message);
            return false;
        }
        finally
        {
            _isApplying = false;
            OnPropertyChanged(nameof(CanApply));
            CommandManager.InvalidateRequerySuggested();
            RefreshLists();
        }
    }

    private void ApplyUiState()
    {
        var status = _statusMonitor.LatestStatus;
        var settings = _statusMonitor.LatestMachineSettings;
        var networkStatuses = _statusMonitor.LatestNetworkStatuses;
        var isServiceReady = status.State != "error";
        Service.UpdateStatus(status);
        LocalDrive.UpdateStatus(status, settings);
        // Network settings come from UserSettings.Load() (a separate local file, read once at startup)
        // and network indexing is its own subsystem -- neither depends on the local USN indexer's own
        // lifecycle. The only thing that legitimately blocks network settings from a "service"
        // perspective is not being able to reach the service at all.
        NetworkDrive.RefreshNetworkDrives(_userSettings, networkStatuses, !isServiceReady);
        // The WSL tab hides itself once its drive list empties out (e.g. the last distro was removed).
        // If it was the active tab, fall back to Network so the page never lands on a hidden tab.
        if (LocalDrive.SelectedTab == "Wsl" && !NetworkDrive.IsWslPanelVisible)
            LocalDrive.SelectedTab = "Network";
        IsServiceReady = isServiceReady;
        _deferred.ExistingLog?.IsServiceReady = isServiceReady;
        IsBusy = !isServiceReady;
        // Personal settings do not require the machine index service. Its controls keep their own gates.
    }
}
