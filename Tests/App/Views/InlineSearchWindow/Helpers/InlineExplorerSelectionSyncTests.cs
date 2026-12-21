using Lertaro.App.Views.InlineSearchWindow.Helpers;

namespace Lertaro.App.Tests.Views.InlineSearchWindow.Helpers;

[TestClass]
public sealed class InlineExplorerSelectionSyncTests
{
    [TestMethod]
    public void CandidateSwitchAndCancellation_OnlyMirrorTheCurrentCommittedResult()
    {
        Assert.IsFalse(InlineExplorerSelectionSync.CanSync(true, true, "二本", "二本"));
        Assert.IsFalse(InlineExplorerSelectionSync.CanSync(true, true, "二本", "日本"));
        Assert.IsFalse(InlineExplorerSelectionSync.CanSync(true, false, "二本", "日本"));
        Assert.IsTrue(InlineExplorerSelectionSync.CanSync(true, false, "日本", "日本"));
        Assert.IsFalse(InlineExplorerSelectionSync.CanSync(true, false, "日本あ", "日本"));
        Assert.IsFalse(InlineExplorerSelectionSync.CanSync(false, false, "日本", "日本"));
    }
}
