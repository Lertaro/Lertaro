using System.Collections.Concurrent;
using Lertaro.PluginSdk.Abstractions;
using Lertaro.PluginSdk.Abstractions.Plugins;
using Lertaro.PluginSdk.Abstractions.Plugins.WindowAdapters;
using Lertaro.PluginSdk.Services;

namespace Lertaro.Plugins.Arke;

public sealed class ArkeQuickNavProvider : IQuickNavigationProvider
{
    private const int FavoritesMenu = 1;
    private const int CommandsMenu = 2;

    // QuickNavigationPathResolver finds this map by reflection and reads each entry's path for the icon.
    private readonly ConcurrentDictionary<uint, string> _commandMap = new();
    private ArkeApi.Command[] _commands = [];
    private int _nextCommandId;

    public string GroupName => "Arke";

    public bool CanProvide(ISearchResult result) => result != null;

    public IEnumerable<DynamicMenuItem> GetMenuItems(ISearchResult result, IntPtr hMenu)
    {
        return hMenu.ToInt32() switch
        {
            0 => Roots(),
            FavoritesMenu => Favorites(),
            CommandsMenu => Commands(),
            _ => []
        };
    }

    private List<DynamicMenuItem> Roots()
    {
        var roots = new List<DynamicMenuItem>(2);
        if (ArkeFavorites.Load().Count > 0)
        {
            roots.Add(new DynamicMenuItem
            {
                Text = TranslationService.Get("Plugins_Arke_Favorites_Root"),
                HasSubMenu = true,
                SubMenuHandle = new IntPtr(FavoritesMenu)
            });
        }

        if (Commands().Count > 0)
        {
            roots.Add(new DynamicMenuItem
            {
                Text = TranslationService.Get("Plugins_Arke_Commands_Root"),
                HasSubMenu = true,
                SubMenuHandle = new IntPtr(CommandsMenu)
            });
        }

        return roots;
    }

    private List<DynamicMenuItem> Favorites()
    {
        return ArkeFavorites.Load().Select(favorite => new DynamicMenuItem
        {
            Text = favorite.Name,
            CommandId = Allocate(favorite.Path)
        }).ToList();
    }

    private List<DynamicMenuItem> Commands()
    {
        if (_commands.Length == 0 && ArkeLauncher.FrontWindow is var hwnd && hwnd != 0)
        {
            _commands = ArkeApi.Commands(hwnd);
        }

        return _commands.Select(command => new DynamicMenuItem
        {
            Text = command.Name,
            OnExecute = () =>
            {
                if (ArkeLauncher.FrontWindow is var target && target != 0) ArkeApi.Run(target, command.Id);
            }
        }).ToList();
    }

    public void ExecuteCommand(ISearchResult result, uint commandId, IntPtr ownerHwnd)
    {
        if (_commandMap.TryGetValue(commandId, out var path)) ExplorerService.OpenFolder(path);
    }

    public void ClearSession()
    {
        _commandMap.Clear();
        _commands = [];
        _nextCommandId = 0;
    }

    private uint Allocate(string path)
    {
        var id = (uint)Interlocked.Increment(ref _nextCommandId);
        _commandMap[id] = path;
        return id;
    }
}
