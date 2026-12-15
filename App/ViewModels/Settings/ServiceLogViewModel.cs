using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Lertaro.App.Helpers;
using Lertaro.App.Services;
using Lertaro.Core;
using Lertaro.Core.Services;
using Lertaro.Core.Wire;

using Lertaro.Core.Services.Search;

using Lertaro.Core.SearchIndex;
using Lertaro.App.ViewModels.Settings.General;
using MessageBox = Lertaro.App.Views.Controls.Dialogs.CustomMessageBox;
namespace Lertaro.App.ViewModels.Settings;

// A single rendered log line, colored by its level for the log-view tabs on the Service Status page.
public sealed record LogLineViewModel(string Text, LogLevel Level);

// Reads and displays the App/Service/Hook processes' own log files (Core.Logger writes one plain-text
// file per process, no in-memory buffer) in a 3-tab view, polling for changes while open.
public class ServiceLogViewModel : ViewModelBase, IDisposable
{
    private const int MaxLines = 500;
    private readonly SearchService _searchService;
    private readonly DispatcherTimer _refreshTimer;
    private readonly Dictionary<string, DateTime> _lastLoadedWriteTimes = new();
    private List<LogLineViewModel> _allLines = new();
    private int _loadVersion;

    private string _selectedTab = "App";
    public string SelectedTab
    {
        get => _selectedTab;
        set
        {
            if (SetProperty(ref _selectedTab, value))
            {
                _allLines.Clear();
                ResetFilter();
                Load(force: true);
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    private bool _isServiceReady = true;
    public bool IsServiceReady
    {
        get => _isServiceReady;
        set
        {
            if (SetProperty(ref _isServiceReady, value))
                CommandManager.InvalidateRequerySuggested();
        }
    }

    private bool _isHookReady;
    // Whether the hook process the App launched is reachable right now. Read from the same poll tick that
    // re-reads the log files, because HookIpcClient reconnects on its own timer and this page has no
    // connection events to subscribe to.
    public bool IsHookReady
    {
        get => _isHookReady;
        set
        {
            if (SetProperty(ref _isHookReady, value))
                CommandManager.InvalidateRequerySuggested();
        }
    }

    private bool _isHookUnelevated;
    private string _hookIntegrityWarning = string.Empty;

    // The hook is the process that writes a path into another program's Open/Save dialog, and Windows
    // discards those writes when it runs below the dialog's own integrity level -- a failure with nothing on
    // screen to show it. Read on the same tick that re-reads the connection, so a hook replaced by an elevated
    // one is reflected here without a second timer.
    public bool IsHookUnelevated
    {
        get => _isHookUnelevated;
        set
        {
            if (SetProperty(ref _isHookUnelevated, value))
                OnPropertyChanged(nameof(HookIntegrityWarningVisibility));
        }
    }

    // The line names the level it measured rather than saying "not elevated", because the readings that hide
    // behind that one phrase want different answers: Medium means the switch is off or this session cannot
    // grant High, and only the service log says which.
    public string HookIntegrityWarning
    {
        get => _hookIntegrityWarning;
        set => SetProperty(ref _hookIntegrityWarning, value);
    }

    public Visibility HookIntegrityWarningVisibility =>
        IsHookUnelevated ? Visibility.Visible : Visibility.Collapsed;

    private void RefreshHookState()
    {
        IsHookReady = App.HookClient?.IsConnected ?? false;

        var pid = App.HookClient?.ServiceProcessId ?? 0;
        // Silent when the label could not be read. A hook is always this user's own process, so the read works
        // from any level and a failure here says nothing about the hook -- and a red line built on nothing
        // would train the reader to dismiss the ones that are measured.
        if (IsHookReady && pid != 0
            && ElevationManager.TryGetIntegrityRid(pid) is { } rid && !ElevationManager.IsHighRid(rid))
        {
            IsHookUnelevated = true;
            HookIntegrityWarning = string.Format(
                TranslationManager.Instance["Service_HookUnelevated"], ElevationManager.IntegrityName(rid));
        }
        else
        {
            IsHookUnelevated = false;
        }
    }

    private string _levelFilter = "All";
    public string LevelFilter
    {
        get => _levelFilter;
        set
        {
            if (string.IsNullOrEmpty(value))
            {
                // Same fix as the Network Drive refresh-mode combo (NetworkDriveSettingsItem.RefreshMode):
                // WPF's ComboBox transiently pushes SelectedValue=null through this TwoWay binding while
                // its ItemsSource item Labels are being mutated on a language change. Reject it and
                // re-raise so the combo re-syncs to the real value instead of latching onto the blank.
                OnPropertyChanged(nameof(LevelFilter));
                return;
            }
            if (SetProperty(ref _levelFilter, value))
                ResetFilter();
        }
    }

    // Stable-identity, mutate-in-place options -- see LabeledOption's own doc comment. Never
    // reassigned/rebuilt; only .Label is updated in place on a language change (OnLanguageChanged).
    private readonly LabeledOption[] _levelFilterOptions;
    public IReadOnlyList<LabeledOption> LevelFilterOptions => _levelFilterOptions;

    private string _searchText = string.Empty;
    private FuzzyQuery _logQuery;
    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value))
                ResetFilter();
        }
    }

    private ICommand? _selectTabCommand;
    public ICommand SelectTabCommand => _selectTabCommand ??= new RelayCommand<string>(tab => SelectedTab = tab);

    private ICommand? _clearCommand;
    public ICommand ClearCommand => _clearCommand ??= new RelayCommand(() => _ = ClearAsync(), CanClear);

    // Each log file belongs to the process that writes it, and only that process can truncate it while it
    // holds the file open (see Logger). Service and hook are therefore reached over their respective
    // channels, and the button is disabled rather than left to fire a clear that can only fail -- which is
    // also why ClearAsync reports a failure instead of hiding one.
    private bool CanClear() => SelectedTab switch
    {
        "Service" => IsServiceReady && ElevationHelper.IsUserAdmin(),
        "Hook" => IsHookReady,
        _ => true,
    };

    public ObservableRangeCollection<LogLineViewModel> Lines { get; } = new();

    public ServiceLogViewModel(SearchService searchService)
    {
        _searchService = searchService;
        _levelFilterOptions =
        [
            new LabeledOption("All", TranslationManager.Instance["Service_LogFilter_All"]),
            new LabeledOption("Error", TranslationManager.Instance["LogLevel_Error"]),
            new LabeledOption("Warn", TranslationManager.Instance["LogLevel_Warn"]),
            new LabeledOption("Info", TranslationManager.Instance["LogLevel_Info"]),
            new LabeledOption("Debug", TranslationManager.Instance["LogLevel_Debug"]),
        ];

        Load(force: true);
        RefreshHookState();
        _refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _refreshTimer.Tick += (s, e) =>
        {
            RefreshHookState();
            Load(force: false);
        };
        _refreshTimer.Start();

        TranslationManager.Instance.PropertyChanged += OnLanguageChanged;
    }

    private void OnLanguageChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        // Update labels in place -- the combo's ItemsSource is bound to this same stable array/
        // reference and never gets reassigned, so its SelectedValue is never disturbed.
        _levelFilterOptions[0].Label = TranslationManager.Instance["Service_LogFilter_All"];
        _levelFilterOptions[1].Label = TranslationManager.Instance["LogLevel_Error"];
        _levelFilterOptions[2].Label = TranslationManager.Instance["LogLevel_Warn"];
        _levelFilterOptions[3].Label = TranslationManager.Instance["LogLevel_Info"];
        _levelFilterOptions[4].Label = TranslationManager.Instance["LogLevel_Debug"];

        // The warning is formatted here rather than bound to a key, so a language change has to rebuild it.
        if (IsHookUnelevated)
            RefreshHookState();
    }

    private string CurrentLogPath => SelectedTab switch
    {
        "Service" => Path.Combine(Logger.SharedDataDir, "logs", "service.log"),
        "Hook" => Path.Combine(Logger.UserDataDir, "logs", "hook.log"),
        _ => Path.Combine(Logger.UserDataDir, "logs", "app.log"),
    };

    private async void Load(bool force)
    {
        var version = ++_loadVersion;
        try
        {
            if (SelectedTab == "Service")
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                var text = await _searchService.GetServiceLogAsync(timeout.Token);
                if (version != _loadVersion) return;
                _allLines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(ParseLine).ToList();
                ApplyFilter();
                return;
            }
            var path = CurrentLogPath;
            if (!File.Exists(path))
            {
                if (force) { _allLines = new List<LogLineViewModel>(); ApplyFilter(); }
                return;
            }

            // Skip the (relatively expensive) re-read if the file hasn't changed since we last loaded
            // this tab -- the timer polls every 2s regardless of whether anything was actually written.
            var lastWrite = File.GetLastWriteTimeUtc(path);
            if (!force && _lastLoadedWriteTimes.TryGetValue(SelectedTab, out var previous) && previous == lastWrite)
                return;
            _lastLoadedWriteTimes[SelectedTab] = lastWrite;

            _allLines = Logger.ReadLogLines(path).TakeLast(MaxLines).Select(ParseLine).ToList();
            ApplyFilter();
        }
        catch (Exception ex)
        {
            if (version != _loadVersion) return;
            _allLines = [new LogLineViewModel(ex.Message, LogLevel.Warn)];
            ApplyFilter();
        }
    }

    // Polls reuse a failed query so they cannot repeatedly stall the UI. User changes start a new search.
    private void ResetFilter()
    {
        _logQuery = string.IsNullOrWhiteSpace(SearchText) ? default : FuzzyQuery.Parse(SearchText);
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        IEnumerable<LogLineViewModel> filtered = _allLines;
        if (LevelFilter != "All")
            filtered = filtered.Where(l => l.Level.ToString() == LevelFilter);
        if (!_logQuery.IsEmpty)
            filtered = filtered.Where(line => _logQuery.IsMatch(line.Text));
        var matches = SettingsSearchIndex.CollectMatches(filtered, out var timedOut);
        if (timedOut)
            matches.Add(new LogLineViewModel(TranslationManager.Instance["Search_RegexTimeout"], LogLevel.Warn));
        Lines.ReplaceRange(matches);
    }

    private static LogLineViewModel ParseLine(string raw)
    {
        var level = raw.Contains("[Error]") ? LogLevel.Error
            : raw.Contains("[Warn]") ? LogLevel.Warn
            : raw.Contains("[Debug]") ? LogLevel.Debug
            : LogLevel.Info;
        return new LogLineViewModel(raw, level);
    }

    private async Task ClearAsync()
    {
        if (!await TryClearOwnedBySelectedTabAsync())
        {
            MessageBox.Show(TranslationManager.Instance["Service_ClearLogFailed"],
                TranslationManager.Instance["Service_Error"], MessageBoxButton.OK, MessageBoxImage.Error);
        }

        // Reloaded rather than emptied: the list then shows what the file really holds, so a clear that
        // did not happen leaves the rows on screen instead of pretending it did. A successful one shows the
        // owner's own "Log cleared" banner.
        _lastLoadedWriteTimes.Remove(SelectedTab);
        Load(force: true);
    }

    // A log file can only be truncated by the process holding its write handle, so each tab asks its own
    // owner: this process, the hook, or the service. The reason for a failure is already in the owner's log
    // (Logger, HookIpcClient and the pipe layer each log their own), so only an unexpected throw -- this
    // view's own bug -- has anything left to report here.
    private async Task<bool> TryClearOwnedBySelectedTabAsync()
    {
        try
        {
            switch (SelectedTab)
            {
                case "Service":
                    return await _searchService.ClearServiceLogAsync();
                case "Hook":
                    var hook = App.HookClient;
                    return hook != null
                        && await hook.TrySendMessageAsync(new IpcMessage { Id = IpcMessageId.ClearHookLog });
                default:
                    return Logger.ClearCurrentLog();
            }
        }
        catch (Exception ex)
        {
            Logger.Log($"[ServiceLog] Clearing the {SelectedTab} log threw: {ex.Message}", LogLevel.Warn);
            return false;
        }
    }

    public void Dispose()
    {
        ++_loadVersion;
        _refreshTimer.Stop();
        TranslationManager.Instance.PropertyChanged -= OnLanguageChanged;
    }
}
