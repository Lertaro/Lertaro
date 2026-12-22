using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Lertaro.App.Helpers;
using Lertaro.App.ViewModels.Settings;

namespace Lertaro.App;

// Activates settings search results by resolving their section and visual-tree target.
internal static class SettingsWindowSearchActivationHelper
{
    // Internal: called by SettingsWindowSearchExtensions.OnSettingsSearchKeyDown / OnSettingsSearchResultsMouseUp
    // and AppWindowManager.ShowSettingsWindowEntry.
    internal static void ActivateSearchResult(this SettingsWindow window, SettingsSearchResultItem item)
    {
        if (window.DataContext is SettingsViewModel vm)
            item.Activate?.Invoke(vm);

        window.SelectSection(item.Section);
        // Clearing the text fires TxtSettingsSearch_TextChanged, which closes the popup.
        window.TxtSettingsSearch.Text = string.Empty;

        if (item.TargetElementName != null)
            RevealNamedElement(window, item.Section, item.TargetElementName);
        else if (item.Reveal != null)
        {
            var reveal = item.Reveal;
            var section = item.Section;
            window.Dispatcher.BeginInvoke(new Action(() =>
            {
                var page = window.GetSectionPage(section);
                if (page == null) return;

                if (reveal.ListElementName.Length == 0)
                {
                    if (FindDescendantByDataContext(page, reveal.GroupItem) is not { } found) return;
                    RevealElement(found);
                    return;
                }

                if (ResolveNamedElement(page, reveal.ListElementName) is not ItemsControl list
                    || list.ItemContainerGenerator.ContainerFromItem(reveal.GroupItem) is not FrameworkElement groupContainer)
                    return;

                var target = reveal.ChildItem != null ? FindDescendantByDataContext(groupContainer, reveal.ChildItem) : null;
                target ??= groupContainer;
                RevealElement(target);
            }), DispatcherPriority.ContextIdle);
        }
    }

    internal static bool ExpandAncestorExpanders(DependencyObject element)
    {
        var expandedAny = false;
        var current = element;
        while (current != null)
        {
            if (current is Expander expander && !expander.IsExpanded)
            {
                expander.IsExpanded = true;
                expandedAny = true;
            }

            current = LogicalTreeHelper.GetParent(current)
                ?? (current is System.Windows.Media.Visual ? System.Windows.Media.VisualTreeHelper.GetParent(current) : null);
        }
        return expandedAny;
    }

    /// <summary>Expands collapsed ancestors, scrolls a named element into view, and flashes it.</summary>
    internal static void RevealNamedElement(SettingsWindow window, string section, string targetName) =>
        window.Dispatcher.BeginInvoke(new Action(() =>
        {
            if (ResolveNamedElement(window.GetSectionPage(section), targetName) is FrameworkElement target)
                RevealElement(target);
        }), DispatcherPriority.ContextIdle);

    private static void RevealElement(FrameworkElement target)
    {
        if (ExpandAncestorExpanders(target))
            target.UpdateLayout();
        target.BringIntoView();
        SettingsSearchHighlight.Show(target);
    }

    internal static FrameworkElement? ResolveNamedElement(FrameworkElement? root, string path)
    {
        var current = root;
        foreach (var segment in path.Split('/'))
        {
            // A data template has its own name scope for each row. Skip collapsed editors
            // and fields that don't apply to this row's type.
            if (current is ItemsControl list)
            {
                var scope = list is System.Windows.Controls.ListBox { SelectedItem: { } selected }
                    ? list.ItemContainerGenerator.ContainerFromItem(selected)
                    : list;
                current = scope == null ? null : FindDescendant(scope, element => element.Name == segment, visibleOnly: true);
            }
            else
            {
                current = current?.FindName(segment) as FrameworkElement;
            }
        }
        return current;
    }

    private static FrameworkElement? FindDescendantByDataContext(DependencyObject root, object dataContext) =>
        FindDescendant(root, element => ReferenceEquals(element.DataContext, dataContext));

    private static FrameworkElement? FindDescendant(DependencyObject root, Func<FrameworkElement, bool> matches, bool visibleOnly = false)
    {
        var childCount = System.Windows.Media.VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < childCount; i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
            if (visibleOnly && child is UIElement { Visibility: not Visibility.Visible })
                continue;
            if (child is FrameworkElement fe && matches(fe))
                return fe;

            if (FindDescendant(child, matches, visibleOnly) is FrameworkElement found)
                return found;
        }
        return null;
    }

    internal static FrameworkElement? GetSectionPage(this SettingsWindow window, string section) => section switch
    {
        "Home" => window.PageHome,
        "Search" => window.PageSearch,
        "Windows" => window.PageWindows,
        "Index" => window.PageIndex,
        "Hotkeys" => window.PageHotkeys,
        "Library" => window.PageLibrary,
        "LocalSend" => window.PageLocalSend,
        "Plugins" => window.PagePlugins,
        "Appearance" => window.PageAppearance,
        "System" => window.PageSystem,
        _ => null,
    };

    // The launch panel's tab-strip menu lands on the data-source checkbox for one tab, not just the
    // Start Page tab: the page opens on the item list, so the section switch happens here too before
    // the same deferred container-resolution + highlight the search reveal uses.
    internal static void ShowQuickLaunchSource(this SettingsWindow window, string sourceId)
    {
        if (window.DataContext is not SettingsViewModel vm)
            return;

        var source = vm.QuickLaunch.Sources.FirstOrDefault(option =>
            string.Equals(option.Id, sourceId, StringComparison.OrdinalIgnoreCase));

        window.SelectSection("Windows/QuickLaunch");
        vm.QuickLaunch.SelectedSection = "Sources";
        if (source == null)
            return;

        window.Dispatcher.BeginInvoke(new Action(() =>
        {
            if (window.PageWindows.FindName("TabQuickLaunch") is FrameworkElement quickLaunchPage
                && quickLaunchPage.FindName("QuickLaunchSourcesList") is ItemsControl list
                && list.ItemContainerGenerator.ContainerFromItem(source) is FrameworkElement target)
            {
                target.BringIntoView();
                SettingsSearchHighlight.Show(target);
            }
        }), DispatcherPriority.ContextIdle);
    }
}
