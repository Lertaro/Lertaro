using System.Windows;
using System.Windows.Controls;
using Lertaro.App.ViewModels.Settings;
using Lertaro.App.ViewModels.Settings.Plugins;

namespace Lertaro.App.Tests.Views.Settings;

[TestClass]
[DoNotParallelize]
public sealed class SettingsWindowTests
{
    [StaTestMethod]
    public void SearchResults_VirtualizeRowsAndReturnToFirstMatchAfterTyping()
    {
        var window = new SettingsWindow();
        try
        {
            var list = window.LstSearchResults;
            var popup = window.SearchResultsPopup;
            void Layout()
            {
                popup.Child.Measure(new Size(popup.Width, double.PositiveInfinity));
                popup.Child.Arrange(new Rect(popup.Child.DesiredSize));
                popup.Child.UpdateLayout();
            }

            var vm = (SettingsViewModel)window.DataContext;
            var components = Enumerable.Range(0, 200).Select(i => new PluginComponentViewModel(
                $"test{i}", PluginComponentType.Action, $"ArkeTest{i}", true, i % 2 == 0 ? "Description" : "")).ToList();
            vm.Plugins.Plugins.Add(new PluginInfoViewModel("Example", "1", "Example.dll", "1", components, []));
            window.TxtSettingsSearch.Text = "a";
            Layout();
            Assert.IsGreaterThanOrEqualTo(200, list.Items.Count);
            Assert.IsNotNull(list.ItemContainerGenerator.ContainerFromIndex(0));
            Assert.IsNull(list.ItemContainerGenerator.ContainerFromIndex(list.Items.Count - 1));

            list.SelectedIndex = list.Items.Count - 1;
            list.ScrollIntoView(list.SelectedItem);
            Layout();
            Assert.IsNotNull(list.ItemContainerGenerator.ContainerFromIndex(list.SelectedIndex));

            window.TxtSettingsSearch.Text = "arke";
            Layout();
            Assert.AreEqual(0, list.SelectedIndex);
            Assert.IsNotNull(list.ItemContainerGenerator.ContainerFromIndex(0));
        }
        finally
        {
            window.CloseSearchPopup();
            (window.DataContext as SettingsViewModel)?.Cleanup();
            window.Close();
        }
    }

    [StaTestMethod]
    public void SectionSwitch_LeavesExactlyTheTargetPageVisible()
    {
        var window = new SettingsWindow();
        try
        {
            window.SelectSection("Home");
            Assert.AreEqual(Visibility.Visible, window.PageHome.Visibility);

            // Simulates a stale sibling left visible by an interrupted switch or a prewarm pass:
            // the next switch must still leave only the target page visible, regardless of z-order.
            window.PageSearch.Visibility = Visibility.Visible;
            window.SelectSection("Appearance");

            var visible = window.PagesHost.Children.OfType<UIElement>()
                .Where(child => child.Visibility == Visibility.Visible)
                .ToList();
            Assert.HasCount(1, visible);
            Assert.AreSame(window.PageAppearance, visible[0]);
            Assert.AreEqual(Visibility.Collapsed, window.PageHome.Visibility);
            Assert.AreEqual(Visibility.Collapsed, window.PageSearch.Visibility);
        }
        finally
        {
            (window.DataContext as SettingsViewModel)?.Cleanup();
            window.Close();
        }
    }

    [StaTestMethod]
    public void SelectSection_ReappliesWhenTargetIsAlreadySelected()
    {
        var window = new SettingsWindow();
        try
        {
            window.SelectSection("Appearance");
            // Simulates the page having been hidden while its sidebar item stayed selected; clicking
            // that same item again raises no SelectionChanged, so navigation must re-apply explicitly.
            window.PageAppearance.Visibility = Visibility.Collapsed;

            window.SelectSection("Appearance");

            Assert.AreEqual(Visibility.Visible, window.PageAppearance.Visibility);
        }
        finally
        {
            (window.DataContext as SettingsViewModel)?.Cleanup();
            window.Close();
        }
    }
}
