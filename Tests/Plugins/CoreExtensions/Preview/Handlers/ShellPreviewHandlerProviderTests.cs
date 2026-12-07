using Lertaro.Plugins.CoreExtensions.Preview.Handlers;

namespace Lertaro.Plugins.CoreExtensions.Tests.Preview.Handlers;

[TestClass]
public sealed class ShellPreviewHandlerProviderTests
{
    [TestMethod]
    [DataRow("sample.txt")]
    [DataRow("sample.TXT")]
    [DataRow("sample.cs")]
    [DataRow("sample.png")]
    [DataRow("sample.exe")]
    public void CanPreview_BuiltInFormats_AllowRegisteredSystemHandler(string path)
    {
        if (PreviewHandlerRegistry.FindHandlerClsid(Path.GetExtension(path)) == null)
            Assert.Inconclusive($"No system preview handler is installed for {Path.GetExtension(path)}.");

        Assert.IsTrue(new ShellPreviewHandlerProvider().CanPreview(path, isDir: false));
    }

    [TestMethod]
    [DataRow("", false)]
    [DataRow("file", false)]
    [DataRow("folder.txt", true)]
    [DataRow("file.lertaro-unregistered-preview-test", false)]
    public void CanPreview_UnsupportedInput_ReturnsFalse(string path, bool isDir)
        => Assert.IsFalse(new ShellPreviewHandlerProvider().CanPreview(path, isDir));
}
