using System.Windows;
using System.Windows.Controls;
using Lertaro.App.Views.Controls.Dialogs;

namespace Lertaro.App.Tests.Views.Controls.Dialogs;

[TestClass]
[DoNotParallelize]
public sealed class CustomMessageBoxWindowTests
{
    [StaTestMethod]
    [DataRow(MessageBoxImage.Error, Visibility.Visible)]
    [DataRow(MessageBoxImage.Warning, Visibility.Visible)]
    [DataRow(MessageBoxImage.Information, Visibility.Collapsed)]
    [DataRow(MessageBoxImage.Question, Visibility.Collapsed)]
    [DataRow(MessageBoxImage.None, Visibility.Collapsed)]
    public void CopyButton_ErrorAndWarningDialogs_ProvideLeftAlignedCopy(MessageBoxImage icon, Visibility expected)
    {
        var dialog = new CustomMessageBoxWindow("failure details", "test", MessageBoxButton.OK, icon);
        try
        {
            var copy = Assert.IsInstanceOfType<Button>(dialog.FindName("BtnCopyError"));
            Assert.AreEqual(expected, copy.Visibility);
            Assert.AreEqual(HorizontalAlignment.Left, copy.HorizontalAlignment);
            Assert.AreEqual(MessageBoxResult.None, dialog.Result);
        }
        finally { dialog.Close(); }
    }
}
