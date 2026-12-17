using System.Windows;
using Lertaro.App.ViewModels.Settings;
using Lertaro.App.ViewModels.Settings.Plugins;

namespace Lertaro.App.Views.Settings.Controls;

/// <summary>
/// Renders a subset of a built-in plugin's config fields directly inside a primary Settings page
/// while sharing the underlying <see cref="PluginConfigFieldViewModel"/> instances with Plugins settings.
/// </summary>
public partial class ProjectedPluginFieldsHost : System.Windows.Controls.UserControl
{
    public static readonly DependencyProperty PluginDllNameProperty = DependencyProperty.Register(
        nameof(PluginDllName), typeof(string), typeof(ProjectedPluginFieldsHost),
        new PropertyMetadata(string.Empty, OnProjectionChanged));

    public static readonly DependencyProperty GroupKeyProperty = DependencyProperty.Register(
        nameof(GroupKey), typeof(string), typeof(ProjectedPluginFieldsHost),
        new PropertyMetadata(string.Empty, OnProjectionChanged));

    public static readonly DependencyProperty FieldKeysProperty = DependencyProperty.Register(
        nameof(FieldKeys), typeof(string), typeof(ProjectedPluginFieldsHost),
        new PropertyMetadata(string.Empty, OnProjectionChanged));

    public ProjectedPluginFieldsHost()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => RefreshFields();
        Loaded += (_, _) => RefreshFields();
    }

    public string PluginDllName
    {
        get => (string)GetValue(PluginDllNameProperty);
        set => SetValue(PluginDllNameProperty, value);
    }

    public string GroupKey
    {
        get => (string)GetValue(GroupKeyProperty);
        set => SetValue(GroupKeyProperty, value);
    }

    public string FieldKeys
    {
        get => (string)GetValue(FieldKeysProperty);
        set => SetValue(FieldKeysProperty, value);
    }

    private static void OnProjectionChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is ProjectedPluginFieldsHost host)
            host.RefreshFields();
    }

    private void RefreshFields()
    {
        if (string.IsNullOrWhiteSpace(PluginDllName))
        {
            FieldsItemsControl.ItemsSource = null;
            return;
        }

        var vm = DataContext as SettingsViewModel
            ?? Window.GetWindow(this)?.DataContext as SettingsViewModel;
        if (vm == null)
            return;

        IReadOnlyList<string>? keys = string.IsNullOrWhiteSpace(FieldKeys)
            ? null
            : FieldKeys.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        FieldsItemsControl.ItemsSource = vm.ResolveProjectedPluginFields(
            PluginDllName,
            string.IsNullOrWhiteSpace(GroupKey) ? null : GroupKey,
            keys);
    }
}
