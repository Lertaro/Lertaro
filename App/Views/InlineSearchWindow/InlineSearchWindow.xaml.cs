using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Input;
using Lertaro.App.Services;
using ListBox = System.Windows.Controls.ListBox;
using Lertaro.App.Views.InlineSearchWindow.Helpers;
using Lertaro.App.ViewModels.Search;
using Lertaro.App.Services.AppWindow;
using Lertaro.App.Services.Theme;
using Lertaro.App.Services.ShellMenu.Presenter;
using Lertaro.App.Helpers.Visuals;
using Lertaro.Core;
namespace Lertaro.App;

/// <summary>
/// Compact inline search card summoned by typing. Docked to a host window it uses the drop-down layout:
/// search box pinned at the top, results growing downward. Anchoring at the bottom-right corner with
/// results expanding upward is only the fallback for when no valid dock rectangle is available.
/// </summary>
public partial class InlineSearchWindow : Window, ISearchWindow
{
    private readonly QuickSearchViewModel _viewModel;
    private readonly InlineSearchManager _manager;
    private readonly ShellMenuPresenter _menuPresenter;
    private readonly InlineSearchWindowInputHandler _inputHandler;
    private bool _isImeComposing;
    private readonly InlineSearchWindowPositioner _positioner;
    private readonly DispatcherTimer _activeTimer;
    private string _searchText = string.Empty;
    private readonly InlineCardSizingSupport _sizing;
    private readonly InlineSearchFocusSupport _focusSupport;
    public ShellMenuPresenter MenuPresenter => _menuPresenter;
    public QuickSearchViewModel ViewModel => _viewModel;
    public InlineSearchManager Manager => _manager;
    public InlineSearchWindowInputHandler InputHandler => _inputHandler;
    public InlineSearchWindowPositioner Positioner => _positioner;

    /// <summary>The card's own sizing and row count.</summary>
    internal InlineCardSizingSupport CardSizing => _sizing;

    // Window-wide (not just the results ListBox -- see ResultsDragDropHelper's own down/up tracking,
    // which is scoped to just that control) record of "a left-button press landed somewhere in this
    // window and hasn't been matched by a release yet". WPF's mouse button state can end up reporting
    // Pressed during a later plain hover with NO down/up ever observed on the results list at all --
    // meaning the press landed on some OTHER part of this window (a margin, the search box, etc.),
    // and this window was then torn down (CloseInlineSearch) before the
    // matching release ever reached any Lertaro-owned window to clear it, leaving it stuck on the
    // next window's hover. CloseInlineSearch checks this before destroying the window.
    public bool HasPendingMouseDown { get; private set; }

    public InlineSearchWindow(QuickSearchViewModel viewModel, InlineSearchManager manager)
    {
        InitializeComponent();
        ThemedWindowIconHelper.Apply(this);
        SystemMenuBlocker.Attach(this);
        // The card is the window, so its corners are the window's own shape rather than a painting inside
        // a transparent one. Windows 11 rounds the real window; older Windows keeps the painted radius
        // ApplyLayoutMode maintains.
        DwmWindowCorners.ApplyRound(this);
        _viewModel = viewModel;
        _manager = manager;
        this.DataContext = _viewModel;
        _menuPresenter = new ShellMenuPresenter(this);
        _inputHandler = new InlineSearchWindowInputHandler(this);
        TextCompositionManager.AddPreviewTextInputStartHandler(SearchBox.SearchTextBox, (_, _) => _isImeComposing = true);
        TextCompositionManager.AddPreviewTextInputUpdateHandler(SearchBox.SearchTextBox, (_, _) => _isImeComposing = true);
        TextCompositionManager.AddPreviewTextInputHandler(SearchBox.SearchTextBox, (_, _) => _isImeComposing = false);
        SearchBox.SearchTextBox.PreviewKeyDown += (_, e) => _isImeComposing = e.Key == Key.Escape ? false : _isImeComposing;
        SearchBox.SearchTextBox.LostKeyboardFocus += (_, _) => _isImeComposing = false;
        _positioner = new InlineSearchWindowPositioner(this);

        // The logo is this card's drag handle, exactly as it is the quick window's: SearchBoxControl tells a
        // real drag apart from a plain click by movement distance, so the logo's own click (Quick Navigation,
        // wired only for a dialog host -- see InlineSearchWindowQuickNavWiring) keeps working alongside it.
        //
        // IsIconClickable has to be set for a drag to be honoured at all: it is the flag SearchBoxControl gates
        // its own press handling on, deliberately, so a press on a logo that was never opted in still falls
        // through to whatever hosts it. Setting it here rather than in the dialog-only wiring is what makes the
        // card draggable in every host, and it also gives the logo the interactive look (hover highlight, hand
        // cursor) it now deserves in every host.
        SearchBox.IsIconClickable = true;
        SearchBox.IsIconDraggable = true;
        SearchBox.IconDragStarted += _positioner.BeginUserDrag;
        SearchBox.IconDragCompleted += _positioner.RememberUserDrag;

        // And the same right click that brings the quick window back to the middle brings this card back to the
        // edge it docks to: it drops the displacement the drag above recorded, for this host.
        SearchBox.IconRightClicked += _positioner.ResetUserDrag;

        _sizing = new InlineCardSizingSupport(this);
        _sizing.Attach();
        _focusSupport = new InlineSearchFocusSupport(this);
        PreviewMouseLeftButtonDown += (_, _) => HasPendingMouseDown = true;
        PreviewMouseLeftButtonUp += (_, _) => HasPendingMouseDown = false;
        _activeTimer = new DispatcherTimer(DispatcherPriority.Background);
        _activeTimer.Interval = TimeSpan.FromMilliseconds(100);
        _activeTimer.Tick += (s, e) =>
        {
            var tracker = _manager.ExplorerTracker;
            if (tracker.IsActiveWindowDialog && tracker.ActiveHwnd != IntPtr.Zero)
            {
                if (!InlineSearchWindowNativeMethods.IsWindow(tracker.ActiveHwnd))
                {
                    // Logged before it closes, because the two handles disagreeing is the whole question: the
                    // tracker's answer moves with every activation event, while the card is docked to whichever
                    // window summoned it. A dead tracked handle beside a live docked host means the card is
                    // being destroyed for a window it was never on.
                    var docked = _manager.CurrentHostHwnd;
                    Logger.Log(
                        $"[InlineSearchWindow] Host watchdog: tracked 0x{tracker.ActiveHwnd:x} is gone "
                        + $"while docked is 0x{docked:x} (alive={InlineSearchWindowNativeMethods.IsWindow(docked)}).",
                        LogLevel.Debug);
                    _activeTimer.Stop();
                    _manager.CloseInlineSearch("HostWindowGone");
                }
            }

        };
        _activeTimer.Start();

        SearchBox.SearchTextBox.TextChanged += (s, e) =>
        {
            if (_isImeComposing) return;
            // While in Actions mode, ShellMenuPresenter owns this text (filtering the actions list, and
            // restoring the saved query on exit) -- treating either as "new typing" here would wipe the
            // results selection/scroll position the user had before entering the actions menu.
            if (_menuPresenter.IsInActionsMode) return;

            if (_searchText != SearchBox.SearchTextBox.Text)
            {
                _viewModel.IsInlineSearchContext = true;
                _searchText = SearchBox.SearchTextBox.Text;
                LstResults.SelectedIndex = -1;
                _inputHandler.ResetUserNavigation();
                _viewModel.SearchQuery = _searchText;
            }

        };
        this.PreviewKeyDown += (s, e) => _inputHandler.HandlePreviewKeyDown(e);

        // Use custom template for inline search that hides path/ParentDir

        if (TryFindResource("InlineSearchResultTemplate") is DataTemplate inlineTemplate)
        {
            LstResults.ItemTemplate = inlineTemplate;
        }

        _manager.ExplorerTracker.OnActiveWindowMoved += HandleActiveWindowMoved;

        InlineSearchWindowQuickNavWiring.Attach(this);
        InlineOpenedFoldersRefreshHelper.Attach(this);

        this.IsVisibleChanged += (s, e) =>
        {
            if (IsVisible)
            {
                _positioner.PositionWindow();

                // Re-arm the results height fixup on becoming visible. QueueResultsLayoutUpdate's deferred
                // callback bails out if the window isn't visible at the moment it finally runs (e.g. raced by
                // a rapid show/hide), and nothing else ever retries it -- so without this, LstResults can be
                // stuck at its XAML-default Height="0" (invisible) until some unrelated event happens to
                // repopulate Results. Re-queuing here closes that gap regardless of what caused the miss.
                _inputHandler.QueueResultsLayoutUpdate();
            }
            else
            {
                // A parked menu would consume the first Explorer keystroke before it can summon the card.
                _menuPresenter.ExitActionsMode(restoreFocus: false);
            }
        };

        this.SourceInitialized += (s, e) =>
        {
            // Composed on the CPU, like every card the user only ever summons (see CardRenderMode). Here, not
            // in the constructor: the handle does not exist yet there, and the mode is a property of the
            // composition target the handle brings with it.
            CardRenderMode.Apply(this);

            var helper = new System.Windows.Interop.WindowInteropHelper(this);
            var hwnd = helper.Handle;
            if (hwnd != IntPtr.Zero)
            {
                // 1. Set Extended Styles: WS_EX_TOOLWINDOW (hide from Alt+Tab)

                var exStyle = InlineSearchWindowNativeMethods.GetWindowLongPtr(hwnd, InlineSearchWindowNativeMethods.GWL_EXSTYLE);
                exStyle = new IntPtr(exStyle.ToInt64() | InlineSearchWindowNativeMethods.WS_EX_TOOLWINDOW);
                InlineSearchWindowNativeMethods.SetWindowLongPtr(hwnd, InlineSearchWindowNativeMethods.GWL_EXSTYLE, exStyle);

                // 2. Ensure topmost

                InlineSearchWindowNativeMethods.SetWindowPos(hwnd, InlineSearchWindowNativeMethods.HWND_TOPMOST, 0, 0, 0, 0,
                    InlineSearchWindowNativeMethods.SWP_NOMOVE | InlineSearchWindowNativeMethods.SWP_NOSIZE | InlineSearchWindowNativeMethods.SWP_SHOWWINDOW);
            }

            if (IsVisible) _positioner.PositionWindow();
        };

        this.Loaded += (s, e) =>
        {
            if (IsVisible) _positioner.PositionWindow();
        };

        this.SizeChanged += (s, e) =>
        {
            if (IsVisible)
            {
                _positioner.PositionWindow();
            }

        };

        _viewModel.Results.CollectionChanged += (s, e) =>
        {
            _inputHandler.SuppressExplorerSelectionSyncForResultRefresh();
            _inputHandler.QueueResultsLayoutUpdate();
        };

        // Wire up results/actions list scroll, selection, and mouse-click handlers.
        InlineSearchWindowResultsWiring.Attach(this);
    }

    // ==========================================
    // Exposed Child Controls matching QuickSearchWindow for ShellMenuPresenter

    // ==========================================

    public UIElement ResultsPanel => ResultsPanelControl;
    public ListBox LstResults => ResultsPanelControl.ResultsListBox;
    public Grid GridSearchResults => ResultsPanelControl.SearchResultsGrid;
    public Grid GridActions => ResultsPanelControl.ActionsGrid;
    public TextBlock TxtActionsTarget => ResultsPanelControl.ActionsTargetTextBlock;
    public ListBox LstActions => ResultsPanelControl.LstActions;
    public System.Windows.Controls.TextBox ActionsSearchTextBox => ResultsPanelControl.ActionsSearchTextBox;
    public bool UsesFloatingActionsMenu => false;
    bool ISearchWindow.KeepWindowOpenAfterActionsHotkey => false;
    public string SearchText => _searchText;
    public System.Windows.Controls.TextBox SearchTextBox => SearchBox.SearchTextBox;

    public bool IsInActionsMode
    {
        get => SearchBox.IsInActionsMode;
        set
        {
            SearchBox.IsInActionsMode = value;
            _viewModel.Search.IsActionsMode = value;
        }
    }

    public bool ActivateAndFocusSearchBox() => _focusSupport.ActivateAndFocus();

    /// <summary>Docks the card onto the window it is being summoned for.</summary>
    /// <remarks>
    /// Owner rather than topmost alone, because that is what keeps the card with its host's group; and it is
    /// re-applied on every summon now that the card outlives the summon it was built for -- the owner belongs
    /// to the handle, and the handle is what is being reused while the host window changes.
    /// </remarks>
    internal void HostOnto(IntPtr hostHwnd)
    {
        var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero || hostHwnd == IntPtr.Zero) return;
        InlineSearchWindowNativeMethods.SetWindowLongPtr(hwnd, InlineSearchWindowNativeMethods.GWL_HWNDPARENT, hostHwnd);
    }

    /// <summary>Takes the card off its host again, for when it is dismissed rather than destroyed.</summary>
    /// <remarks>
    /// The system destroys an owned window along with its owner. Left docked, a parked card therefore goes
    /// away with the host it was last summoned for -- and WPF reports that as a closed window, which the
    /// manager would keep handing to the next summon. Ownership is what keeps a visible card with its host's
    /// group, and nothing is served by keeping it once the card is out of sight.
    /// </remarks>
    internal void ReleaseHost()
    {
        var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        InlineSearchWindowNativeMethods.SetWindowLongPtr(hwnd, InlineSearchWindowNativeMethods.GWL_HWNDPARENT, IntPtr.Zero);
    }

    /// <summary>Restarts the watchdog after the previous host closed.</summary>
    internal void BeginSession()
    {
        _positioner.InvalidateDialogGeometry();
        InlineOpenedFoldersRefreshHelper.BeginSession(this);
        var hideHint = TranslationManager.Instance["InlineSearch_HideWithMiddleClick"];
        SearchBox.IconClickHint = _manager.ExplorerTracker.IsActiveWindowDialog
            ? $"{TranslationManager.Instance["InlineSearch_QuickNavTooltip"]}\n{hideHint}" : hideHint;
        _activeTimer.Start();
    }

    /// <summary>Puts back the keyboard layout that the last summon adopted from its host.</summary>
    internal void RestoreKeyboardLayout() => _focusSupport.RestoreLayout();

    // Eight callers reach this (every InlineSearchNavigator execution route, the actions-mode and plugin
    // surfaces), and they all mean the same thing here: put the card away because something was executed. The
    // reason names the method rather than the route, because naming a route would mean threading a reason
    // through all eight. Escape and Enter-on-empty (InlineSearchWindowInputHandler.ExitSearch) also land
    // here without executing anything, which is why claiming the execution is a separate method.
    public void HideWindow() => _manager.CloseInlineSearch("HideWindow");

    public void HideWindowAfterExecution()
    {
        // The hotkey, actions-mode and plugin surfaces hide BEFORE the action runs, so the flag has to be
        // claimed here: CloseInlineSearch sends IsExecuting as InlineSearchFinished's executed flag, and
        // without it every adapter is told the session was cancelled rather than confirmed.
        _manager.IsExecuting = true;
        HideWindow();
    }

    public void UpdateSearchDisplay(string text)
    {
        _searchText = text;
        LstResults.SelectedIndex = -1;
        _inputHandler.ResetUserNavigation();
        SearchBox.SearchTextBox.Text = text;
        SearchBox.SearchTextBox.CaretIndex = SearchBox.SearchTextBox.Text.Length;
        _viewModel.SearchQuery = text;
    }

    public void UpdateActionsLayout() => _inputHandler.UpdateActionsLayout();
    public void FocusSearch()
    {
        SearchBox.SearchTextBox.Focus();
        Keyboard.Focus(SearchBox.SearchTextBox);
    }
    public void LaunchByShortcutIndex(int num) => _inputHandler.LaunchByShortcutIndex(num);
    public void OpenFileOrFolderExternal(string path) => InlineSearchNavigator.OpenFileOrFolderExternal(this, path);
    public void OpenFileOrFolderAsAdminExternal(string path) => InlineSearchNavigator.OpenFileOrFolderAsAdminExternal(this, path);
    public void LocateInExplorerExternal(string path) => InlineSearchNavigator.LocateInExplorerExternal(this, path);
    public void ExecuteSearchResult(AppSearchResult result) => InlineSearchNavigator.ExecuteSearchResult(this, result);
    public void ExecuteSearchResultAsAdmin(AppSearchResult result) => InlineSearchNavigator.ExecuteSearchResult(this, result, asAdmin: true);
    public bool IsPointInsideWindowExternal(int x, int y) => InlineSearchWindowNativeMethods.IsPointInsideWindow(x, y);
    private void HandleActiveWindowMoved()
    {
        if (IsVisible)
        {
            // This is also the signal that the tracked dialog became measurable after all -- see
            // InlineSearchWindowPositioner.InvalidateDialogGeometry.
            _positioner.InvalidateDialogGeometry();
            _positioner.PositionWindow();
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _activeTimer?.Stop();
        _manager.ExplorerTracker.OnActiveWindowMoved -= HandleActiveWindowMoved;
        _menuPresenter.Dispose();
        // Cancel the in-flight search and release the per-session search service (this window's
        // view model is its own instance), matching the quick/full search windows.
        _viewModel.Dispose();
        _focusSupport.RestoreLayout();
        base.OnClosed(e);
    }
}
