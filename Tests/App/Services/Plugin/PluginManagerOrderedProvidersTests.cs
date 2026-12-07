using System.Windows;
using Lertaro.App.Helpers;
using Lertaro.App.Services.Plugin;
using Lertaro.App.Services.PluginManagerCore;
using Lertaro.App.ViewModels.Settings.Plugins;
using Lertaro.PluginSdk.Abstractions.Plugins.Preview;
using Lertaro.Plugins.CoreExtensions.Preview.Handlers;
using Lertaro.Plugins.CoreExtensions.Preview.Providers;

namespace Lertaro.App.Tests.Services.Plugin;

[TestClass]
public sealed class PluginManagerOrderedProvidersTests
{
    private readonly TextPreviewProvider _text = new();
    private readonly ShellPreviewHandlerProvider _shell = new();

    [TestMethod]
    [DataRow("sample.txt")]
    [DataRow("sample.TXT")]
    [DataRow("sample.cs")]
    [DataRow("sample.json")]
    [DataRow("sample.html")]
    [DataRow("sample.properties")]
    public void OrderFilePreviewProviders_DefaultKnownText_PrefersBuiltIn(string path)
    {
        var ordered = PluginManagerOrderedProviders.OrderFilePreviewProviders([_shell, _text], [], path);

        Assert.AreSame(_text, ordered.First());
    }

    [TestMethod]
    [DataRow("sample.rtf")]
    [DataRow("sample.pdf")]
    [DataRow("sample.docx")]
    [DataRow("sample.svg")]
    [DataRow("sample.unknown")]
    public void OrderFilePreviewProviders_DefaultOtherFormats_PrefersSystemOverTextHeuristic(string path)
    {
        var ordered = PluginManagerOrderedProviders.OrderFilePreviewProviders([_text, _shell], [], path);

        Assert.AreSame(_shell, ordered.First());
    }

    [TestMethod]
    public void OrderFilePreviewProviders_SettingsList_PlacesTextBeforeSystem()
        => Assert.AreSame(_text, PluginManagerOrderedProviders.OrderFilePreviewProviders([_shell, _text], []).First());

    [TestMethod]
    [DataRow("sample.png", typeof(ImagePreviewProvider))]
    [DataRow("sample.exe", typeof(PePreviewProvider))]
    [DataRow("sample.mp4", typeof(MediaPreviewProvider))]
    public void OrderFilePreviewProviders_DefaultSpecializedFormats_KeepBuiltInPreviews(string path, Type expectedType)
    {
        IFilePreviewProvider[] providers = [_shell, _text, new ImagePreviewProvider(), new PePreviewProvider(), new MediaPreviewProvider()];
        var ordered = PluginManagerOrderedProviders.OrderFilePreviewProviders(providers, [], path);

        Assert.IsInstanceOfType(ordered.First(p => p.CanPreview(path, false)), expectedType);
    }

    [TestMethod]
    [DataRow("sample.txt")]
    [DataRow("sample.png")]
    [DataRow("sample.exe")]
    public void OrderFilePreviewProviders_ExplicitSystemPreference_OverridesBuiltInDefaults(string path)
    {
        IFilePreviewProvider[] providers = [new ImagePreviewProvider(), new PePreviewProvider(), _text, _shell];
        var ordered = PluginManagerOrderedProviders.OrderFilePreviewProviders(providers, [Id(_shell)], path);

        Assert.AreSame(_shell, ordered.First());
    }

    [TestMethod]
    public void OrderFilePreviewProviders_ExplicitTextPreference_OverridesSystemForOtherFormats()
    {
        var ordered = PluginManagerOrderedProviders.OrderFilePreviewProviders([_shell, _text], [Id(_text)], "sample.rtf");

        Assert.AreSame(_text, ordered.First());
    }

    [TestMethod]
    public void OrderFilePreviewProviders_UnchangedPlugin_KeepsItsPriority()
    {
        var plugin = new ExistingPreviewProvider();
        var ordered = PluginManagerOrderedProviders.OrderFilePreviewProviders([_shell, _text, plugin], [], "sample.txt");

        CollectionAssert.AreEqual(new IFilePreviewProvider[] { plugin, _text, _shell }, ordered.ToArray());
    }

    private static string Id(IFilePreviewProvider provider) => PluginLoaderHelper.MakeId(
        ComponentFilter.GetDllName(provider), PluginComponentType.FilePreviewProvider, provider.GetType().Name);

    private sealed class ExistingPreviewProvider : IFilePreviewProvider
    {
        public string Name => "Existing preview";
        public int Priority => 8;
        public bool CanPreview(string path, bool isDir) => !isDir;
        public UIElement CreatePreview(string path, bool isDir) => throw new NotSupportedException();
    }
}
