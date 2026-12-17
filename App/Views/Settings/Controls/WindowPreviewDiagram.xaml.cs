using System.Windows;

namespace Lertaro.App.Views.Settings.Controls;

public partial class WindowPreviewDiagram : System.Windows.Controls.UserControl
{
    public static readonly DependencyProperty DiagramKindProperty = DependencyProperty.Register(
        nameof(DiagramKind), typeof(string), typeof(WindowPreviewDiagram), new PropertyMetadata("QuickSearch"));

    public static readonly DependencyProperty ShowClockProperty = DependencyProperty.Register(
        nameof(ShowClock), typeof(bool), typeof(WindowPreviewDiagram), new PropertyMetadata(true));

    public static readonly DependencyProperty ShowCategoryFilterProperty = DependencyProperty.Register(
        nameof(ShowCategoryFilter), typeof(bool), typeof(WindowPreviewDiagram), new PropertyMetadata(true));

    public WindowPreviewDiagram() => InitializeComponent();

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
}
