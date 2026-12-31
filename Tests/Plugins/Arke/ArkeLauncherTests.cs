using Lertaro.PluginSdk.Abstractions;

namespace Lertaro.Plugins.Arke.Tests;

[TestClass]
public sealed class ArkeLauncherTests
{
    [TestMethod]
    public void Target_AcceptsOneFileSystemResultThatIsNotAnInstantRow()
    {
        Assert.AreEqual(@"D:\Games\save.dat", ArkeLauncher.Target([new Result(@"D:\Games\save.dat")]));
        Assert.IsNull(ArkeLauncher.Target([]));
        Assert.IsNull(ArkeLauncher.Target([new Result(@"D:\a"), new Result(@"D:\b")]));
        Assert.IsNull(ArkeLauncher.Target([new Result("relative\\file")]));
        Assert.IsNull(ArkeLauncher.Target([new Result(@"D:\Games\save.dat") { Instant = true }]));
    }

    [TestMethod]
    public void RegisteredPath_RequiresAnExistingAbsoluteFile()
    {
        var exe = Environment.ProcessPath!;
        Assert.AreEqual(exe, ArkeLauncher.RegisteredPath(exe));
        Assert.AreEqual(exe, ArkeLauncher.RegisteredPath($"\"{exe}\""));
        Assert.IsNull(ArkeLauncher.RegisteredPath("arke.exe"));
        Assert.IsNull(ArkeLauncher.RegisteredPath(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString(), "arke.exe")));
    }

    [TestMethod]
    public void OpenAndLocate_RequireArkeForFilesAndFolders()
    {
        var available = ArkeLauncher.IsAvailable;
        var actions = new ArkePlugin().GetActions().ToArray();
        Assert.HasCount(2, actions);
        foreach (var action in actions)
        {
            Assert.AreEqual(available, action.CanExecute([new Result(Environment.ProcessPath!)]));
            Assert.AreEqual(available, action.CanExecute([new Result(AppContext.BaseDirectory) { IsDir = true }]));
            Assert.IsFalse(action.CanExecute([]));
        }
    }

    private sealed class Result(string path) : ISearchResult
    {
        public string Name => Path.GetFileName(path);
        public string FullPath => path;
        public string ContextDirectory => string.Empty;
        public bool IsDir { get; init; }
        public bool IsApplication => false;
        public bool Instant { get; init; }
        public bool IsInstantResult => Instant;
    }
}
