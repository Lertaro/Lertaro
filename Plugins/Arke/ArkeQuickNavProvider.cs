using System.Collections.Concurrent;
using Lertaro.PluginSdk.Abstractions;
using Lertaro.PluginSdk.Abstractions.Plugins;
using Lertaro.PluginSdk.Abstractions.Plugins.WindowAdapters;
using Lertaro.PluginSdk.Services;

namespace Lertaro.Plugins.Arke;

public sealed class ArkeQuickNavProvider : IQuickNavigationProvider
{
    // Submenu handles are opaque keys the host passes back to GetMenuItems, never real HMENUs.
    private static readonly IntPtr FavoritesMenu = new(1);
    private static readonly IntPtr CommandsMenu = new(2);

    // QuickNavigationPathResolver finds this map by reflection and reads each entry's path for the icon.
    private readonly ConcurrentDictionary<uint, string> _commandMap = new();
    // Both are read once per popup (ClearSession runs when it closes): loading Arke's commands is a
    // synchronous call into Arke's window, and its settings file would otherwise be read on every
    // submenu expansion.
    private ArkeApi.Command[]? _commands;
    private IReadOnlyList<ArkeFavorites.Favorite>? _favorites;
    private int _nextCommandId;

    public string GroupName => "Arke";

    public bool CanProvide(ISearchResult result) => result != null;

    public IEnumerable<DynamicMenuItem> GetMenuItems(ISearchResult result, IntPtr hMenu)
    {
        if (hMenu == IntPtr.Zero) return Roots();
        if (hMenu == FavoritesMenu) return Favorites();
        if (hMenu == CommandsMenu) return Commands();
        return [];
    }

    private List<DynamicMenuItem> Roots()
    {
        var roots = new List<DynamicMenuItem>(2);
        if (FavoritesList().Count > 0)
        {
            roots.Add(new DynamicMenuItem
            {
                Text = TranslationService.Get("Plugins_Arke_Favorites_Root"),
                HasSubMenu = true,
                SubMenuHandle = FavoritesMenu
            });
        }

        if (CommandsList().Length > 0)
        {
            roots.Add(new DynamicMenuItem
            {
                Text = TranslationService.Get("Plugins_Arke_Commands_Root"),
                HasSubMenu = true,
                SubMenuHandle = CommandsMenu
            });
        }

        return roots;
    }

    private IReadOnlyList<ArkeFavorites.Favorite> FavoritesList() => _favorites ??= ArkeFavorites.Load();

    private ArkeApi.Command[] CommandsList()
    {
        if (_commands != null) return _commands;

        var hwnd = ArkeLauncher.FrontWindow;
        return _commands = hwnd != 0 ? ArkeApi.Commands(hwnd) : [];
    }

    private List<DynamicMenuItem> Favorites() =>
        FavoritesList().Select(favorite => new DynamicMenuItem
        {
            Text = favorite.Name,
            CommandId = Allocate(favorite.Path)
        }).ToList();

    private List<DynamicMenuItem> Commands() =>
        CommandsList().Select(command => new DynamicMenuItem
        {
            Text = command.Name,
            OnExecute = () =>
            {
                if (ArkeLauncher.FrontWindow is var target && target != 0) ArkeApi.Run(target, command.Id);
            }
        }).ToList();

    public void ExecuteCommand(ISearchResult result, uint commandId, IntPtr ownerHwnd)
    {
        if (_commandMap.TryGetValue(commandId, out var path)) ExplorerService.OpenFolder(path);
    }

    public void ClearSession()
    {
        _commandMap.Clear();
        _commands = null;
        _favorites = null;
        _nextCommandId = 0;
    }

    private uint Allocate(string path)
    {
        var id = (uint)Interlocked.Increment(ref _nextCommandId);
        _commandMap[id] = path;
        return id;
    }
}
