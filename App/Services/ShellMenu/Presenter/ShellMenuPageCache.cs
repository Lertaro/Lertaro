using Lertaro.App.Services.ShellMenu.ActionFlyout;
using Lertaro.PluginSdk.Abstractions;
using Lertaro.PluginSdk.Abstractions.Plugins;

namespace Lertaro.App.Services.ShellMenu.Presenter;

// A menu handle and its command IDs belong to one provider session. Searching and drilling into
// the same page must share its build or a second native session invalidates the first one's IDs.
internal sealed class ShellMenuPageCache(IReadOnlyList<AppSearchResult> selection, SearchWindowType windowType)
{
    internal sealed record Page(List<ActionMenuItem> Items, Dictionary<uint, IDynamicActionProvider> Commands,
        Dictionary<IntPtr, IDynamicActionProvider> Submenus);

    private readonly Dictionary<IntPtr, Task<Page>> _pages = [];

    internal Task<Page> LoadAsync(IntPtr handle, IDynamicActionProvider? owner)
    {
        if (_pages.TryGetValue(handle, out var pending)) return pending;
        return _pages[handle] = Task.Run(() =>
        {
            Dictionary<uint, IDynamicActionProvider> commands = [];
            Dictionary<IntPtr, IDynamicActionProvider> submenus = [];
            if (owner != null) submenus[handle] = owner;
            var items = ActionMenuBuilder.BuildDynamic(selection, handle, windowType, commands, submenus);
            return new Page(items, commands, submenus);
        });
    }

    internal static List<ActionMenuItem> WithSearchChildren(List<ActionMenuItem> items, string filter,
        IReadOnlyDictionary<IntPtr, List<ActionMenuItem>> children)
    {
        if (string.IsNullOrWhiteSpace(filter) || children.Count == 0) return items;
        List<ActionMenuItem> expanded = [];
        foreach (var item in items)
        {
            expanded.Add(item);
            if (item.SearchChildren && children.TryGetValue(item.SubMenuHandle, out var rows))
                expanded.AddRange(rows);
        }
        return ActionMenuBuilder.FinalizeItems(expanded);
    }
}
