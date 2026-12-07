using System.Collections.ObjectModel;
using System.Windows.Input;
using Lertaro.App.Helpers;
using Lertaro.App.Services;
using Lertaro.App.Services.PluginManagerCore;
using Lertaro.App.ViewModels.Settings.Plugins;
using Lertaro.Core;
using Lertaro.PluginSdk.Abstractions.Plugins.Preview;

using Lertaro.App.Services.Plugin;
namespace Lertaro.App.ViewModels.Settings.General;

// Lets the user reorder which IFilePreviewProvider gets first refusal when previewing a selected
// result (built-in image/text/media/PE previewers plus any third-party plugin's own, e.g. QuickLook
// Bridge) -- previously a fixed, compile-time Priority with no user-facing override at all. Save()
// commits _userSettings.FilePreviewProviderOrder.
public class FilePreviewProviderOrderViewModel : ViewModelBase
{
    private readonly System.ComponentModel.PropertyChangedEventHandler _translationHandler;

    private readonly UserSettings _userSettings;
    private string[] _savedOrder;

    public FilePreviewProviderOrderViewModel(UserSettings userSettings)
    {
        _userSettings = userSettings;

        // Same as ThumbnailProviderOrderViewModel's ctor comment -- identical filter/order behaviour and
        // Priority fallback, for preview dispatch instead of thumbnail dispatch.
        foreach (var provider in PluginManager.Instance.FilePreviewProviders)
        {
            Items.Add(new FilePreviewProviderOrderItem(BuildId(provider), () => provider.Name));
        }
        _savedOrder = Items.Select(x => x.Id).ToArray();

        MoveUpCommand = new RelayCommand<FilePreviewProviderOrderItem>(MoveUp);
        MoveDownCommand = new RelayCommand<FilePreviewProviderOrderItem>(MoveDown);

        _translationHandler = (_, _) =>
        {
            foreach (var item in Items)
                item.NotifyLanguageChanged();
        };
        TranslationManager.Instance.PropertyChanged += _translationHandler;

    }

    public ObservableCollection<FilePreviewProviderOrderItem> Items { get; } = new();

    public ICommand MoveUpCommand { get; }
    public ICommand MoveDownCommand { get; }

    private static string BuildId(IFilePreviewProvider provider) =>
        PluginLoaderHelper.MakeId(ComponentFilter.GetDllName(provider), PluginComponentType.FilePreviewProvider, provider.GetType().Name);

    private void MoveUp(FilePreviewProviderOrderItem? item)
    {
        if (item == null) return;
        var idx = Items.IndexOf(item);
        if (idx > 0) Items.Move(idx, idx - 1);
    }

    private void MoveDown(FilePreviewProviderOrderItem? item)
    {
        if (item == null) return;
        var idx = Items.IndexOf(item);
        if (idx >= 0 && idx < Items.Count - 1) Items.Move(idx, idx + 1);
    }

    public void Save()
    {
        var order = Items.Select(x => x.Id).ToArray();
        // Merely applying another setting must not turn file-specific defaults into a fixed order.
        if (_savedOrder.SequenceEqual(order)) return;
        _userSettings.FilePreviewProviderOrder = order.ToList();
        _savedOrder = order;
    }

    public void Cleanup() => TranslationManager.Instance.PropertyChanged -= _translationHandler;
}

public class FilePreviewProviderOrderItem : OrderItemBase
{
    public FilePreviewProviderOrderItem(string id, Func<string> resolveDisplayName) : base(id, resolveDisplayName) { }
}
