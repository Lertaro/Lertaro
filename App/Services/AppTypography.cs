using System.Globalization;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Markup;
using Lertaro.Core;
using FontFamily = System.Windows.Media.FontFamily;
using Control = System.Windows.Controls.Control;
using ContextMenu = System.Windows.Controls.ContextMenu;
using ToolTip = System.Windows.Controls.ToolTip;

namespace Lertaro.App.Services;

internal static class AppTypography
{
    internal const string UiFontKey = "AppUiFontFamily";
    internal const string MonospaceFontKey = "AppMonospaceFontFamily";
    internal const string IconFontKey = "AppIconFontFamily";
    internal const string LanguageKey = "AppUiLanguage";
    internal const string UiFontWeightKey = "AppUiFontWeight";
    internal const string DefaultFontSizeKey = "AppDefaultFontSize";
    internal const string FontSizeTokenPrefix = "FontSize";
    internal const double LargeFontSizeScale = 1.15;

    private static readonly Lazy<Dictionary<string, double>> DefaultFontSizes = new(LoadDefaultFontSizes);

    // Fixed control dimensions that grow with the text tier so larger labels are not clipped and rows
    // do not read as cramped. Written into the same root dictionary as the typography tokens; styles and
    // XAML reference them via {DynamicResource ...}. Values are the Normal (design) sizes.
    internal static readonly (string Key, double Base)[] ControlMetrics =
    [
        ("AppControlHeight", 32),
        ("AppControlHeightSmall", 30),
        ("AppControlMinWidth", 92),
        ("AppInputHeight", 30),
        ("AppFieldHeight", 34),
        ("AppComboBoxItemHeight", 32),
        ("AppComboBoxPopupMaxHeight", 180),
        ("AppCompactControlHeight", 28),
        ("AppSmallControlHeight", 26),
        ("AppMenuRowHeight", UiMetrics.BaseListItemHeight * 0.8),
        ("AppMenuSectionHeaderHeight", UiMetrics.MinSectionHeaderHeight),
        ("AppListItemHeight", UiMetrics.BaseListItemHeight),
        ("AppSearchResultItemHeight", UiMetrics.BaseSearchResultItemHeight),
        ("AppSectionHeaderHeight", UiMetrics.BaseSearchSectionHeaderHeight),
        ("AppInlineRowHeight", UiMetrics.BaseInlineRowHeight),
        ("AppInlineContentHeight", UiMetrics.BaseInlineContentHeight),
        ("AppDialogButtonWidth", 80),
        ("AppNotificationCardWidth", 360),
        ("AppNotificationCardMaxHeight", 260),
        ("AppNotificationNoticeHeight", 36),
        ("AppLaunchCardHeight", 92),
        ("AppLaunchCardNameWidth", 94),
        ("AppLaunchTabStripHeight", 38),
        ("AppFontChoiceRowHeight", 46),
        ("AppFontPreviewHeight", 92),
        ("AppTitleBarButtonSize", 24),
    ];

    // RowDefinition.Height takes a GridLength, and a DynamicResource does not run type converters, so
    // window/dialog title bars and footers get their own GridLength resources rather than reusing the
    // double-valued control metrics above.
    internal static readonly (string Key, double Base)[] RowMetrics =
    [
        ("AppTitleBarRowHeight", 44),
        ("AppWindowTitleBarRowHeight", 40),
        ("AppWindowFooterRowHeight", 54),
        ("AppDialogTitleBarRowHeight", 38),
        ("AppDialogFooterRowHeight", 52),
        ("AppNotificationTitleRowHeight", 28),
    ];

    // WPF's built-in composite selects Windows fonts by script AND Language, including regional
    // CJK glyphs. Keep that maintained fallback table instead of ordering CJK families ourselves.
    internal const string UiFontFallback = "Segoe UI, Global User Interface";
    internal static FontFamily UiFont { get; } = new(UiFontFallback);
    internal static FontFamily MonospaceFont { get; } = new("Consolas, Global User Interface");
    // Prefer Windows 11 icons; WPF falls back to the Windows 10 font when unavailable.
    internal static FontFamily IconFont { get; } = new("Segoe Fluent Icons, Segoe MDL2 Assets");
    private static bool _registered;

    // WPF registers its pack: URI scheme when the Application type is first touched, and unit tests
    // exercise typography without creating one. Loading the token dictionary below needs it registered.
    static AppTypography() => _ = System.Windows.Application.ResourceAssembly;

    /// <summary>Current UI text-size multiplier: 1 for Normal, <see cref="LargeFontSizeScale"/> for Large.</summary>
    internal static double FontSizeScale { get; private set; } = 1.0;

    /// <summary>Raised after <see cref="FontSizeScale"/> changes so code-computed sizes can refresh live.</summary>
    internal static event Action? FontSizeScaleChanged;

    internal static void Initialize(ResourceDictionary resources, string? culture, IEnumerable<string?>? uiFontFamilies = null, string? uiFontSize = null)
    {
        ApplyUiFont(resources, uiFontFamilies);
        ApplyFontSize(resources, uiFontSize);
        resources[MonospaceFontKey] = MonospaceFont;
        resources[IconFontKey] = IconFont;
        UpdateLanguage(resources, culture);
        if (_registered) return;
        _registered = true;

        // Popups have their own visual roots; covering Window alone misses menus/tooltips and
        // plugin-created popups. A root resource reference also updates already-open windows.
        foreach (var type in new[] { typeof(Window), typeof(Popup), typeof(ContextMenu), typeof(ToolTip) })
            EventManager.RegisterClassHandler(type, FrameworkElement.LoadedEvent,
                new RoutedEventHandler(OnRootLoaded));

        // The dotted focus rectangle is not this app's visual language: every surface it styles already
        // nulls FocusVisualStyle by hand (list rows, text boxes, the search window's buttons, the sidebar,
        // the menus), so the rectangles that survive are on controls nobody wrote a style for rather than
        // on a cue anyone chose. Asked for once on every Control, because a per-type implicit style cannot
        // do this job: a control carrying an explicit keyed style ignores the implicit style entirely and
        // still takes the theme's rectangle for whatever property that style leaves alone.
        // What this gives up is real, and chosen: keyboard focus stops being visible on plain controls.
        // One RegisterClassHandler is all that has to go to bring the indication back.
        EventManager.RegisterClassHandler(typeof(Control), FrameworkElement.LoadedEvent,
            new RoutedEventHandler(OnControlLoaded));
    }

    // Custom families are tried in the user's order; WPF's per-glyph fallback moves to the next name
    // when one cannot draw a character, so the built-in pair stays at the end as the final safety net.
    internal static FontFamily BuildUiFont(IEnumerable<string?>? uiFontFamilies)
    {
        var families = UiFontSettings.Normalize(uiFontFamilies);
        return families.Count == 0
            ? UiFont
            : new FontFamily($"{string.Join(", ", families)}, {UiFontFallback}");
    }

    /// <summary>
    /// Replaces the shared font resource. Every root that used SetResourceReference re-resolves it,
    /// so already-open windows follow a live selection.
    /// </summary>
    internal static void ApplyUiFont(ResourceDictionary resources, IEnumerable<string?>? uiFontFamilies)
        => resources[UiFontKey] = BuildUiFont(uiFontFamilies);

    /// <summary>
    /// Replaces every typography token in <paramref name="resources"/> with the tier's sizes. The tokens live
    /// only in the application (or test root) dictionary: component dictionaries deliberately do not merge
    /// Typography.xaml, because a local merged copy would shadow these overrides and keep already-open
    /// windows at the old size. DynamicResource references pick the new values up live.
    /// </summary>
    internal static void ApplyFontSize(ResourceDictionary resources, string? mode)
    {
        var large = UiFontSizeModes.Normalize(mode) == UiFontSizeModes.Large;
        foreach (var (key, normal) in DefaultFontSizes.Value)
            resources[key] = large ? ScaleByLargeFactor(normal) : normal;
        // Text with no explicit token (code-created preview rows, inherited Window defaults) follows this.
        resources[DefaultFontSizeKey] = large ? ScaleByLargeFactor(12.0) : 12.0;
        foreach (var (key, normal) in ControlMetrics)
            resources[key] = large ? ScaleByLargeFactor(normal) : normal;
        foreach (var (key, normal) in RowMetrics)
            resources[key] = new GridLength(large ? ScaleByLargeFactor(normal) : normal);

        var scale = large ? LargeFontSizeScale : 1.0;
        if (FontSizeScale == scale) return;
        FontSizeScale = scale;
        FontSizeScaleChanged?.Invoke();
    }

    /// <summary>
    /// Scales a whole-number design size for the current tier, rounding away from zero so every size stays a
    /// whole number (the app's sizing convention) and the smallest tokens still move up by one.
    /// </summary>
    internal static double ScaleFontSize(double size) => ScaleDimension(size);

    /// <summary>
    /// Scales a fixed layout dimension (row height, control height, button width) for the current tier.
    /// Whole numbers only, rounded away from zero, matching <see cref="ScaleFontSize"/>.
    /// </summary>
    internal static double ScaleDimension(double size) =>
        FontSizeScale == 1.0 || !double.IsFinite(size) ? size : Math.Round(size * FontSizeScale, MidpointRounding.AwayFromZero);

    private static double ScaleByLargeFactor(double size) =>
        Math.Round(size * LargeFontSizeScale, MidpointRounding.AwayFromZero);

    private static Dictionary<string, double> LoadDefaultFontSizes()
    {
        var dictionary = new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/Lertaro.App;component/Resources/Styles/Tokens/Typography.xaml", UriKind.Absolute)
        };
        var sizes = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var key in dictionary.Keys)
            if (key is string name && name.StartsWith(FontSizeTokenPrefix, StringComparison.Ordinal))
                sizes[name] = (double)dictionary[key];
        return sizes;
    }

    private static void OnControlLoaded(object sender, RoutedEventArgs e)
    {
        // Loaded bubbles, so every control in the route hears it; act on the one that actually loaded.
        if (!ReferenceEquals(sender, e.OriginalSource)) return;
        var control = (Control)sender;
        // A local value means someone set it deliberately for this instance, which outranks the theme and
        // is not ours to overwrite.
        if (control.ReadLocalValue(FrameworkElement.FocusVisualStyleProperty) != DependencyProperty.UnsetValue) return;
        control.SetValue(FrameworkElement.FocusVisualStyleProperty, null);
    }

    internal static void UpdateLanguage(ResourceDictionary resources, string? culture)
    {
        var language = ResolveLanguage(culture);
        resources[LanguageKey] = language;
        // Windows' message font can be lighter than 400 (305 on the affected system).
        // Regular and Normal both parse as 400, so anchor the Chinese UI's inherited weight explicitly.
        var isChinese = language.IetfLanguageTag == "zh" || language.IetfLanguageTag.StartsWith("zh-", StringComparison.Ordinal);
        resources[UiFontWeightKey] = isChinese ? FontWeights.Normal : System.Windows.SystemFonts.MessageFontWeight;
    }

    internal static XmlLanguage ResolveLanguage(string? culture)
    {
        try
        {
            var name = CultureInfo.GetCultureInfo(culture ?? "").Name;
            return XmlLanguage.GetLanguage(name.Length == 0 ? "en-US" : name);
        }
        catch (ArgumentException)
        {
            return XmlLanguage.GetLanguage("en-US");
        }
    }

    // The font sizes this app renders at, rounded up to the next rung. This used to carry a clarity
    // argument: the app forced TextFormattingMode.Display, which snaps every glyph advance to a whole
    // pixel, so a fractional size showed up as uneven spacing between letters. That forcing is gone (the
    // six places that measure a run with FormattedText all use the plain constructor, which is Ideal, so
    // the app was laying text out on metrics its own measuring code never asked for), and what is left
    // here is a size vocabulary: one ladder for every computed size, so two rows that should look alike
    // do, and nothing renders at a fractional em. Rounded UP rather than to nearest because the computed
    // size is the smallest the text was designed to stay legible at.
    internal static readonly double[] FontSizeLadder = [12, 14, 16, 18, 20, 24, 28, 32, 36];

    /// <summary>Quantises a computed font size onto <see cref="FontSizeLadder"/>. The result is always a
    /// whole number, which is the point: nothing downstream may render text at a fractional em.</summary>
    /// <remarks>
    /// Below the ladder's first rung the sizes are floors rather than choices -- the 9 DIP path text of a
    /// scaled-down result row is deliberately small -- so those are only made whole, and made whole means
    /// rounded up: the computed value is the smallest size the text was designed to stay legible at, so
    /// rounding down would put it under that floor. Past the top rung there is nothing left to round up to,
    /// and a whole number is all that is asked. Only a size that is not a number at all (an unset FontSize
    /// arriving as NaN) passes through untouched.
    /// </remarks>
    internal static double SnapFontSize(double size)
    {
        if (!double.IsFinite(size)) return size;
        if (size < FontSizeLadder[0]) return Math.Ceiling(size);
        foreach (var rung in FontSizeLadder)
        {
            if (size <= rung) return rung;
        }
        return Math.Ceiling(size);
    }

    /// <summary>
    /// Reads a size from the Typography token dictionary for code-built visuals, falling back to the
    /// token's design value when no application resources exist (unit tests, design-time).
    /// </summary>
    internal static double ResolveFontSize(string key, double fallback) =>
        System.Windows.Application.Current?.TryFindResource(key) is double value && double.IsFinite(value) && value > 0
            ? value
            : ScaleFontSize(fallback);

    private static void OnRootLoaded(object sender, RoutedEventArgs e)
    {
        var root = (FrameworkElement)sender;
        if (!ReferenceEquals(root, e.OriginalSource)) return;
        // Set layout rounding and pixel snapping on the visual root so every inherited descendant
        // arranges text on whole pixels; popups are separate visual roots and receive the same hook.
        // Without this, text can land on half a pixel and look blurred after resampling.
        root.UseLayoutRounding = true;
        root.SnapsToDevicePixels = true;
        // Preserve an explicit content language or font supplied by a plugin. Descendant icon and
        // code fonts likewise take precedence over the inherited UI font.
        if (root.ReadLocalValue(TextElement.FontFamilyProperty) == DependencyProperty.UnsetValue)
            root.SetResourceReference(TextElement.FontFamilyProperty, UiFontKey);
        if (root.ReadLocalValue(TextElement.FontSizeProperty) == DependencyProperty.UnsetValue)
            root.SetResourceReference(TextElement.FontSizeProperty, DefaultFontSizeKey);
        if (root.ReadLocalValue(FrameworkElement.LanguageProperty) == DependencyProperty.UnsetValue)
            root.SetResourceReference(FrameworkElement.LanguageProperty, LanguageKey);
        var weightSource = DependencyPropertyHelper.GetValueSource(root, TextElement.FontWeightProperty).BaseValueSource;
        if (weightSource is BaseValueSource.Default or BaseValueSource.Inherited
            or BaseValueSource.DefaultStyle or BaseValueSource.DefaultStyleTrigger)
            root.SetResourceReference(TextElement.FontWeightProperty, UiFontWeightKey);
    }
}
