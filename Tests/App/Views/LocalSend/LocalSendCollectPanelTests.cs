using System.Collections.Specialized;
using System.IO;
using System.Windows;
using Lertaro.App.ViewModels.LocalSend;
using Lertaro.App.Views.LocalSend;

namespace Lertaro.App.Tests.Views.LocalSend;

[TestClass]
public sealed class LocalSendCollectPanelTests
{
    [STATestMethod]
    public void TryAddClipboard_FilesAndFolderTakePriorityOverImageAndDeduplicate()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "original.jpg");
            File.WriteAllText(path, "original");
            var folder = directory.CreateSubdirectory("album");
            var data = new DataObject();
            data.SetFileDropList(new StringCollection { path, folder.FullName });
            data.SetData("GIF", "GIF89a"u8.ToArray(), false);
            using var vm = new LocalSendSendViewModel();

            Assert.IsTrue(LocalSendCollectPanel.TryAddClipboard(vm, data));
            Assert.IsTrue(LocalSendCollectPanel.TryAddClipboard(vm, data));
            Assert.HasCount(2, vm.CollectedItems);
            Assert.AreEqual(path, vm.CollectedItems[0].Path);
            Assert.IsNull(vm.CollectedItems[0].ImageBytes);
            Assert.IsTrue(vm.CollectedItems[1].IsFolder);
            Assert.AreEqual(folder.FullName, vm.CollectedItems[1].Path);
            Assert.AreEqual(0, vm.CurrentStep);
        }
        finally { directory.Delete(true); }
    }

    [STATestMethod]
    public void TryAddClipboard_UnavailablePathDoesNotHideImageFallback()
    {
        var data = new DataObject();
        data.SetFileDropList(new StringCollection { Path.Combine(Path.GetTempPath(), Path.GetRandomFileName()) });
        using var vm = new LocalSendSendViewModel();
        Assert.IsFalse(LocalSendCollectPanel.TryAddClipboard(vm, data));
        data.SetData("PNG", Convert.FromHexString("89504E470D0A1A0A"), false);
        Assert.IsTrue(LocalSendCollectPanel.TryAddClipboard(vm, data));
        Assert.IsNotNull(Assert.ContainsSingle(vm.CollectedItems).ImageBytes);
    }

    [STATestMethod]
    public void TryAddClipboard_RepeatedImagesHaveSeparateNamesAndReusableStreams()
    {
        var data = new DataObject();
        var bytes = Convert.FromBase64String("R0lGODlhAQABAIAAAAAAAP///ywAAAAAAQABAAACAUwAOw==");
        data.SetData("image/gif", bytes, false);
        using var vm = new LocalSendSendViewModel();
        Assert.IsTrue(LocalSendCollectPanel.TryAddClipboard(vm, data));
        Assert.IsTrue(LocalSendCollectPanel.TryAddClipboard(vm, data));
        bytes[0] = 0;
        Assert.IsTrue(vm.CanGoNextStep);
        Assert.AreNotEqual(vm.CollectedItems[0].DisplayName, vm.CollectedItems[1].DisplayName);
        vm.ProceedToStep1();
        var source = vm.TargetFiles[0].Expand(CancellationToken.None).Single();
        Assert.IsNull(source.File);
        Assert.EndsWith(".gif", source.Name);
        using var first = source.OpenRead();
        using var retry = source.OpenRead();
        Assert.AreEqual((int)'G', first.ReadByte());
        Assert.AreEqual((int)'G', retry.ReadByte());
        vm.ReturnToStep0();
        vm.RemoveCollectedItem(vm.CollectedItems[0]);
        vm.RemoveCollectedItem(vm.CollectedItems[0]);
        Assert.IsFalse(vm.CanGoNextStep);
    }
}
