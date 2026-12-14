using Lertaro.Core.Services.Update;

namespace Lertaro.Core.Tests.Services.Update;

[TestClass]
public sealed class UpdateApplyRequestHandlerTests
{
    private const string Install = @"C:\Program Files\Lertaro";
    private const string App = Install + @"\Lertaro.App.exe";

    [TestMethod]
    public void SelectAppSessions_RestoresEachSessionOnceIncludingDisconnectedUsers()
    {
        var sessions = UpdateApplyRequestHandler.SelectAppSessions(Install, 7, "alice",
        [
            (5, App, "bob"),
            (7, App, "another-account"),
            (5, App, "bob"),
            (9, App.ToUpperInvariant(), "alice")
        ]);

        Assert.HasCount(3, sessions);
        Assert.AreEqual("alice", sessions[7]);
        Assert.AreEqual("bob", sessions[5]);
        Assert.AreEqual("alice", sessions[9]);
    }

    [TestMethod]
    public void SelectAppSessions_OtherCopiesAndUnidentifiedProcessesAreExcluded()
    {
        var sessions = UpdateApplyRequestHandler.SelectAppSessions(Install, 7, "alice",
        [
            (0, App, "system"),
            (1, @"D:\Portable\Lertaro.App.exe", "alice"),
            (2, Install + @"\lff.exe", "bob"),
            (3, null, "alice"),
            (4, App, null)
        ]);

        Assert.HasCount(1, sessions);
        Assert.AreEqual("alice", sessions[7]);
    }
}
