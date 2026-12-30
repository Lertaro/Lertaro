using System.Windows;
using Lertaro.App.Services;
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

    public static readonly DependencyProperty ShowUnavailableNoticeProperty = DependencyProperty.Register(
        nameof(ShowUnavailableNotice), typeof(bool), typeof(ProjectedPluginFieldsHost),
        new PropertyMetadata(true, OnProjectionChanged));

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

    public bool ShowUnavailableNotice
    {
        get => (bool)GetValue(ShowUnavailableNoticeProperty);
        set => SetValue(ShowUnavailableNoticeProperty, value);
    }

    private static void OnProjectionChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is ProjectedPluginFieldsHost host)
            host.RefreshFields();
    }

    private SettingsViewModel? ResolveViewModel() =>
        DataContext as SettingsViewModel ?? Window.GetWindow(this)?.DataContext as SettingsViewModel;

    private void RefreshFields()
    {
        if (string.IsNullOrWhiteSpace(PluginDllName))
        {
            FieldsItemsControl.ItemsSource = null;
            UnavailableBanner.Visibility = Visibility.Collapsed;
            return;
        }

        var vm = ResolveViewModel();
        if (vm == null)
            return;

        var status = vm.ResolveProjectedPluginStatus(PluginDllName);
        if (status == ProjectedPluginStatus.Ready)
        {
            IReadOnlyList<string>? keys = string.IsNullOrWhiteSpace(FieldKeys)
                ? null
                : FieldKeys.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            FieldsItemsControl.ItemsSource = vm.ResolveProjectedPluginFields(
                PluginDllName,
                string.IsNullOrWhiteSpace(GroupKey) ? null : GroupKey,
                keys);
            FieldsItemsControl.Visibility = Visibility.Visible;
            UnavailableBanner.Visibility = Visibility.Collapsed;
            return;
        }

        FieldsItemsControl.ItemsSource = null;
        FieldsItemsControl.Visibility = Visibility.Collapsed;
        if (!ShowUnavailableNotice)
        {
            UnavailableBanner.Visibility = Visibility.Collapsed;
            return;
        }

        UnavailableBanner.Visibility = Visibility.Visible;
        switch (status)
        {
            case ProjectedPluginStatus.Disabled:
                TxtUnavailableTitle.Text = TranslationManager.Instance["ProjectedPlugin_DisabledTitle"];
                TxtUnavailableDesc.Text = TranslationManager.Instance["ProjectedPlugin_DisabledDesc"];
                BtnEnablePlugin.Visibility = Visibility.Visible;
                break;
            case ProjectedPluginStatus.PendingEnable:
                TxtUnavailableTitle.Text = TranslationManager.Instance["ProjectedPlugin_PendingEnableTitle"];
                TxtUnavailableDesc.Text = TranslationManager.Instance["ProjectedPlugin_PendingEnableDesc"];
                BtnEnablePlugin.Visibility = Visibility.Collapsed;
                break;
            default:
                TxtUnavailableTitle.Text = TranslationManager.Instance["ProjectedPlugin_MissingTitle"];
                TxtUnavailableDesc.Text = TranslationManager.Instance["ProjectedPlugin_MissingDesc"];
                BtnEnablePlugin.Visibility = Visibility.Collapsed;
                break;
        }
    }

    private void BtnEnablePlugin_Click(object sender, RoutedEventArgs e)
    {
        var vm = ResolveViewModel();
        if (vm != null && vm.EnableProjectedPlugin(PluginDllName))
            RefreshFields();
    }

    private void BtnOpenPlugins_Click(object sender, RoutedEventArgs e) =>
        ResolveViewModel()?.Navigation.NavigateCommand.Execute("Plugins/Management");
}
