using System.Windows.Input;
using Lertaro.App.Helpers;
using Lertaro.App.Services.AppWindow;
using Lertaro.Core;

namespace Lertaro.App.ViewModels.Settings;

/// <summary>
/// Manages section/sub-tab selection, backward-compatible route resolution for URI/SDK deep links,
/// inline Home quick-start card state, and cross-page navigation commands across the Settings window.
/// </summary>
public sealed class SettingsNavigationState : ViewModelBase
{
    private readonly UserSettings? _userSettings;
    private readonly Action? _persistOnboarding;
    private string _searchTab = "Matching";
    private string _searchSyntaxChapter = "Basic";
    private string _windowsTab = "QuickSearch";
    private string _libraryTab = "Favorites";
    private string _systemTab = "StartupUpdates";
    private bool _isOnboardingVisible;
    private int _onboardingStep = 1;

    public SettingsNavigationState(UserSettings? userSettings = null, Action? persistOnboarding = null)
    {
        _userSettings = userSettings;
        _persistOnboarding = persistOnboarding;
        _isOnboardingVisible = userSettings != null
            && userSettings.OnboardingVersion < UserSettings.CurrentOnboardingVersion;

        SelectSearchTabCommand = new RelayCommand<string>(tab => { if (!string.IsNullOrEmpty(tab)) SearchTab = tab; });
        SelectWindowsTabCommand = new RelayCommand<string>(tab => { if (!string.IsNullOrEmpty(tab)) WindowsTab = tab; });
        SelectLibraryTabCommand = new RelayCommand<string>(tab => { if (!string.IsNullOrEmpty(tab)) LibraryTab = tab; });
        SelectSystemTabCommand = new RelayCommand<string>(tab => { if (!string.IsNullOrEmpty(tab)) SystemTab = tab; });
        NavigateCommand = new RelayCommand<string>(route => { if (!string.IsNullOrEmpty(route)) NavigateRequested?.Invoke(route); });
        OpenWindowDemoCommand = new RelayCommand<string>(OpenWindowDemo);
        OpenOnboardingCommand = new RelayCommand(OpenOnboarding);
        NextOnboardingStepCommand = new RelayCommand(() => { if (OnboardingStep < 3) OnboardingStep++; });
        PreviousOnboardingStepCommand = new RelayCommand(() => { if (OnboardingStep > 1) OnboardingStep--; });
        DismissOnboardingCommand = new RelayCommand(DismissOnboarding);
        FinishOnboardingCommand = new RelayCommand(FinishOnboarding);
    }

    public event Action<string>? NavigateRequested;
    public event Action? OnboardingRequested;

    public string SearchTab { get => _searchTab; set => SetProperty(ref _searchTab, value); }
    public string SearchSyntaxChapter { get => _searchSyntaxChapter; set => SetProperty(ref _searchSyntaxChapter, value); }
    public string WindowsTab { get => _windowsTab; set => SetProperty(ref _windowsTab, value); }
    public string LibraryTab { get => _libraryTab; set => SetProperty(ref _libraryTab, value); }
    public string SystemTab { get => _systemTab; set => SetProperty(ref _systemTab, value); }

    public bool IsOnboardingVisible
    {
        get => _isOnboardingVisible;
        set => SetProperty(ref _isOnboardingVisible, value);
    }

    public int OnboardingStep
    {
        get => _onboardingStep;
        set
        {
            var clamped = Math.Clamp(value, 1, 3);
            if (!SetProperty(ref _onboardingStep, clamped))
                return;
            OnPropertyChanged(nameof(IsOnboardingStep1));
            OnPropertyChanged(nameof(IsOnboardingStep2));
            OnPropertyChanged(nameof(IsOnboardingStep3));
            OnPropertyChanged(nameof(CanGoBackOnboarding));
            OnPropertyChanged(nameof(CanGoNextOnboarding));
            OnPropertyChanged(nameof(OnboardingStepLabel));
        }
    }

    public bool IsOnboardingStep1 => _onboardingStep == 1;
    public bool IsOnboardingStep2 => _onboardingStep == 2;
    public bool IsOnboardingStep3 => _onboardingStep == 3;
    public bool CanGoBackOnboarding => _onboardingStep > 1;
    public bool CanGoNextOnboarding => _onboardingStep < 3;
    public string OnboardingStepLabel => $"{_onboardingStep} / 3";

    public ICommand SelectSearchTabCommand { get; }
    public ICommand SelectWindowsTabCommand { get; }
    public ICommand SelectLibraryTabCommand { get; }
    public ICommand SelectSystemTabCommand { get; }
    public ICommand NavigateCommand { get; }
    public ICommand OpenWindowDemoCommand { get; }
    public ICommand OpenOnboardingCommand { get; }
    public ICommand NextOnboardingStepCommand { get; }
    public ICommand PreviousOnboardingStepCommand { get; }
    public ICommand DismissOnboardingCommand { get; }
    public ICommand FinishOnboardingCommand { get; }

    private void OpenOnboarding()
    {
        OnboardingStep = 1;
        IsOnboardingVisible = true;
        NavigateRequested?.Invoke("Home");
        OnboardingRequested?.Invoke();
    }

    private void DismissOnboarding()
    {
        IsOnboardingVisible = false;
        MarkOnboardingCompleted();
    }

    private void FinishOnboarding()
    {
        IsOnboardingVisible = false;
        MarkOnboardingCompleted();
        OpenWindowDemo("QuickSearch");
    }

    private void MarkOnboardingCompleted()
    {
        if (_userSettings == null || _userSettings.OnboardingVersion >= UserSettings.CurrentOnboardingVersion)
            return;

        _userSettings.OnboardingVersion = UserSettings.CurrentOnboardingVersion;
        _persistOnboarding?.Invoke();
    }

    /// <summary>
    /// Normalizes a section or "Section/SubTab" route (including legacy section tags such as
    /// Service, General, Favorites, QuickLaunch, History, QuickPanel, and About) into its canonical
    /// sidebar section and optional sub-tab.
    /// </summary>
    public static (string Section, string? SubTab) ResolveRoute(string? rawRoute)
    {
        if (string.IsNullOrWhiteSpace(rawRoute))
            return ("Home", null);

        var trimmed = rawRoute.Trim().Trim('/');
        var parts = trimmed.Split('/', 2, StringSplitOptions.RemoveEmptyEntries);
        var head = parts[0];
        var tail = parts.Length > 1 ? parts[1] : null;

        return head.ToLowerInvariant() switch
        {
            "home" => ("Home", null),
            "search" => ("Search", NormalizeSearchTab(tail)),
            "windows" => ("Windows", NormalizeWindowsTab(tail)),
            "index" => ("Index", NormalizeIndexTab(tail)),
            "hotkeys" => ("Hotkeys", NormalizeHotkeysTab(tail)),
            "library" => ("Library", NormalizeLibraryTab(tail)),
            "localsend" => ("LocalSend", null),
            "plugins" => ("Plugins", tail),
            "appearance" => ("Appearance", null),
            "system" => ("System", NormalizeSystemTab(tail)),

            // Legacy top-level section routes kept working for URI links, tray/update flows, and SDK callers.
            "service" => ("System", "Diagnostics"),
            "general" => ("Search", "Matching"),
            "favorites" => ("Library", "Favorites"),
            "quicklaunch" => ("Windows", "QuickLaunch"),
            "history" => ("Library", "History"),
            "quickpanel" => ("Windows", "QuickPanel"),
            "searchsyntax" => ("Search", "Syntax"),
            "about" => ("System", "BackupAbout"),
            _ => (head, tail)
        };
    }

    public void ApplySubTab(SettingsViewModel vm, string section, string? subTab)
    {
        if (string.IsNullOrEmpty(subTab))
            return;

        switch (section)
        {
            case "Search":
                SearchTab = subTab;
                break;
            case "Windows":
                WindowsTab = subTab;
                // A direct route into a multi-section page starts at its primary section instead of
                // whatever sub-section the window happened to remember from an earlier visit.
                if (subTab == "QuickPanel")
                {
                    vm.QuickPanel.SelectedSection = "Workspaces";
                    vm.QuickPanel.SelectedSubTab = "Sources";
                }
                else if (subTab == "QuickLaunch")
                {
                    vm.QuickLaunch.SelectedSection = "Items";
                }
                break;
            case "Index":
                vm.LocalDrive.SelectedTab = subTab;
                break;
            case "Hotkeys":
                vm.Hotkeys.SelectedTab = subTab;
                break;
            case "Library":
                LibraryTab = subTab;
                break;
            case "System":
                SystemTab = subTab;
                break;
            case "Plugins":
                vm.Plugins.IsRuntimeStatusTab = string.Equals(subTab, "RuntimeStatus", StringComparison.OrdinalIgnoreCase);
                break;
        }
    }

    private static string? NormalizeSearchTab(string? tab) => tab?.ToLowerInvariant() switch
    {
        "matching" => "Matching",
        "appsources" or "portable" or "portableapps" => "AppSources",
        "filters" => "Filters",
        "commands" => "Commands",
        "syntax" or "searchsyntax" or "regex" => "Syntax",
        _ => null
    };

    private static string? NormalizeWindowsTab(string? tab) => tab?.ToLowerInvariant() switch
    {
        "quicksearch" or "layout" => "QuickSearch",
        "quicklaunch" => "QuickLaunch",
        "fullsearch" or "searchwindow" => "FullSearch",
        "inlinesearch" or "inline" => "InlineSearch",
        "preview" or "previewwindow" or "previewproviders" => "Preview",
        "quickpanel" => "QuickPanel",
        "quicknavigation" or "quicknav" => "QuickNavigation",
        _ => null
    };

    private static string? NormalizeIndexTab(string? tab) => tab?.ToLowerInvariant() switch
    {
        "local" => "Local",
        "network" => "Network",
        "wsl" => "Wsl",
        "folders" => "Folders",
        "contentsearch" or "content" => "ContentSearch",
        "exclusions" or "rules" => "Exclusions",
        _ => null
    };

    private static string? NormalizeHotkeysTab(string? tab) => tab?.ToLowerInvariant() switch
    {
        "global" => "Global",
        "pluginactions" or "actions" => "PluginActions",
        "blacklist" => "Blacklist",
        _ => null
    };

    private static string? NormalizeLibraryTab(string? tab) => tab?.ToLowerInvariant() switch
    {
        "favorites" => "Favorites",
        "history" => "History",
        _ => null
    };

    private static string? NormalizeSystemTab(string? tab) => tab?.ToLowerInvariant() switch
    {
        "startupupdates" or "startup" or "updates" => "StartupUpdates",
        "diagnostics" or "service" or "logs" => "Diagnostics",
        "backupabout" or "about" or "backup" => "BackupAbout",
        _ => null
    };

    private static void OpenWindowDemo(string? kind)
    {
        if (System.Windows.Application.Current == null)
            return;

        switch (kind)
        {
            case "QuickSearch":
                (System.Windows.Application.Current.MainWindow as QuickSearchWindow)?.ShowWindow();
                break;
            case "FullSearch":
                AppWindowManager.ShowSearchWindow();
                break;
        }
    }
}
