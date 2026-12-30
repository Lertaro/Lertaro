using System.Windows;
using System.Windows.Controls;
using Lertaro.App.Helpers.Visuals;
using Lertaro.App.Services;
using Lertaro.App.ViewModels.SpaceAnalyzer;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using Colors = System.Windows.Media.Colors;
using SolidColorBrush = System.Windows.Media.SolidColorBrush;
using Application = System.Windows.Application;
using Cursors = System.Windows.Input.Cursors;

namespace Lertaro.App.Views.SpaceAnalyzer;

internal static class SpaceTreemapPresenter
{
    // ponytail: group everything beyond 240 blocks into one proportional "Other" tile. More visual
    // elements stop being readable anyway; a zoomable virtual canvas is the upgrade path if needed.
    private const int MaximumTiles = 240;

    public static void Render(Canvas canvas, IReadOnlyList<SpaceDisplayItem> items,
        SpaceDisplayItem? selected, Action<SpaceDisplayItem> select, Action<SpaceDisplayItem> open,
        Action<SpaceDisplayItem> showActions)
    {
        canvas.Children.Clear();
        if (canvas.ActualWidth <= 1 || canvas.ActualHeight <= 1)
            return;

        var positive = items.Where(item => item.Size > 0).ToList();
        var tiles = positive.Take(MaximumTiles).Select(item => new Tile(item, item.Name, item.Size, item.Entry.IsPartial)).ToList();
        if (positive.Count > MaximumTiles)
        {
            var otherSize = positive.Skip(MaximumTiles).Aggregate(0L, static (sum, item) => SaturatingAdd(sum, item.Size));
            tiles.Add(new Tile(null, TranslationManager.Instance["Space_Other"], otherSize,
                positive.Skip(MaximumTiles).Any(item => item.Entry.IsPartial)));
        }

        var largestSize = tiles.Count == 0 ? 0 : tiles.Max(tile => tile.Size);
        var boxes = TreemapLayout.Calculate(tiles.Select(tile => (double)tile.Size).ToList(), canvas.ActualWidth, canvas.ActualHeight);
        for (var index = 0; index < boxes.Count; index++)
        {
            var box = boxes[index];
            var tile = tiles[box.Index];
            canvas.Children.Add(CreateTile(tile, box, largestSize, selected, select, open, showActions));
        }
    }

    private static Border CreateTile(Tile tile, TreemapRect box, long largestSize,
        SpaceDisplayItem? selected, Action<SpaceDisplayItem> select, Action<SpaceDisplayItem> open,
        Action<SpaceDisplayItem> showActions)
    {
        const double gap = 2;
        var color = TileColor(tile.Size, largestSize);
        var isDirectory = tile.Item?.IsDirectory == true;
        var isSelected = tile.Item != null && selected != null &&
            string.Equals(tile.Item.Path, selected.Path, StringComparison.OrdinalIgnoreCase);
        var typeBrush = isDirectory
            ? DirectoryOutlineBrush()
            : Application.Current.TryFindResource("FileIconColor") as Brush ?? ContrastBrush(color);
        var label = CreateLabel(tile, box.Width, box.Height, color);
        var content = new Border
        {
            Background = new SolidColorBrush(color),
            BorderBrush = typeBrush,
            BorderThickness = new Thickness(isDirectory ? 2 : 1),
            CornerRadius = new CornerRadius(isDirectory ? 8 : 3),
            Child = label
        };
        var border = new Border
        {
            Width = Math.Max(0, box.Width - gap),
            Height = Math.Max(0, box.Height - gap),
            CornerRadius = new CornerRadius(isDirectory ? 11 : 6),
            BorderBrush = isSelected ? ThemeOutlineBrush(0.76) : Brushes.Transparent,
            BorderThickness = new Thickness(3),
            Padding = new Thickness(1),
            Cursor = tile.Item == null ? Cursors.Arrow : Cursors.Hand,
            Child = content
        };
        TrimmedTextToolTip.SetText(border, $"{tile.Name}{Environment.NewLine}{SpaceSizeFormatter.Format(tile.Size, tile.IsPartial)}");
        Canvas.SetLeft(border, box.X + gap / 2);
        Canvas.SetTop(border, box.Y + gap / 2);

        if (tile.Item != null)
        {
            var opening = false;
            border.MouseLeftButtonUp += (_, e) =>
            {
                if (!opening)
                    select(tile.Item);
                opening = false;
                e.Handled = true;
            };
            border.MouseLeftButtonDown += (_, e) =>
            {
                if (e.ClickCount == 2)
                {
                    opening = true;
                    open(tile.Item);
                    e.Handled = true;
                }
            };
            border.MouseRightButtonUp += (_, e) =>
            {
                select(tile.Item);
                showActions(tile.Item);
                e.Handled = true;
            };
            border.MouseDown += (_, e) =>
            {
                if (e.ChangedButton != System.Windows.Input.MouseButton.Middle)
                    return;
                select(tile.Item);
                SpaceAnalyzerMiddleClick.Locate(tile.Item);
                e.Handled = true;
            };
        }
        return border;
    }

    private static UIElement? CreateLabel(Tile tile, double width, double height, Color color)
    {
        if (width < 58 || height < 32)
            return null;
        var panel = new StackPanel { Margin = new Thickness(9, 7, 7, 5) };
        var name = new TextBlock
        {
            Text = tile.Name,
            FontSize = width > 150 && height > 70
                ? AppTypography.ResolveFontSize("FontSizeBody", 13)
                : AppTypography.ResolveFontSize("FontSizeCaption", 11),
            FontWeight = FontWeights.SemiBold,
            Foreground = ContrastBrush(color),
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        panel.Children.Add(name);
        panel.Children.Add(new TextBlock
        {
            Text = SpaceSizeFormatter.Format(tile.Size, tile.IsPartial),
            FontSize = AppTypography.ResolveFontSize("FontSizeCaptionSmall", 10),
            // Blend the secondary tone into an opaque brush instead of dimming with Opacity: any
            // element opacity below 1 takes its text out of ClearType and back to gray antialiasing.
            Foreground = new SolidColorBrush(Blend(color, IsLight(color) ? Colors.Black : Colors.White, 0.82)),
            Margin = new Thickness(0, 3, 0, 0),
            TextTrimming = TextTrimming.CharacterEllipsis,
            Visibility = width >= 92 && height >= 54 ? Visibility.Visible : Visibility.Collapsed
        });
        return panel;
    }

    private static Color TileColor(long size, long largestSize)
    {
        var accent = (Application.Current.TryFindResource("AccentBlue") as SolidColorBrush)?.Color ?? Colors.DodgerBlue;
        var background = (Application.Current.TryFindResource("ContentBg") as SolidColorBrush)?.Color ?? Colors.White;
        return Blend(background, accent, CalculateAccentAmount(size, largestSize));
    }

    private static Brush DirectoryOutlineBrush() => ThemeOutlineBrush(0.42);

    private static Brush ThemeOutlineBrush(double contrastAmount)
    {
        var accent = (Application.Current.TryFindResource("AccentColor") as SolidColorBrush)?.Color ?? Colors.DodgerBlue;
        var background = (Application.Current.TryFindResource("ContentBg") as SolidColorBrush)?.Color ?? Colors.White;
        var contrast = IsLight(background) ? Colors.Black : Colors.White;
        return new SolidColorBrush(Blend(accent, contrast, contrastAmount));
    }

    // Normalize each visible item's share against the largest visible share. The square root keeps
    // small items distinguishable while the restrained range keeps light themes from becoming a
    // wall of saturated accent color.
    internal static double CalculateAccentAmount(long size, long largestSize)
    {
        const double minimum = 0.12;
        const double range = 0.32;
        var ratio = largestSize > 0 ? Math.Clamp((double)size / largestSize, 0, 1) : 0;
        return minimum + Math.Sqrt(ratio) * range;
    }

    private static Color Blend(Color from, Color to, double amount) => Color.FromRgb(
        (byte)(from.R + (to.R - from.R) * amount),
        (byte)(from.G + (to.G - from.G) * amount),
        (byte)(from.B + (to.B - from.B) * amount));

    private static Brush ContrastBrush(Color color)
        => new SolidColorBrush(IsLight(color) ? Colors.Black : Colors.White);

    private static bool IsLight(Color color) => (color.R * 299 + color.G * 587 + color.B * 114) / 1000 >= 150;

    private static long SaturatingAdd(long left, long right) => left > long.MaxValue - right ? long.MaxValue : left + right;

    private sealed record Tile(SpaceDisplayItem? Item, string Name, long Size, bool IsPartial);
}
