using System.Drawing;
using Lertaro.App.Views.InlineSearchWindow.Helpers;

namespace Lertaro.App.Tests.Views.InlineSearchWindow.Helpers;

[TestClass]
public sealed class InlineCardSpaceTests
{
    [TestMethod]
    public void DesktopAnchor_CentersTheSearchBoxAsResultsGrowOnAnOffsetMonitor()
    {
        var work = new Rectangle(-1920, 40, 1920, 1040);
        var anchor = InlineCardSpace.DesktopAnchor(work, 384, 60);
        Assert.AreEqual((-1152d, 530d), anchor);
        Assert.AreEqual(anchor, InlineCardSpace.DesktopAnchor(work, 384, 60, 540));
        Assert.AreEqual(550d, work.Bottom - anchor.Top);
    }

    [TestMethod]
    public void DesktopAnchor_KeepsTheCardInTheWorkAreaWhenSpaceIsTight()
    {
        var work = new Rectangle(1920, -600, 1200, 560);
        Assert.AreEqual((2400d, -440d), InlineCardSpace.DesktopAnchor(work, 240, 50, 400));
        Assert.AreEqual((2400d, -600d), InlineCardSpace.DesktopAnchor(work, 240, 50, 600));
    }
}
