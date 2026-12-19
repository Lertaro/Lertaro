using Lertaro.Plugins.CoreExtensions.InlineSearch;

namespace Lertaro.Plugins.CoreExtensions.Tests.InlineSearch;

[TestClass]
public sealed class ExplorerDesktopInlineSearchAdapterTests
{
    [TestMethod]
    [DataRow("Progman")]
    [DataRow("WorkerW")]
    public void CanHandle_MatchesDesktopWindowsOfExplorerOnly(string className)
    {
        var adapter = new ExplorerDesktopInlineSearchAdapter();

        Assert.IsTrue(adapter.IsFileExplorer);
        Assert.IsTrue(adapter.CanHandle(IntPtr.Zero, className, "explorer"));
        Assert.IsTrue(adapter.CanHandle(IntPtr.Zero, className.ToUpperInvariant(), "EXPLORER"));
        Assert.IsFalse(adapter.CanHandle(IntPtr.Zero, "CabinetWClass", "explorer"));
        Assert.IsFalse(adapter.CanHandle(IntPtr.Zero, className, "dopus"));
        Assert.IsFalse(adapter.CanHandle(IntPtr.Zero, "", "explorer"));
    }
}
