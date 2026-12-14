using System.Windows;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using Image = System.Windows.Controls.Image;

namespace Lertaro.App.Services.Theme;

/// <summary>
/// Shares the theme-tinted brand mark between native window icons and in-app images.
/// </summary>
public static class ThemedWindowIconHelper
{
    internal const string WindowIconKey = "LertaroWindowIcon";
    private static readonly List<WeakReference<Image>> BrandMarks = [];
    private static readonly object Gate = new();

    public static void Apply(Window window) => window.SetResourceReference(Window.IconProperty, WindowIconKey);

    // WPF shrinks a vector to generate the native icons but won't enlarge it. A 32 DIP
    // drawing otherwise occupies just 32 pixels of the 48-pixel large icon at 150% DPI.
    internal static DrawingImage CreateWindowIcon(ImageSource source)
    {
        var icon = new DrawingImage(new ImageDrawing(source, new Rect(0, 0, 256, 256)));
        icon.Freeze();
        return icon;
    }

    public static void Apply(Image image)
    {
        image.Source = BrandLogo.Create();
        lock (Gate) BrandMarks.Add(new WeakReference<Image>(image));
    }

    /// <summary>Re-paints every brand image handed out so far, because a frozen vector mark is a
    /// snapshot of the accent it was built under. Wired to ThemeChanged during app startup.</summary>
    public static void RepaintBrandMarks()
    {
        var source = BrandLogo.Create();
        if (System.Windows.Application.Current is { } app)
            app.Resources[WindowIconKey] = CreateWindowIcon(source);

        var live = new List<Image>();
        lock (Gate)
        {
            BrandMarks.RemoveAll(weak => !weak.TryGetTarget(out _));
            foreach (var weak in BrandMarks)
                if (weak.TryGetTarget(out var image)) live.Add(image);
        }
        foreach (var image in live)
        {
            if (image.CheckAccess()) image.Source = source;
            else image.Dispatcher.BeginInvoke(() => image.Source = source);
        }
    }

    // Search logos follow their own dynamic brush, including warnings across theme changes.
    public static readonly DependencyProperty IconBrushProperty = DependencyProperty.RegisterAttached(
        "IconBrush", typeof(Brush), typeof(ThemedWindowIconHelper),
        new PropertyMetadata(null, (sender, e) =>
        {
            if (sender is Image image) image.Source = BrandLogo.Create(BrandLogo.ResolveAccent(e.NewValue));
        }));

    public static Brush? GetIconBrush(Image image) => (Brush?)image.GetValue(IconBrushProperty);
    public static void SetIconBrush(Image image, Brush? value) => image.SetValue(IconBrushProperty, value);
}
