namespace Lertaro.App.ViewModels.Search;

internal static class QuickSearchLaunchPanelHeightCalculator
{
    // The item slot includes the launch card's 2-DIP margin plus the selection overlay's 2-DIP
    // margin and padding on both vertical sides. The old estimate counted only the card margin,
    // making the calculated panel height smaller than the rendered UniformGrid rows and showing a
    // scrollbar even when all items technically fit.
    private const double BaseLaunchItemSlotHeight = 104;
    // Keep a small bottom buffer for the ListView's content presenter so an exactly fitting last row
    // does not become a fractional overflow and reveal the overlay scrollbar.
    private const double ItemsVerticalPadding = 16;
    private const double BaseSourceTabsHeight = 38;
    private const double SourceTabsBottomMargin = 2;

    // The card and tab strip grow with the UI text-size tier, so the panel's height estimate and its
    // whole-row scale follow the same scaled metrics as the XAML that renders them.
    private static double LaunchItemSlotHeight => Services.AppTypography.ScaleDimension(BaseLaunchItemSlotHeight);
    private static double SourceTabsHeight => Services.AppTypography.ScaleDimension(BaseSourceTabsHeight);

    public static double Calculate(IReadOnlyCollection<LaunchPanelSourceViewModel> sources, int columns,
        double maximumHeight)
    {
        if (sources.Count == 0 || columns <= 0 || maximumHeight <= 0) return 0;

        var maximumItemCount = sources.Max(source => source.Items.Count);
        var rows = Math.Max(1, (maximumItemCount + columns - 1) / columns);
        var itemsHeight = rows * LaunchItemSlotHeight + ItemsVerticalPadding;
        var tabsHeight = sources.Count > 1 ? SourceTabsHeight + SourceTabsBottomMargin : 0;
        return Math.Min(maximumHeight, itemsHeight + tabsHeight);
    }

    public static double CalculateItemScale(IReadOnlyCollection<LaunchPanelSourceViewModel> sources, int columns,
        double maximumHeight)
    {
        if (sources.Count == 0 || columns <= 0 || maximumHeight <= 0)
            return 1;

        var maximumItemCount = sources.Max(source => source.Items.Count);
        var rows = Math.Max(1, (maximumItemCount + columns - 1) / columns);
        var itemsHeight = rows * LaunchItemSlotHeight + ItemsVerticalPadding;
        var tabsHeight = sources.Count > 1 ? SourceTabsHeight + SourceTabsBottomMargin : 0;
        if (itemsHeight + tabsHeight <= maximumHeight)
            return 1;

        // When the panel reaches its maximum height, shrink each item so the viewport contains whole
        // rows while still using all available space. The outer panel height remains unchanged.
        var availableItemsHeight = maximumHeight - tabsHeight - ItemsVerticalPadding;
        var visibleRows = Math.Max(1, (int)Math.Ceiling(availableItemsHeight / LaunchItemSlotHeight));
        return Math.Max(0.1, availableItemsHeight / (visibleRows * LaunchItemSlotHeight));
    }
}
