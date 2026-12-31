using System.Windows;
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
}
