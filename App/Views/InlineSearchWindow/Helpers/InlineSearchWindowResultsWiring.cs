using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ListBoxItem = System.Windows.Controls.ListBoxItem;

namespace Lertaro.App.Views.InlineSearchWindow.Helpers;

// Connects scrolling, selection, and mouse handlers for inline result and action lists.
internal static class InlineSearchWindowResultsWiring
{
    public static void Attach(Lertaro.App.InlineSearchWindow window)
    {
        var inputHandler = window.InputHandler;
        var lstResults = window.LstResults;

        window.CommandBindings.Add(new CommandBinding(InlineDialogNavigation.JumpToFolder,
            (_, e) => InlineDialogNavigation.Jump(window, e.Parameter as AppSearchResult),
            (_, e) => e.CanExecute = window.Manager.ExplorerTracker.IsActiveWindowDialog
                && e.Parameter is AppSearchResult { IsDir: false } file
                && InlineDialogNavigation.FolderTarget(file) != null));

        lstResults.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((_, e) =>
        {
            inputHandler.UpdateShortcutHints();
            if (e.VerticalChange != 0 && e.ViewportHeight != window.CardSizing.CurrentLayout().ShownItems)
            {
                window.CardSizing.RequestCardHeight();
                if (window.ViewModel.IsSearching) inputHandler.QueueResultsLayoutUpdate();
            }

            // A title scrolling out shrinks the viewport after WPF has already scrolled to the
            // selected row or the end. Keep that bottom row in view through the resize.
            if (e.ViewportHeightChange < 0 && e.ExtentHeightChange == 0 && e.VerticalOffset > 0
                && e.OriginalSource is ScrollViewer viewer)
            {
                var oldEnd = e.VerticalOffset + e.ViewportHeight - e.ViewportHeightChange;
                if (oldEnd == e.ExtentHeight) viewer.ScrollToBottom();
                else if (lstResults.SelectedIndex == oldEnd - 1) lstResults.ScrollIntoView(lstResults.SelectedItem);
            }
        }));
        lstResults.SelectionChanged += (s, e) =>
        {
            inputHandler.SyncExplorerSelection();
            inputHandler.UpdatePathPreviewVisibility();
        };

        lstResults.PreviewMouseLeftButtonUp += (s, e) =>
        {
            if (InlineSearchWindowInputHandler.FindVisualParent<System.Windows.Controls.Button>(
                e.OriginalSource as DependencyObject) != null) return;
            var item = InlineSearchWindowInputHandler.FindVisualParent<ListBoxItem>(e.OriginalSource as DependencyObject);
            if (item != null && item.Content is AppSearchResult result)
            {
                e.Handled = true;
                var asAdmin = Keyboard.Modifiers == ModifierKeys.Control;
                InlineSearchNavigator.ExecuteSearchResult(window, result, asAdmin);
            }
        };

        lstResults.PreviewMouseRightButtonUp += (s, e) =>
        {
            var item = InlineSearchWindowInputHandler.FindVisualParent<ListBoxItem>(e.OriginalSource as DependencyObject);
            if (item != null && item.Content is AppSearchResult result)
            {
                e.Handled = true;
                lstResults.SelectedItem = result;
                window.MenuPresenter.EnterActionsMode(result);
            }
        };

        window.LstActions.PreviewMouseLeftButtonUp += window.MenuPresenter.HandleActionsPreviewMouseLeftButtonUp;
    }
}
