using System.Windows.Media;
using Lertaro.PluginSdk.Abstractions;
using Lertaro.PluginSdk.Services;

namespace Lertaro.Plugins.Arke;

public sealed class ArkeOpenAction : ISearchResultAction
{
    public string GroupName => "Arke";
    public string DisplayName => TranslationService.Get("Plugins_Arke_Action_Open");
    public ImageSource? Icon => null;

    public bool CanExecute(IReadOnlyList<ISearchResult> results) => ArkeLauncher.Target(results) is not null && ArkeLauncher.IsAvailable;

    public void Execute(IReadOnlyList<ISearchResult> results, IPluginSearchWindow view)
    {
        if (ArkeLauncher.Target(results) is not { } target) return;

        if (results[0].IsDir)
        {
            if (!ArkeLauncher.Navigate(target)) ExplorerService.OpenFolder(target);
            return;
        }

        ArkeLauncher.RevealOrOpen(target);
    }
}

public sealed class ArkeLocateAction : ISearchResultAction
{
    public string GroupName => "Arke";
    public string DisplayName => TranslationService.Get("Plugins_Arke_Action_Locate");
    public ImageSource? Icon => null;

    public bool CanExecute(IReadOnlyList<ISearchResult> results) => ArkeLauncher.Target(results) is not null && ArkeLauncher.IsAvailable;

    public void Execute(IReadOnlyList<ISearchResult> results, IPluginSearchWindow view)
    {
        if (ArkeLauncher.Target(results) is { } target) ArkeLauncher.RevealOrOpen(target);
    }
}
