using Lertaro.Core.Hook;

namespace Lertaro.Core.Tests.Hook;

[TestClass]
public sealed class ExplorerWindowClassifierTests
{
    [TestMethod]
    public void ResolveDialogPath_PrefersThePathTheAdapterRead() => Assert.AreEqual(@"D:\Measured", ExplorerWindowClassifier.ResolveDialogPath(@"D:\Measured", @"C:\Remembered"));

    [TestMethod]
    public void ResolveDialogPath_FallsBackToTheSameDialogsRememberedPath()
    {
        Assert.AreEqual(@"C:\Remembered", ExplorerWindowClassifier.ResolveDialogPath(null, @"C:\Remembered"));
        Assert.AreEqual(@"C:\Remembered", ExplorerWindowClassifier.ResolveDialogPath(string.Empty, @"C:\Remembered"));
    }

    [TestMethod]
    public void ResolveDialogPath_IsEmptyWhenThisDialogWasNeverKnown()
    {
        Assert.AreEqual(string.Empty, ExplorerWindowClassifier.ResolveDialogPath(null, null));
        Assert.AreEqual(string.Empty, ExplorerWindowClassifier.ResolveDialogPath(string.Empty, string.Empty));
    }
}
