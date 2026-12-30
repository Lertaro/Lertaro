using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Lertaro.App.ViewModels.Settings;
using Lertaro.App.Views.Settings.QuickPanel;
using Lertaro.App.Views.Settings.Windows;

namespace Lertaro.App.Tests.Views.Settings.Windows;

[TestClass]
[DoNotParallelize]
public sealed class WindowsSettingsPageTests
{
    [StaTestMethod]
    public void QuickPanelTab_ScrollsPageInsteadOfSqueezingWorkspacePane()
    {
        var window = new SettingsWindow();
        try
        {
            window.SelectSection("Windows/QuickPanel");
            var vm = Assert.IsInstanceOfType<SettingsViewModel>(window.DataContext);
            vm.QuickPanel.AddTabCommand.Execute(null);

            var page = Assert.IsInstanceOfType<WindowsSettingsPage>(window.GetSectionPage("Windows"));
            var tab = Assert.IsInstanceOfType<QuickPanelSettingsPage>(page.FindName("TabQuickPanel"));
            var list = Assert.IsInstanceOfType<ListBox>(tab.FindName("ListQuickPanelWorkspaces"));
            var recentFiles = Assert.IsInstanceOfType<Expander>(page.FindName("ExpRecentFiles"));

            Layout(page);
            Assert.IsLessThan(double.PositiveInfinity, list.MaxHeight);
            recentFiles.IsExpanded = true;
            Layout(page);

            var scrollViewer = FindAncestorScrollViewer(tab);
            Assert.IsNotNull(scrollViewer, "the Quick Panel tab must live inside a page-level vertical ScrollViewer");
            Assert.AreEqual(ScrollBarVisibility.Auto, scrollViewer!.VerticalScrollBarVisibility);
            Assert.IsGreaterThan(0, scrollViewer.ScrollableHeight, "expanding Recent Files must scroll the page instead of squeezing the workspace card");
            Assert.IsGreaterThan(0, list.ActualHeight);
        }
        finally
        {
            (window.DataContext as SettingsViewModel)?.Cleanup();
            window.Close();
        }
    }

    private static void Layout(FrameworkElement page)
    {
        page.Measure(new Size(900, 500));
        page.Arrange(new Rect(0, 0, 900, 500));
        page.UpdateLayout();
    }

    private static ScrollViewer? FindAncestorScrollViewer(DependencyObject element)
    {
        for (var current = VisualTreeHelper.GetParent(element); current != null; current = VisualTreeHelper.GetParent(current))
        {
            if (current is ScrollViewer scrollViewer)
                return scrollViewer;
        }
        return null;
    }
}
