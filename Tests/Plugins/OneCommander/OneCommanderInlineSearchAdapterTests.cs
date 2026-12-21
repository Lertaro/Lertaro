using Lertaro.PluginSdk.Services;

namespace Lertaro.Plugins.OneCommander.Tests;

[TestClass]
[DoNotParallelize]
public sealed class OneCommanderInlineSearchAdapterTests
{
    private const string WindowClass = "HwndWrapper[OneCommander.exe;;]";
    private readonly OneCommanderInlineSearchAdapter _adapter = new();

    [TestInitialize]
    public void Initialize() => PluginSettingsService.GetSettingFunc = null;

    [TestCleanup]
    public void Cleanup() => PluginSettingsService.GetSettingFunc = null;

    [TestMethod]
    [DataRow("ONECOMMANDER", true)]
    [DataRow("OneCommanderHelper", false)]
    [DataRow("explorer", false)]
    [DataRow("", false)]
    public void CanRecognizeHost_RequiresExactProcessNameIgnoringCase(string process, bool expected) => Assert.AreEqual(expected, _adapter.CanRecognizeHost(0, WindowClass, process));

    [TestMethod]
    public void CanHandle_DisablingInlineSearchPreservesHostRecognition()
    {
        Assert.IsTrue(_adapter.CanHandle(0, WindowClass, "OneCommander"));
        PluginSettingsService.GetSettingFunc = (plugin, key, fallback) =>
            plugin == "Lertaro.Plugins.OneCommander" && key == "EnableInlineSearch" ? false : fallback;

        Assert.IsFalse(_adapter.CanHandle(0, WindowClass, "OneCommander"));
        Assert.IsTrue(_adapter.CanRecognizeHost(0, WindowClass, "OneCommander"));
    }
}
