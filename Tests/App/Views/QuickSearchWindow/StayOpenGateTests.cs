using System.IO;
using System.Xml.Linq;
using System.Windows.Media;
using Lertaro.App.Services.Theme;

namespace Lertaro.App.Tests.Views.QuickSearchWindow;

[TestClass]
[DoNotParallelize]
public sealed class StayOpenGateTests
{
    [STATestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ServiceWarningOverridesStayOpenAndTracksThemeChanges(bool onLeft)
    {
        var control = new SearchBoxControl { IsIconOnLeft = onLeft, Width = 600, Height = 40 };
        control.Resources["AccentBlue"] = Brushes.Blue;
        control.Resources["WarningBrush"] = Brushes.Orange;
        control.Measure(new System.Windows.Size(600, 40));
        control.Arrange(new System.Windows.Rect(0, 0, 600, 40));
        var logo = Assert.IsInstanceOfType<System.Windows.Controls.Image>(
            control.FindName(onLeft ? "LeftBrandIcon" : "RightBrandIcon"));
        Assert.AreEqual(0.6, logo.Opacity);
        Assert.AreSame(Brushes.Blue, ThemedWindowIconHelper.GetIconBrush(logo));

        control.IsStayOpen = true;
        Assert.AreEqual(1.0, logo.Opacity);
        control.IsServiceRunning = false;
        Assert.AreEqual(0.8, logo.Opacity);
        Assert.AreSame(Brushes.Orange, ThemedWindowIconHelper.GetIconBrush(logo));

        control.Resources["AccentBlue"] = Brushes.Green;
        control.Resources["WarningBrush"] = Brushes.Red;
        Assert.AreSame(Brushes.Red, ThemedWindowIconHelper.GetIconBrush(logo));
        control.IsServiceRunning = true;
        Assert.AreSame(Brushes.Green, ThemedWindowIconHelper.GetIconBrush(logo));
        Assert.AreEqual(1.0, logo.Opacity);
        control.IsStayOpen = false;
        Assert.AreEqual(0.6, logo.Opacity);
    }

    [TestMethod]
    public void BothLogoGridsDeclareTheMiddleClickHandler()
    {
        var logos = LoadSearchBox().Descendants().Where(e => (string?)e.Attribute("MouseUp") == "Icon_MouseUp").ToList();
        Assert.HasCount(2, logos);
        CollectionAssert.AreEquivalent(new[] { "0", "3" }, logos.Select(e => (string?)e.Attribute("Grid.Column")).ToArray());
        Assert.IsTrue(logos.All(e => e.Name.LocalName == "Grid"));
    }

    private static XDocument LoadSearchBox()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "AGENTS.md"))) dir = dir.Parent;
        Assert.IsNotNull(dir, "could not locate the repository root");
        return XDocument.Load(Path.Combine(dir.FullName, "App/Views/Controls/SearchBoxControl.xaml"));
    }
}
