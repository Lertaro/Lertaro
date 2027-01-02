using System.Windows;
using System.Windows.Controls;
using Lertaro.App.Views.Settings;

namespace Lertaro.App.Tests.Views.Settings;

[TestClass]
public sealed class SettingsPagePrewarmerTests
{
    [StaTestMethod]
    public void RestoreAfterPrewarm_CollapsesOnlyStillHiddenPage()
    {
        var page = new UserControl { Visibility = Visibility.Hidden };
        SettingsPagePrewarmer.RestoreAfterPrewarm(page);
        Assert.AreEqual(Visibility.Collapsed, page.Visibility);
    }

    [StaTestMethod]
    public void RestoreAfterPrewarm_LeavesPageVisibleWhenSelectedDuringLayout()
    {
        var page = new UserControl { Visibility = Visibility.Hidden };
        // The page was selected while the prewarm layout pass was running: ApplySelectedSection made
        // it Visible. The trailing prewarm cleanup must not collapse the page the user is now on.
        page.Visibility = Visibility.Visible;

        SettingsPagePrewarmer.RestoreAfterPrewarm(page);

        Assert.AreEqual(Visibility.Visible, page.Visibility);
    }
}
