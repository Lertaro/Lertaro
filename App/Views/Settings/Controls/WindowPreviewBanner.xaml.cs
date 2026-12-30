using System.Windows;
using System.Windows.Input;

namespace Lertaro.App.Views.Settings.Controls;

public partial class WindowPreviewBanner : System.Windows.Controls.UserControl
{
    public static readonly DependencyProperty DiagramKindProperty = DependencyProperty.Register(
        nameof(DiagramKind), typeof(string), typeof(WindowPreviewBanner), new PropertyMetadata("QuickSearch"));

    public static readonly DependencyProperty ShowClockProperty = DependencyProperty.Register(
        nameof(ShowClock), typeof(bool), typeof(WindowPreviewBanner), new PropertyMetadata(true));

    public static readonly DependencyProperty ShowCategoryFilterProperty = DependencyProperty.Register(
        nameof(ShowCategoryFilter), typeof(bool), typeof(WindowPreviewBanner), new PropertyMetadata(true));

    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(
        nameof(Title), typeof(string), typeof(WindowPreviewBanner), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty SubtitleProperty = DependencyProperty.Register(
        nameof(Subtitle), typeof(string), typeof(WindowPreviewBanner), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty HotkeyTextProperty = DependencyProperty.Register(
        nameof(HotkeyText), typeof(string), typeof(WindowPreviewBanner), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty HotkeyLinkCommandProperty = DependencyProperty.Register(
        nameof(HotkeyLinkCommand), typeof(ICommand), typeof(WindowPreviewBanner));

    public static readonly DependencyProperty HotkeyLinkRouteProperty = DependencyProperty.Register(
        nameof(HotkeyLinkRoute), typeof(string), typeof(WindowPreviewBanner), new PropertyMetadata("Hotkeys"));

    public static readonly DependencyProperty ActionLabelProperty = DependencyProperty.Register(
        nameof(ActionLabel), typeof(string), typeof(WindowPreviewBanner), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty ActionCommandProperty = DependencyProperty.Register(
        nameof(ActionCommand), typeof(ICommand), typeof(WindowPreviewBanner));

    public WindowPreviewBanner() => InitializeComponent();

    public string DiagramKind
    {
        get => (string)GetValue(DiagramKindProperty);
        set => SetValue(DiagramKindProperty, value);
    }

    public bool ShowClock
    {
        get => (bool)GetValue(ShowClockProperty);
        set => SetValue(ShowClockProperty, value);
    }

    public bool ShowCategoryFilter
    {
        get => (bool)GetValue(ShowCategoryFilterProperty);
        set => SetValue(ShowCategoryFilterProperty, value);
    }

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string Subtitle
    {
        get => (string)GetValue(SubtitleProperty);
        set => SetValue(SubtitleProperty, value);
    }

    public string HotkeyText
    {
        get => (string)GetValue(HotkeyTextProperty);
        set => SetValue(HotkeyTextProperty, value);
    }

    public ICommand? HotkeyLinkCommand
    {
        get => (ICommand?)GetValue(HotkeyLinkCommandProperty);
        set => SetValue(HotkeyLinkCommandProperty, value);
    }

    /// <summary>Settings route opened by the hotkey badge; can include a "#Row..." anchor to land on the exact recorder.</summary>
    public string HotkeyLinkRoute
    {
        get => (string)GetValue(HotkeyLinkRouteProperty);
        set => SetValue(HotkeyLinkRouteProperty, value);
    }

    public string ActionLabel
    {
        get => (string)GetValue(ActionLabelProperty);
        set => SetValue(ActionLabelProperty, value);
    }

    public ICommand? ActionCommand
    {
        get => (ICommand?)GetValue(ActionCommandProperty);
        set => SetValue(ActionCommandProperty, value);
    }
}
