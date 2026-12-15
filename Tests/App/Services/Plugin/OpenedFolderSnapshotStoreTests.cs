using System.IO;
using Lertaro.App.Services.Plugin;

namespace Lertaro.App.Tests.Services.Plugin;

[TestClass]
public sealed class OpenedFolderSnapshotStoreTests
{
    [TestMethod]
    public void Update_EmptyReply_KeepsPreviouslyReportedFolder()
    {
        var store = new OpenedFolderSnapshotStore();
        var folder = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
        store.Update(new[] { AppContext.BaseDirectory }, new long[] { 0 });

        store.Update(Array.Empty<string>(), Array.Empty<long>());

        Assert.AreEqual(folder, Assert.ContainsSingle(store.GetPaths()));
    }

    [TestMethod]
    public void Update_UnusableReplacementClearsThePreviousDirectoryImmediately()
    {
        var store = new OpenedFolderSnapshotStore();
        store.Update([AppContext.BaseDirectory], [0]);
        Assert.HasCount(1, store.GetPaths());

        store.Update([@"C:\Lertaro-Missing-Dir"], [0]);

        Assert.IsEmpty(store.GetPaths());
    }

    [TestMethod]
    public void Update_FiltersMissingDirectoriesAndDeduplicatesPaths()
    {
        var store = new OpenedFolderSnapshotStore();

        store.Update(
            new[] { AppContext.BaseDirectory, @"C:\Lertaro-Missing-Dir", AppContext.BaseDirectory },
            new long[] { 0, 0, 0 });

        Assert.AreEqual(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory), Assert.ContainsSingle(store.GetPaths()));
    }
}
