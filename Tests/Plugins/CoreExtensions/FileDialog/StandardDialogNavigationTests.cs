using System.Runtime.InteropServices;
using Lertaro.Plugins.CoreExtensions.FileDialog;

namespace Lertaro.Plugins.CoreExtensions.Tests.FileDialog;

[TestClass]
public sealed class StandardDialogNavigationTests
{
    [TestMethod]
    public void CloseAddressList_OnlyDismissesTheComboOwningTheAddressEdit()
    {
        using var dialog = FakeCommonDialog.WithFolderEdit();
        dialog.SetText("4545");
        var combo = dialog.AddAddressCombo();
        var address = StandardFileDialogAdapter.FindDescendantByClass(combo, "Edit");
        Assert.AreNotEqual(0, address);
        SendMessageW(combo, 0x014F, 1, 0); // CB_SHOWDROPDOWN
        Assert.AreNotEqual(0, SendMessageW(combo, 0x0157, 0, 0)); // CB_GETDROPPEDSTATE

        Assert.IsTrue(StandardDialogNavigation.CloseAddressList(combo, dialog.Edit));
        Assert.AreNotEqual(0, SendMessageW(combo, 0x0157, 0, 0));
        Assert.IsTrue(StandardDialogNavigation.CloseAddressList(combo, address));
        Assert.AreEqual(0, SendMessageW(combo, 0x0157, 0, 0));
        Assert.IsTrue(StandardDialogNavigation.CloseAddressList(combo, address));
        Assert.AreEqual("4545", DialogEditVerifier.ReadText(dialog.Edit));
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern nint SendMessageW(nint hwnd, uint msg, nint wp, nint lp);
}
