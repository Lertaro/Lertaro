using Lertaro.App.Views.InlineSearchWindow.Helpers;

namespace Lertaro.App.Tests.Views.InlineSearchWindow.Helpers;

[TestClass]
public sealed class InlineSearchWindowPositionerTests
{
    [TestMethod]
    public void CalculateDesktopWidth_UsesTwentyPercentOfWorkingArea() => Assert.AreEqual(384, InlineSearchWindowPositioner.CalculateDesktopWidth(1920));

    // The docked card's width is no longer a fixed share of the window it docks to -- it is the user's percent
    // bounded by that window and its screen, and that arithmetic lives with the rest of the card's geometry in
    // InlineCardMetrics.ResolveDockedWidth, where InlineCardMetricsTests tests it. What is tested here is only
    // where a card of a GIVEN width is put, so every width below is an input, never a derived number.

    // The numbers below are a real WPS file dialog, measured off a live one: dialog 480..1440, file-name
    // box 783..1405, card 640 wide. Centering it put the card's left edge 143px left of the box.
    private static Core.Hook.ExplorerTracker.RECT Rect(int left, int right) =>
        new() { Left = left, Top = 272, Right = right, Bottom = 920 };

    [TestMethod]
    public void ADialogWithNothingToNameHangsOffItsOwnRightEdgeNotItsMiddle() =>
        // 1440 - 640 + 12. The dialog's own right edge is where its content pane's is, to within the pane's
        // border: measured on Rimage's "Add Folder" dialog the two are 1205 and 1204. Centering was not a weaker
        // answer, it was a DIFFERENT one, so every dialog left unmeasured sat across the middle of the
        // address bar and then snapped sideways whenever the measurement finally arrived.
        Assert.AreEqual(812, InlineSearchWindowPositioner.CalculatePhysLeft(
            false, Rect(480, 1440), null, null, 640, 12));

    [TestMethod]
    public void ADialogThatNamedItsFieldStillHangsOffThatField() =>
        // 1405 - 640 + 12: the +12 is the transparent XAML margin, so it is the card's *visible* right edge
        // that meets the field's, which is what the user reads as "under the box".
        Assert.AreEqual(777, InlineSearchWindowPositioner.CalculatePhysLeft(
            false, Rect(480, 1440), null, Rect(783, 1405), 640, 12));

    // The tests below use two real dialogs, measured off live windows with Lertaro's own probes at 96 DPI
    // (so physical px == DIP):
    //
    //   Firefox's "Save As" -- #32770, GetWindowRect 184,314..1055,931, DWM frame 191,314..1048,924, its file
    //                        list SHELLDLL_DefView at 352,438..1047,788.
    //   WPS's "Upload to Cloud" -- 187,310..1147,958, file list KcfdContentWidget at 396,394..1147,818.
    //
    // Card widths below are the ones those dialogs were measured with -- 571 for the Firefox dialog (857
    // wide), 640 for WPS -- and the placement does not care where a width came from, so they stay valid
    // inputs now that the width itself is the user's percent rather than a fixed share.
    private static Core.Hook.ExplorerTracker.RECT Box(int left, int top, int right, int bottom) =>
        new() { Left = left, Top = top, Right = right, Bottom = bottom };

    [TestMethod]
    public void ACardWithRoomBelowIsCenteredUnderTheWindowItHangsFrom()
    {
        var dock = Box(191, 314, 1048, 924);
        var fileList = Box(352, 438, 1047, 788);

        var left = InlineSearchWindowPositioner.CalculatePhysLeft(true, dock, fileList, null, 571, 12);
        var top = InlineSearchWindowPositioner.CalculatePhysTop(true, dock, fileList, 12);

        Assert.AreEqual(912, top, "its visible top edge meets the dialog's bottom edge");
        Assert.AreEqual(334, left);
        Assert.AreEqual((191 + 1048) / 2.0, left + 571 / 2.0, 0.5, "and the card is centered on the dialog");
    }

    [TestMethod]
    public void ADialogCardWithNoRoomBelowHangsOffItsFileListsTopRightCorner()
    {
        var dock = Box(191, 314, 1048, 924);
        var fileList = Box(352, 438, 1047, 788);

        var left = InlineSearchWindowPositioner.CalculatePhysLeft(false, dock, fileList, null, 571, 12);
        var top = InlineSearchWindowPositioner.CalculatePhysTop(false, dock, fileList, 12);

        // Visible right edge = 488 + 571 - 12 = 1047 and visible top = 426 + 12 = 438, i.e. the card's top
        // right corner on the list's, hanging down over it -- so it covers files, which scroll, rather than
        // the address bar and the navigation pane.
        Assert.AreEqual(488, left);
        Assert.AreEqual(426, top);
    }

    [TestMethod]
    public void TheSameTwoRulesComeOutOnAWpsDialog()
    {
        var dock = Box(187, 310, 1147, 958);
        var fileList = Box(396, 394, 1147, 818);

        Assert.AreEqual(347, InlineSearchWindowPositioner.CalculatePhysLeft(true, dock, fileList, null, 640, 12));
        Assert.AreEqual(946, InlineSearchWindowPositioner.CalculatePhysTop(true, dock, fileList, 12));
        // 519 + 640 - 12 = 1147: the dialog's own right edge, which is also where its list ends.
        Assert.AreEqual(519, InlineSearchWindowPositioner.CalculatePhysLeft(false, dock, fileList, null, 640, 12));
        Assert.AreEqual(382, InlineSearchWindowPositioner.CalculatePhysTop(false, dock, fileList, 12));
    }

    [TestMethod]
    public void APlainWindowCentersBelowAndKeepsItsRightEdgeDockOver()
    {
        // Its dock rect already IS its file list, so no adapter answer is involved in either placement, and
        // the same two rules apply to it as to any dialog -- which is what makes a card over Total Commander
        // and a card over a Save dialog behave alike.
        var dock = Box(0, 0, 1000, 800);

        Assert.AreEqual(250, InlineSearchWindowPositioner.CalculatePhysLeft(true, dock, null, null, 500, 12));
        Assert.AreEqual(788, InlineSearchWindowPositioner.CalculatePhysTop(true, dock, null, 12));
        Assert.AreEqual(512, InlineSearchWindowPositioner.CalculatePhysLeft(false, dock, null, null, 500, 12));
        Assert.AreEqual(-12, InlineSearchWindowPositioner.CalculatePhysTop(false, dock, null, 12));
    }

    // AutoCAD's "Save Drawing As", measured off a live one with the same probe at 96 DPI: dialog 148,51..974,528,
    // its shell file list (SysListView32 "FolderView") 285,115..695,433, and the file-name edit row
    // 365,466..851,480. Its adapter now answers the list, which is the whole difference between a card that
    // hangs inside the dialog below its caption and one that starts at the dialog's top edge -- the corner
    // where it sat across the Close button, the report this came from.
    [TestMethod]
    public void ACardOverTheAutoCADDialogStartsBelowItsCaption()
    {
        var dock = Box(148, 51, 974, 528);
        var fileList = Box(285, 115, 695, 433);
        var nameRow = Box(365, 466, 851, 480);

        var left = InlineSearchWindowPositioner.CalculatePhysLeft(false, dock, fileList, nameRow, 413, 12);
        var top = InlineSearchWindowPositioner.CalculatePhysTop(false, dock, fileList, 12);

        // 115 - 12: the visible top edge on the list's own top, 64px of caption left untouched.
        Assert.AreEqual(103, top);
        // 695 - 413 + 12: the visible right corner on the list's right, not on the dialog's.
        Assert.AreEqual(294, left);

        // Without the list, the field rung still keeps the card off the caption's right corner.
        Assert.AreEqual(450, InlineSearchWindowPositioner.CalculatePhysLeft(false, dock, null, nameRow, 413, 12));
    }

    [TestMethod]
    public void AnUnansweredDialogLosesNothingThatAPlainWindowHas()
    {
        // A dialog whose adapter cannot see a file list -- Bandizip, WinRAR -- or whose answer has
        // not landed yet now takes the same edge a file manager's window does, so the state is one rule away
        // from correct rather than in a different corner. 1440 - 640 + 12, with the card's visible right edge
        // on the dialog's own.
        var dock = Box(480, 272, 1440, 920);
        Assert.AreEqual(812, InlineSearchWindowPositioner.CalculatePhysLeft(false, dock, null, null, 640, 12));

        // Below, nothing changed: the card is still centered under the window it hangs from, and the top edge
        // is still the dialog's own when there is no list to name.
        Assert.AreEqual(640, InlineSearchWindowPositioner.CalculatePhysLeft(true, dock, null, null, 640, 12));
        Assert.AreEqual(908, InlineSearchWindowPositioner.CalculatePhysTop(true, dock, null, 12));
        Assert.AreEqual(260, InlineSearchWindowPositioner.CalculatePhysTop(false, dock, null, 12));
    }

    // Directory Opus's lister, measured off a live one at 96 DPI: DWM frame 635,213,1721,1101, its client
    // area starting at 244 (the system title bar is the band between), its two toolbar rows 244..283 and
    // 283..315, and its file display 348. Its adapter reports the whole frame and no file list, so before the
    // caption floor the card's top-right corner landed on 213,1721 -- across the lister's close button, the
    // report this rule came from.
    private static Core.Hook.ExplorerTracker.RECT OpusLister() => Box(635, 213, 1721, 1101);

    [TestMethod]
    public void ACardOverAWindowThatOnlyNamedItsFrameStartsAtTheClientArea()
    {
        Assert.AreEqual(213, InlineSearchWindowPositioner.CalculatePhysTop(false, OpusLister(), null, 0),
            "with no client area to ask about, the card hangs from the window's own top edge as it always did");
        Assert.AreEqual(244, InlineSearchWindowPositioner.CalculatePhysTop(false, OpusLister(), null, 0, 244),
            "with one, the title bar band is off limits");
        // The margin is the window's transparent border, paid back the same way at either edge: it is the
        // card's VISIBLE top that has to meet the client area, not its window position.
        Assert.AreEqual(232, InlineSearchWindowPositioner.CalculatePhysTop(false, OpusLister(), null, 12, 244));
    }

    [TestMethod]
    public void TheCaptionFloorNeverMovesAnAnchorThatIsAlreadyBelowIt()
    {
        // A dialog's file list, or a file manager's pane, is inside the client area by definition, so the
        // floor has nothing to say about it: the measured Opus file display starts at 348, its container 315.
        Assert.AreEqual(348, InlineSearchWindowPositioner.CalculatePhysTop(
            false, OpusLister(), Box(995, 348, 1353, 1044), 0, 244));
        Assert.AreEqual(315, InlineSearchWindowPositioner.CalculatePhysTop(
            false, OpusLister(), Box(994, 315, 1357, 1073), 0, 244));
    }

    [TestMethod]
    public void TheCaptionFloorDoesNotReachACardThatHangsBelowTheWindow() =>
        // Below the window there is no title bar to cover, and the floor is only about the band above the
        // client area of the window being covered. Reaching it here would lift the card off the edge it hangs
        // from -- and 1101 is the lister's own bottom edge, measured with nothing below it to change.
        Assert.AreEqual(1101, InlineSearchWindowPositioner.CalculatePhysTop(true, OpusLister(), null, 0, 244));

    [TestMethod]
    public void ShouldHangBelow_RespectsPlacementModeAndPreservesCustomAnchorAndDesktop()
    {
        Assert.IsTrue(InlineSearchWindowPositioner.ShouldHangBelow(
            hasValidRect: true, dockTopRight: null, isDesktop: false,
            Core.InlineSearchPlacementModes.BelowFirst, spaceBelowDip: 400, fullCardHeightDip: 300));

        Assert.IsFalse(InlineSearchWindowPositioner.ShouldHangBelow(
            hasValidRect: true, dockTopRight: null, isDesktop: false,
            Core.InlineSearchPlacementModes.BelowFirst, spaceBelowDip: 120, fullCardHeightDip: 300));

        Assert.IsFalse(InlineSearchWindowPositioner.ShouldHangBelow(
            hasValidRect: true, dockTopRight: null, isDesktop: false,
            Core.InlineSearchPlacementModes.AlwaysTopRight, spaceBelowDip: 600, fullCardHeightDip: 300));

        Assert.IsFalse(InlineSearchWindowPositioner.ShouldHangBelow(
            hasValidRect: true, dockTopRight: new System.Drawing.Point(900, 100), isDesktop: false,
            Core.InlineSearchPlacementModes.BelowFirst, spaceBelowDip: 600, fullCardHeightDip: 300));

        Assert.IsFalse(InlineSearchWindowPositioner.ShouldHangBelow(
            hasValidRect: true, dockTopRight: null, isDesktop: true,
            Core.InlineSearchPlacementModes.BelowFirst, spaceBelowDip: 600, fullCardHeightDip: 300));
    }
}
