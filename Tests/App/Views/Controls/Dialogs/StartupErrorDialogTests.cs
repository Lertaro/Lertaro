using System.Globalization;
using Lertaro.App.Views.Controls.Dialogs;
using Forms = System.Windows.Forms;

namespace Lertaro.App.Tests.Views.Controls.Dialogs;

[TestClass]
public sealed class StartupErrorDialogTests
{
    [StaTestMethod]
    [DataRow("en-US", "Copy error details")]
    [DataRow("zh-CN", "复制错误信息")]
    [DataRow("zh-HK", "複製錯誤資訊")]
    [DataRow("zh-TW", "複製錯誤資訊")]
    [DataRow("ja-JP", "エラー情報をコピー")]
    [DataRow("ko-KR", "오류 정보 복사")]
    [DataRow("es-ES", "Copiar detalles del error")]
    [DataRow("fr-FR", "Copy error details")]
    public void Constructor_BeforeAppInitialization_ShowsLocalizedCopyAndOriginalError(string culture, string expectedCopyText)
    {
        var previousCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
            using var dialog = new StartupErrorDialog("settings unavailable\r\noriginal failure");
            var copy = Assert.IsInstanceOfType<Forms.Button>(dialog.Controls.Find("CopyError", true).Single());

            Assert.AreEqual(expectedCopyText, copy.Text);
            Assert.AreEqual(expectedCopyText, copy.AccessibleName);
            Assert.AreEqual(Forms.DockStyle.Left, copy.Dock);
            Assert.AreEqual(Forms.DockStyle.Bottom, copy.Parent!.Dock);
            Assert.AreEqual("settings unavailable\r\noriginal failure", dialog.Controls.OfType<Forms.TextBox>().Single().Text);
            Assert.AreEqual(Forms.DialogResult.OK, Assert.IsInstanceOfType<Forms.Button>(dialog.AcceptButton).DialogResult);
        }
        finally { CultureInfo.CurrentUICulture = previousCulture; }
    }
}
