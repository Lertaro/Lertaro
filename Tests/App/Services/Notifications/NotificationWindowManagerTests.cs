using System.Windows;
using Lertaro.App.Services.Notifications;
using Lertaro.App.Views.Notifications;
using Lertaro.PluginSdk.Abstractions;

namespace Lertaro.App.Tests.Services.Notifications;

[TestClass]
public sealed class NotificationWindowManagerTests
{
    [StaTestMethod]
    public void ReadAllTracksTheCardStackAndIgnoresBottomNotices()
    {
        var windows = new NotificationWindowManager(_ => { }, _ => { });
        NotificationRunner Add(NotificationPosition position)
        {
            var request = new NotificationRequest { Message = "Test", Position = position };
            var item = new NotificationItem(request, "Test", "Test", position, 5, null);
            windows.Present(item);
            windows.HideForSession(true);
            windows.Restack(animated: false);
            return windows.Countdown().Single(r => r.Item == item);
        }

        try
        {
            var first = (NotificationCardWindow)Add(NotificationPosition.CardStack).Window;
            Assert.AreEqual(Visibility.Collapsed, first.BtnReadAll.Visibility);
            Assert.AreEqual(Visibility.Visible, first.BtnClose.Visibility);
            Add(NotificationPosition.BottomNotice);
            Assert.AreEqual(Visibility.Collapsed, first.BtnReadAll.Visibility);

            var second = Add(NotificationPosition.CardStack);
            Assert.AreEqual(Visibility.Visible, first.BtnReadAll.Visibility);
            Assert.AreEqual(Visibility.Visible, ((NotificationCardWindow)second.Window).BtnReadAll.Visibility);

            windows.Close(second);
            windows.Restack(animated: false);
            Assert.AreEqual(Visibility.Collapsed, first.BtnReadAll.Visibility);
        }
        finally
        {
            windows.CloseEverything();
        }
    }
}
