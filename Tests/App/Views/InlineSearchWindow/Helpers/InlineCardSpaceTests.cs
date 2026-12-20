using System.Drawing;
using Lertaro.App.Views.InlineSearchWindow.Helpers;

namespace Lertaro.App.Tests.Views.InlineSearchWindow.Helpers;

[TestClass]
public sealed class InlineCardSpaceTests
{
    [TestMethod]
    public void DesktopAnchor_CentersTheExpandedCardAndKeepsTheTopFixedAsResultsGrow()
    {
        var work = new Rectangle(-1920, 40, 1920, 1040);
        var anchor = InlineCardSpace.DesktopAnchor(work, 384, 540);
        Assert.AreEqual((-1152d, 290d), anchor);
        foreach (var height in new[] { 60, 240, 540 })
            Assert.AreEqual(anchor, InlineCardSpace.DesktopAnchor(work, 384, 540, height));
        Assert.AreEqual((-1152d, 380d), InlineCardSpace.DesktopAnchor(work, 384, 360, 60));
    }

    [TestMethod]
    public void DesktopAnchor_KeepsTheCardInTheWorkAreaWhenSpaceIsTight()
    {
        var work = new Rectangle(1920, -600, 1200, 560);
        Assert.AreEqual((2400d, -572d), InlineCardSpace.DesktopAnchor(work, 240, 720, 400));
        Assert.AreEqual((2400d, -590d), InlineCardSpace.DesktopAnchor(work, 240, 720, 550));
        Assert.AreEqual((2400d, -600d), InlineCardSpace.DesktopAnchor(work, 240, 720, 600));
    }
}
