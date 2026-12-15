using System.Runtime.InteropServices;
using Lertaro.Core.Hook;

namespace Lertaro.Core.Tests.Hook;

// The inline card is owned through GWL_HWNDPARENT, which GetParent only reports for child or WS_POPUP
// windows. These real windows pin the fallback to GW_OWNER so a card in front still counts as its dialog.
[TestClass]
public sealed class ExplorerWindowRelationshipHelperTests
{
    private const int WS_POPUP = unchecked((int)0x80000000);
    private const int WS_CHILD = 0x40000000;

    [TestMethod]
    public void OwnedTopLevelWindowWithoutPopupStyle_StillCountsAsOwned()
    {
        var dialog = CreateWindow("STATIC", IntPtr.Zero, WS_POPUP);
        var card = CreateWindow("STATIC", dialog, 0);
        var child = CreateWindow("STATIC", card, WS_CHILD);
        var unrelated = CreateWindow("STATIC", IntPtr.Zero, WS_POPUP);
        try
        {
            Assert.AreNotEqual(IntPtr.Zero, card);
            Assert.AreNotEqual(IntPtr.Zero, child);
            CollectionAssert.AreEqual(new[] { child, card, dialog },
                ExplorerWindowRelationshipHelper.SelfAndAncestors(child).ToArray());
            Assert.IsTrue(ExplorerWindowRelationshipHelper.IsDescendantOrOwned(dialog, dialog));
            Assert.IsTrue(ExplorerWindowRelationshipHelper.IsDescendantOrOwned(dialog, card));
            Assert.IsTrue(ExplorerWindowRelationshipHelper.IsDescendantOrOwned(dialog, child));
            Assert.IsFalse(ExplorerWindowRelationshipHelper.IsDescendantOrOwned(dialog, unrelated));
            Assert.IsFalse(ExplorerWindowRelationshipHelper.IsDescendantOrOwned(dialog, IntPtr.Zero));
        }
        finally
        {
            if (unrelated != IntPtr.Zero) DestroyWindow(unrelated);
            if (child != IntPtr.Zero) DestroyWindow(child);
            if (card != IntPtr.Zero) DestroyWindow(card);
            DestroyWindow(dialog);
        }
    }

    [TestMethod]
    public void PopupOwnedWindow_IsStillOwned()
    {
        var dialog = CreateWindow("STATIC", IntPtr.Zero, WS_POPUP);
        var card = CreateWindow("STATIC", dialog, WS_POPUP);
        try
        {
            Assert.IsTrue(ExplorerWindowRelationshipHelper.IsDescendantOrOwned(dialog, card));
        }
        finally
        {
            DestroyWindow(card);
            DestroyWindow(dialog);
        }
    }

    private static IntPtr CreateWindow(string className, IntPtr owner, int style) =>
        CreateWindowEx(0, className, null, style, 0, 0, 8, 8, owner, IntPtr.Zero, GetModuleHandle(null), IntPtr.Zero);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateWindowEx(int exStyle, string className, string? title, int style,
        int x, int y, int width, int height, IntPtr owner, IntPtr menu, IntPtr instance, IntPtr param);

    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(IntPtr hwnd);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string? moduleName);
}
