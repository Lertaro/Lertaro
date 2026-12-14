using System.Windows;
using Lertaro.App.Helpers;
using Lertaro.App.Services;
using Lertaro.App.Services.Notifications;
using Lertaro.App.ViewModels.LocalSend;
using Lertaro.PluginSdk.Abstractions;
using WpfDragEventArgs = System.Windows.DragEventArgs;
using WpfUserControl = System.Windows.Controls.UserControl;
using WpfButton = System.Windows.Controls.Button;

namespace Lertaro.App.Views.LocalSend;

/// <summary>Collects LocalSend files, folders, or text outside the hosting window.</summary>
public partial class LocalSendCollectPanel : WpfUserControl
{
    public event EventHandler? CloseRequested;
    public event EventHandler? NextRequested;

    public LocalSendCollectPanel() => InitializeComponent();

    private LocalSendSendViewModel? ViewModel => DataContext as LocalSendSendViewModel;
    private void FilesMode_Click(object sender, RoutedEventArgs e) => ViewModel?.SelectedMode = 0;
    private void TextMode_Click(object sender, RoutedEventArgs e) => ViewModel?.SelectedMode = 1;
    private void Cancel_Click(object sender, RoutedEventArgs e) => CloseRequested?.Invoke(this, EventArgs.Empty);
    private void Next_Click(object sender, RoutedEventArgs e) { ViewModel?.ProceedToStep1(); NextRequested?.Invoke(this, EventArgs.Empty); }

    private void AddFiles_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Multiselect = true, Title = TranslationManager.Instance["Settings_LocalSend_ChooseFiles"] };
        if (dialog.ShowDialog() == true) ViewModel?.AddPaths(dialog.FileNames);
    }

    private void AddFolder_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = TranslationManager.Instance["Settings_LocalSend_ChooseFolder"]
        };
        if (dialog.ShowDialog() == true && !string.IsNullOrEmpty(dialog.FolderName)) ViewModel?.AddPaths([dialog.FolderName]);
    }

    private void AddClipboard_Click(object sender, RoutedEventArgs e) => AddFromClipboard();

    internal void AddFromClipboard()
    {
        if (ViewModel is not { CurrentStep: 0, IsFilesMode: true } vm) return;
        try
        {
            if (System.Windows.Clipboard.GetDataObject() is { } data && TryAddClipboard(vm, data)) return;
        }
        catch (Exception ex)
        {
            Core.Logger.Log($"[LocalSend] Clipboard read failed: {ex.GetType().Name}", Core.LogLevel.Warn);
        }

        NotificationService.Show(new NotificationRequest
        {
            Message = TranslationManager.Instance["Settings_LocalSend_ClipboardUnavailable"],
            Position = NotificationPosition.BottomNotice,
        }, typeof(LocalSendCollectPanel).Assembly);
    }

    internal static bool TryAddClipboard(LocalSendSendViewModel vm, System.Windows.IDataObject data)
    {
        if (data.GetData(System.Windows.DataFormats.FileDrop, false) is string[] paths && vm.AddPaths(paths)) return true;

        if (ClipboardImageHelper.Read(data) is not { } image) return false;
        vm.AddImage(image.Extension, image.Data);
        return true;
    }

    private void RemoveItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is WpfButton { DataContext: LocalSendCollectedItem item }) ViewModel?.RemoveCollectedItem(item);
    }

    private void Panel_DragOver(object sender, WpfDragEventArgs e)
    {
        if (ViewModel?.CurrentStep == 0 && e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop)) { e.Effects = System.Windows.DragDropEffects.Copy; e.Handled = true; }
    }

    private void Panel_Drop(object sender, WpfDragEventArgs e)
    {
        if (ViewModel?.CurrentStep == 0 && e.Data.GetData(System.Windows.DataFormats.FileDrop) is string[] paths) ViewModel.AddPaths(paths);
    }
}
