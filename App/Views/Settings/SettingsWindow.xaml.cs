using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Lertaro.App.ViewModels.Settings;

using Lertaro.App.Services.ShellIcons;
using Lertaro.App.Services.Theme;
using Lertaro.App.Helpers.Visuals;
using Lertaro.App.Views.Settings;
using Lertaro.App.Views.Settings.Hotkey;
using Lertaro.App.Views.Settings.Plugins;
using Lertaro.App.Views.Settings.Search;
using Lertaro.App.Views.Settings.SystemMaintenance;
using Lertaro.App.Views.Settings.Windows;
namespace Lertaro.App;

// Window chrome and the sidebar's own section-switching. Search box/popup logic lives in
// SettingsWindowSearchExtensions.cs (extension methods, kept separate to stay under the file-length
// convention) -- the three XAML-wired event handlers below stay here since XAML event wiring resolves
// by reflection and can't target an extension method.
public partial class SettingsWindow : Window
{
    private int _validationErrorCount;

    public static readonly DependencyProperty IsSidebarCompactProperty = DependencyProperty.Register(
        nameof(IsSidebarCompact), typeof(bool), typeof(SettingsWindow));

    public bool IsSidebarCompact
    {
        get => (bool)GetValue(IsSidebarCompactProperty);
        private set => SetValue(IsSidebarCompactProperty, value);
    }

    // Lazily constructed on first visit instead of all being built (and their full visual trees
    // realized) up front -- see issue #186: opening even a single cheap tab like About used to pay for
    // every other tab's construction too. AddPage parents each one into PagesHost (see SettingsWindow.xaml)
    // the first time its property is touched; ApplySelectedSection only ever touches the tab it's
    // switching to (plus whichever was already visible), never the untouched ones, so tabs the user never
    // visits stay unbuilt for the whole window's lifetime.
    private HomeSettingsPage? _pageHome;
    private SearchSettingsPage? _pageSearch;
    private WindowsSettingsPage? _pageWindows;
    private IndexSettingsPage? _pageIndex;
    private HotkeySettingsPage? _pageHotkeys;
    private LibrarySettingsPage? _pageLibrary;
    private Views.Settings.LocalSend.LocalSendSettingsPage? _pageLocalSend;
    private PluginManagementSettingsPage? _pagePlugins;
    private AppearanceSettingsPage? _pageAppearance;
    private SystemSettingsPage? _pageSystem;
    private readonly SettingsPagePrewarmer _pagePrewarmer;

    internal HomeSettingsPage PageHome => _pageHome ??= AddPage(new HomeSettingsPage());
    internal SearchSettingsPage PageSearch => _pageSearch ??= AddPage(new SearchSettingsPage());
    internal WindowsSettingsPage PageWindows => _pageWindows ??= AddPage(new WindowsSettingsPage());
    internal IndexSettingsPage PageIndex => _pageIndex ??= AddPage(new IndexSettingsPage());
    internal HotkeySettingsPage PageHotkeys => _pageHotkeys ??= AddPage(new HotkeySettingsPage { DataContext = ((SettingsViewModel)DataContext).Hotkeys });
    internal LibrarySettingsPage PageLibrary => _pageLibrary ??= AddPage(new LibrarySettingsPage());
    internal Views.Settings.LocalSend.LocalSendSettingsPage PageLocalSend => _pageLocalSend ??= AddPage(new Views.Settings.LocalSend.LocalSendSettingsPage { DataContext = ((SettingsViewModel)DataContext).LocalSend });
    internal PluginManagementSettingsPage PagePlugins => _pagePlugins ??= AddPage(new PluginManagementSettingsPage { DataContext = ((SettingsViewModel)DataContext).Plugins });
    internal AppearanceSettingsPage PageAppearance => _pageAppearance ??= AddPage(new AppearanceSettingsPage());
    internal SystemSettingsPage PageSystem => _pageSystem ??= AddPage(new SystemSettingsPage());

    private T AddPage<T>(T page) where T : FrameworkElement
    {
        page.Visibility = Visibility.Collapsed;
        PagesHost.Children.Add(page);
        return page;
    }

    public SettingsWindow()
    {
        InitializeComponent();
        // Menu only. This window has custom chrome, so Alt+Space would drop an OS-drawn box clipped by
        // its own rounded corners, but it is an ordinary window the user opens and is done with, so
        // Alt+F4 stays working.
        SystemMenuBlocker.Attach(this, blockClose: false);
        // Same WM_GETMINMAXINFO interception the full search window uses. A borderless window maximizes
        // to the whole monitor rather than its work area, so without this it covers the taskbar.
        MaximizeBoundsHelper.Attach(this);
        ThemedWindowIconHelper.Apply(this);
        // The corners are the window's own shape now rather than a painting inside a transparent one.
        // Windows 11 rounds the real window; older Windows keeps the painted radius above.
        DwmWindowCorners.ApplyRound(this);
        ThemedWindowIconHelper.Apply(TitleBarLogo);
        var vm = new SettingsViewModel();
        DataContext = vm;
        vm.Navigation.NavigateRequested += route =>
        {
            TxtSettingsSearch.Text = string.Empty;
            SelectSection(route);
        };
        _pagePrewarmer = new SettingsPagePrewarmer(this);
        Loaded += (_, _) =>
        {
            UpdateSidebarLayout(ActualWidth);
            if (LstSections.SelectedItem == null && LstSectionsBottom.SelectedItem == null) LstSections.SelectedIndex = 0;
            FocusSearchBox();
            // Now that the window and its first page are up, fill in the tabs the user has not visited.
            _pagePrewarmer.Begin();
        };
        // Closing via OK, window chrome, Alt+F4 or Close() all wait for an in-flight save.
        Closing += async (_, e) =>
        {
            if (vm.PendingApply.IsCompleted) return;
            e.Cancel = true;
            await vm.PendingApply;
            if (IsLoaded) Close();
        };
        Closed += async (_, _) =>
        {
            _pagePrewarmer.Stop();
            vm.Cleanup();
            // Release cached bitmaps, and let the trimmer hand the working set back later: trimming here
            // meant a blocking GC.WaitForPendingFinalizers on this thread, which is one finalizer that
            // wants the UI thread away from a hang (see SearchWindow's own note on the same call).
            ShellIconHelper.ClearCache();
            Services.IdleWorkingSetTrimmer.RequestTrim();
            await vm.RestartPluginsAfterCloseAsync();
        };
        this.AddHandler(Validation.ErrorEvent, new EventHandler<ValidationErrorEventArgs>(OnValidationError));
        // The popup is StaysOpen="True" (see its XAML comment), so it won't auto-close when the whole
        // window loses focus -- close it explicitly instead of leaving a stale flyout floating over
        // whatever the user alt-tabbed to.
        Deactivated += (_, _) => this.CloseSearchPopup();
        PreviewKeyDown += OnWindowPreviewKeyDown;
    }

    private void OnWindowPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
        {
            FocusSearchBoxAndSelectAll();
            e.Handled = true;
            return;
        }

        if ((e.Key == Key.OemQuestion || e.Key == Key.Divide)
            && Keyboard.Modifiers == ModifierKeys.None
            && Keyboard.FocusedElement is not System.Windows.Controls.Primitives.TextBoxBase
            && Keyboard.FocusedElement is not PasswordBox)
        {
            FocusSearchBoxAndSelectAll();
            e.Handled = true;
        }
    }

    private void FocusSearchBoxAndSelectAll()
    {
        TxtSettingsSearch.Focus();
        Keyboard.Focus(TxtSettingsSearch);
        TxtSettingsSearch.SelectAll();
    }

    // Called on first Loaded, and again by AppWindowManager whenever an already-open (cached, just
    // hidden) window is re-shown -- Loaded only fires once per window lifetime, so that reuse path
    // wouldn't otherwise get focus back on the search box.
    public void FocusSearchBox() => Dispatcher.BeginInvoke(new Action(() =>
    {
        // Focus doesn't reliably stick if requested before the window has actually finished
        // activating -- deferring to Background priority (same pattern QuickSearchWindow uses for its
        // own search box) waits until layout/activation settles first.
        TxtSettingsSearch.Focus();
        Keyboard.Focus(TxtSettingsSearch);
    }), System.Windows.Threading.DispatcherPriority.Background);

    private void TxtSettingsSearch_TextChanged(object sender, TextChangedEventArgs e) => this.OnSettingsSearchTextChanged();

    private void SettingsWindow_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateSidebarLayout(e.NewSize.Width);

    private void UpdateSidebarLayout(double windowWidth)
    {
        IsSidebarCompact = SettingsSidebarLayout.IsCompact(windowWidth);
        SidebarColumn.Width = IsSidebarCompact ? new GridLength(SettingsSidebarLayout.CompactWidth) : GridLength.Auto;
    }

    private void TxtSettingsSearch_KeyDown(object sender, System.Windows.Input.KeyEventArgs e) => this.OnSettingsSearchKeyDown(e);

    private void LstSearchResults_MouseUp(object sender, MouseButtonEventArgs e) => this.OnSettingsSearchResultsMouseUp(e);

    private void OnValidationError(object? sender, ValidationErrorEventArgs e)
    {
        if (e.Action == ValidationErrorEventAction.Added)
            _validationErrorCount++;
        else
            _validationErrorCount--;

        if (DataContext is SettingsViewModel vm)
        {
            vm.CanApply = _validationErrorCount == 0;
        }
    }

    // Case-insensitive: callers may provide a section name, "Section/SubTab", or a legacy section
    // route from the host UI, SDK, or external URI links. An optional "#Element" suffix also reveals
    // (expands/scrolls to) a named control on the destination page.
    public void SelectSection(string tag)
    {
        if (LstSections == null || LstSectionsBottom == null)
            return;

        string? anchor = null;
        var hash = tag.IndexOf('#');
        if (hash >= 0)
        {
            anchor = tag[(hash + 1)..];
            tag = tag[..hash];
        }

        var (section, subTab) = SettingsNavigationState.ResolveRoute(tag);
        if (DataContext is SettingsViewModel vm)
            vm.Navigation.ApplySubTab(vm, section, subTab);

        void RevealAnchor()
        {
            if (!string.IsNullOrEmpty(anchor))
                SettingsWindowSearchActivationHelper.RevealNamedElement(this, section, anchor);
        }

        foreach (ListBoxItem item in LstSections.Items)
        {
            if (string.Equals(item.Tag as string, section, StringComparison.OrdinalIgnoreCase))
            {
                var alreadySelected = ReferenceEquals(LstSections.SelectedItem, item);
                LstSectionsBottom.SelectedItem = null;
                LstSections.SelectedItem = item;
                // SelectionChanged does not fire when the item is already selected; apply explicitly so a
                // selected-but-not-visible page still comes back.
                if (alreadySelected)
                    ApplySelectedSection(section);
                RevealAnchor();
                return;
            }
        }
        foreach (ListBoxItem item in LstSectionsBottom.Items)
        {
            if (string.Equals(item.Tag as string, section, StringComparison.OrdinalIgnoreCase))
            {
                var alreadySelected = ReferenceEquals(LstSectionsBottom.SelectedItem, item);
                LstSections.SelectedItem = null;
                LstSectionsBottom.SelectedItem = item;
                if (alreadySelected)
                    ApplySelectedSection(section);
                RevealAnchor();
                return;
            }
        }
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState != MouseButtonState.Pressed) return;

        if (e.ClickCount == 2)
        {
            ToggleMaximize();
            return;
        }

        WindowMaximizedDragHelper.DragMoveOrRestore(this, e);
    }

    private void BtnMinimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void BtnMaximize_Click(object sender, RoutedEventArgs e) => ToggleMaximize();

    private void ToggleMaximize() =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    // Custom chrome paints its own rounded frame. Maximized, that is wrong: the rounding leaves cut corners
    // against the screen edge and the 1 DIP border is a line along it, so both are flattened while maximized
    // and restored afterwards. Mirrors the full search window's SearchWindowChromeHandler.HandleStateChanged.
    private void Window_StateChanged(object sender, EventArgs e)
    {
        var maximized = WindowState == WindowState.Maximized;

        BtnMaximize.Content = maximized ? "" : "";

        // Restored from the token the markup set rather than a number repeated here, so the two cannot
        // drift apart the next time the contour changes.
        var resting = (CornerRadius)FindResource("CornerRadiusWindow");
        MainBorder.CornerRadius = maximized ? new CornerRadius(0) : resting;
        MainBorder.BorderThickness = new Thickness(maximized ? 0 : 1);
        ClippingBorder.CornerRadius = maximized ? new CornerRadius(0) : resting;
    }

    private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();

    private async void BtnOk_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is SettingsViewModel vm && await vm.ApplyAsync())
            Close();
    }

    // The bottom-docked "About" entry lives in its own ListBox (see XAML comment on LstSectionsBottom) so
    // it can be pinned to the sidebar's bottom edge -- both lists feed the same page-switching logic below
    // and clear each other's selection so only one item is ever highlighted at a time.
    private void LstSections_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (LstSections.SelectedItem == null)
            return;

        LstSectionsBottom.SelectedItem = null;
        ApplySelectedSection((LstSections.SelectedItem as ListBoxItem)?.Tag as string ?? "Home");
    }

    private void LstSectionsBottom_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (LstSectionsBottom.SelectedItem == null)
            return;

        LstSections.SelectedItem = null;
        ApplySelectedSection((LstSectionsBottom.SelectedItem as ListBoxItem)?.Tag as string ?? "System");
    }

    // Clicking the item that is already selected raises no SelectionChanged. Re-apply its section so a
    // page that was left hidden while selected can be shown again by a normal click.
    private void SidebarListBox_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source
            && ItemsControl.ContainerFromElement((ItemsControl)sender, source) is ListBoxItem { IsSelected: true, Tag: string tag })
            ApplySelectedSection(tag);
    }

    private void ApplySelectedSection(string tag)
    {
        // Covers navigating via the sidebar directly while a search popup happens to be open (typed a
        // query, then clicked a section instead of a result) -- clearing the text closes the popup too.
        TxtSettingsSearch.Text = string.Empty;

        // Only ever constructs the page being entered (this.GetSectionPage lazily builds it on first
        // visit), never the other, still untouched tabs, which is the whole point of the lazy PageXxx
        // properties above. Collapsing every other built page instead of trusting a single "current"
        // pointer keeps the result correct even if an earlier switch was interrupted mid-way or a
        // prewarm pass touched a page's visibility.
        var page = this.GetSectionPage(tag);
        if (page == null)
            return;
        foreach (UIElement child in PagesHost.Children)
            child.Visibility = ReferenceEquals(child, page) ? Visibility.Visible : Visibility.Collapsed;
    }
}
