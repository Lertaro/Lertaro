using System.Windows;
using Lertaro.App.Services;
using Lertaro.App.ViewModels.Search;
using Lertaro.Core;

namespace Lertaro.App.Tests.ViewModels.Search;

[TestClass]
[DoNotParallelize]
public sealed class QuickSearchLaunchPanelHeightCalculatorTests
{
    [TestMethod]
    public void Calculate_UsesTallestSourceAndCapsAtMaximumHeight()
    {
        var sources = new[]
        {
            new LaunchPanelSourceViewModel("small", "Small", Enumerable.Repeat(new AppSearchResult(), 1)),
            new LaunchPanelSourceViewModel("large", "Large", Enumerable.Repeat(new AppSearchResult(), 11))
        };

        var height = QuickSearchLaunchPanelHeightCalculator.Calculate(sources, 5, 522);

        Assert.AreEqual(368, height);
    }

    [TestMethod]
    public void Calculate_CapsTallestSourceAtMaximumHeight()
    {
        var source = new LaunchPanelSourceViewModel("large", "Large", Enumerable.Repeat(new AppSearchResult(), 100));

        var height = QuickSearchLaunchPanelHeightCalculator.Calculate(new[] { source }, 5, 522);

        Assert.AreEqual(522, height);
    }

    [TestMethod]
    public void CalculateItemScale_FitsWholeRowsInsideMaximumHeight()
    {
        var source = new LaunchPanelSourceViewModel("large", "Large", Enumerable.Repeat(new AppSearchResult(), 100));

        var scale = QuickSearchLaunchPanelHeightCalculator.CalculateItemScale(new[] { source }, 5, 522);

        Assert.AreEqual(506d / (5 * 104), scale, 0.0001);
    }

    [TestMethod]
    public void Calculate_DoesNotReserveTabHeightForOneSource()
    {
        var source = new LaunchPanelSourceViewModel("single", "Single", Enumerable.Repeat(new AppSearchResult(), 1));

        var height = QuickSearchLaunchPanelHeightCalculator.Calculate(new[] { source }, 5, 522);

        Assert.AreEqual(120, height);
    }

    [TestMethod]
    public void Calculate_FollowsTheLargeTextTier()
    {
        var sources = new[]
        {
            new LaunchPanelSourceViewModel("small", "Small", Enumerable.Repeat(new AppSearchResult(), 1)),
            new LaunchPanelSourceViewModel("large", "Large", Enumerable.Repeat(new AppSearchResult(), 11))
        };

        try
        {
            AppTypography.ApplyFontSize(new ResourceDictionary(), UiFontSizeModes.Large);

            // 3 rows * 120 (scaled 104) + 16 padding + scaled 38 tabs + 2 margin.
            Assert.AreEqual(422, QuickSearchLaunchPanelHeightCalculator.Calculate(sources, 5, 522));

            var tall = new[] { new LaunchPanelSourceViewModel("large", "Large", Enumerable.Repeat(new AppSearchResult(), 100)) };
            // One source has no tab strip: 522 - 16 = 506 usable, 5 whole rows of 120 -> 506 / 600.
            Assert.AreEqual(506d / (5 * 120), QuickSearchLaunchPanelHeightCalculator.CalculateItemScale(tall, 5, 522), 0.0001);
        }
        finally
        {
            AppTypography.ApplyFontSize(new ResourceDictionary(), UiFontSizeModes.Normal);
        }
    }
}
