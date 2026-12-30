using Lertaro.PluginSdk.Abstractions.Plugins.WindowAdapters;

namespace Lertaro.Plugins.Tessoa.Tests;

[TestClass]
public sealed class TessoaDialogAdapterTests
{
    [TestMethod]
    public void OnlyClaimsPickerWindowsOfTheTessoaProcess()
    {
        var adapter = new TessoaDialogAdapter();
        Assert.IsFalse(adapter.CanHandle(0, "tessoa.picker", "tessoa"));
        Assert.IsFalse(adapter.CanHandle(1, "Window Class", "tessoa"));
        Assert.IsFalse(adapter.CanHandle(1, "tessoa.picker", "explorer"));
        Assert.IsFalse(adapter.CanHandle(1, "Tessoa.Picker", "tessoa"));
    }

    [TestMethod]
    public void InvalidHandlesAreDeclinedWithoutLaunching()
    {
        var adapter = new TessoaDialogAdapter();
        Assert.IsNull(adapter.GetCurrentPath(0));
        Assert.IsFalse(adapter.NavigateTo(0, @"C:\"));
        Assert.IsFalse(adapter.GetDockBounds(0, out _));
        Assert.IsFalse(adapter.RestoreFocus(0));
    }

    [TestMethod]
    public void OpenSaveDialogAcceptsFilesAndFolders()
    {
        IFileDialogAdapter adapter = new TessoaDialogAdapter();
        Assert.IsFalse(adapter.TargetIsFolderOnly);
    }
}
