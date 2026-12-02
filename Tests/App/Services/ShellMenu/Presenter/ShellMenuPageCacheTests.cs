using Lertaro.App.Services.ShellMenu.Presenter;
using Lertaro.PluginSdk.Abstractions;
using Lertaro.PluginSdk.Abstractions.Plugins;

namespace Lertaro.App.Tests.Services.ShellMenu.Presenter;

[TestClass]
public sealed class ShellMenuPageCacheTests
{
    [TestMethod]
    public async Task SearchingThenEnteringNativeMenu_SharesCommandsAndHidesChildrenWhenCleared()
    {
        var handle = new IntPtr(42);
        var provider = new Provider();
        var cache = new ShellMenuPageCache([new AppSearchResult()], SearchWindowType.Quick);
        List<ActionMenuItem> root = [new() { Text = "Shell", SearchChildren = true, SubMenuHandle = handle }];
        var search = cache.LoadAsync(handle, provider);
        var browse = cache.LoadAsync(handle, provider);
        var page = await search;
        Assert.AreSame(page, await browse);
        Assert.AreEqual(1, provider.Calls);
        var children = new Dictionary<IntPtr, List<ActionMenuItem>> { [handle] = page.Items };
        var expanded = ShellMenuPageCache.WithSearchChildren(root, "位置", children);
        var command = Assert.ContainsSingle(ShellMenuFilter.Apply(expanded, "位置"));
        Assert.AreEqual("打开文件所在的位置", command.Text);
        Assert.AreSame(provider, page.Commands[command.CommandId]);
        CollectionAssert.AreEqual(root, ShellMenuPageCache.WithSearchChildren(root, "", children));
    }

    private sealed class Provider : IDynamicActionProvider
    {
        internal int Calls;
        public string GroupName => "Shell";
        public bool CanProvide(IReadOnlyList<ISearchResult> results) => true;
        public IEnumerable<DynamicMenuItem> GetMenuItems(IReadOnlyList<ISearchResult> results, IntPtr handle)
        {
            Interlocked.Increment(ref Calls);
            return [new() { Text = "打开文件所在的位置", CommandId = 17 }];
        }
        public void ExecuteCommand(IReadOnlyList<ISearchResult> results, uint commandId, IntPtr ownerHwnd) { }
        public void ClearSession() { }
    }
}
