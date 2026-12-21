using Lertaro.PluginSdk.Services;

namespace Lertaro.Plugins.Files.Tests;

[TestClass]
[DoNotParallelize]
public sealed class FilesInlineSearchAdapterTests
{
    private const string WindowClass = "WinUIDesktopWin32WindowClass";
    private readonly FilesInlineSearchAdapter _adapter = new();

    [TestInitialize]
    public void Initialize() => PluginSettingsService.GetSettingFunc = null;

    [TestCleanup]
    public void Cleanup() => PluginSettingsService.GetSettingFunc = null;

    [TestMethod]
    [DataRow("FILES", true)]
    [DataRow("FilesHelper", false)]
    [DataRow("explorer", false)]
    [DataRow("", false)]
    public void CanRecognizeHost_RequiresExactProcessNameIgnoringCase(string process, bool expected) => Assert.AreEqual(expected, _adapter.CanRecognizeHost(0, WindowClass, process));

    [TestMethod]
    public void CanHandle_DisablingInlineSearchPreservesHostRecognition()
    {
        Assert.IsTrue(_adapter.CanHandle(0, WindowClass, "Files"));
        PluginSettingsService.GetSettingFunc = (plugin, key, fallback) =>
            plugin == "Lertaro.Plugins.Files" && key == "EnableInlineSearch" ? false : fallback;

        Assert.IsFalse(_adapter.CanHandle(0, WindowClass, "Files"));
        Assert.IsTrue(_adapter.CanRecognizeHost(0, WindowClass, "Files"));
    }
}
