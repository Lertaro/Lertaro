using Lertaro.App.ViewModels.Settings.NetworkDrive;
using Lertaro.Core;
using Lertaro.Core.Services.Search;

namespace Lertaro.App.Tests.ViewModels.Settings.NetworkDrive;

[TestClass]
public sealed class NetworkDriveApplyHelperTests
{
    private readonly SearchService _service = new();
    private NetworkDriveSettingsViewModel _vm = null!;
    private readonly UserSettings _settings = new()
    {
        NetworkDrives = [new() { Id = "share", RefreshMode = "Hourly" }],
        WslSettings = [new() { Id = "Ubuntu", RefreshMode = "Daily" }],
        FolderIndexes = [new() { Path = @"C:\Lertaro-Missing-Folder", RefreshMode = "15Minutes" }]
    };

    [TestInitialize]
    public void Initialize() => _vm = new(_service, () => { });

    [TestCleanup]
    public void Cleanup()
    {
        _vm.Cleanup();
        _service.Dispose();
    }

    [TestMethod]
    public void UneditedPage_DoesNotWriteBackIncompleteRows()
    {
        _vm.NetworkDrives.Add(new() { Id = "share", IsEnabled = false });

        NetworkDriveApplyHelper.ApplyPendingEdits(_vm, _settings);

        Assert.AreEqual("Hourly", Assert.ContainsSingle(_settings.NetworkDrives).RefreshMode);
        Assert.AreEqual("Daily", Assert.ContainsSingle(_settings.WslSettings).RefreshMode);
        Assert.AreEqual("15Minutes", Assert.ContainsSingle(_settings.FolderIndexes).RefreshMode);
    }

    [TestMethod]
    public void PartialRefresh_AddingFolderPreservesUnreportedSources()
    {
        _vm.FolderIndexes.Add(new() { Path = @"C:\New", IsEnabled = true });
        _vm.HasPendingEdits = true;

        NetworkDriveApplyHelper.ApplyPendingEdits(_vm, _settings);

        Assert.AreEqual("share", Assert.ContainsSingle(_settings.NetworkDrives).Id);
        Assert.AreEqual("Ubuntu", Assert.ContainsSingle(_settings.WslSettings).Id);
        CollectionAssert.AreEquivalent(new[] { @"C:\New", @"C:\Lertaro-Missing-Folder" },
            _settings.FolderIndexes.Select(f => f.Path).ToArray());
    }

    [TestMethod]
    public void EditedRows_ReplaceOrRemoveMatchingSavedSelections()
    {
        _vm.NetworkDrives.Add(new() { Id = "SHARE", IsEnabled = true, RefreshMode = "Daily" });
        _vm.WslDrives.Add(new() { Id = "ubuntu", IsEnabled = false });
        _vm.FolderIndexes.Add(new() { Path = _settings.FolderIndexes[0].Path, IsEnabled = false });
        _vm.HasPendingEdits = true;

        NetworkDriveApplyHelper.ApplyPendingEdits(_vm, _settings);

        Assert.AreEqual("Daily", Assert.ContainsSingle(_settings.NetworkDrives).RefreshMode);
        Assert.IsEmpty(_settings.WslSettings);
        Assert.IsEmpty(_settings.FolderIndexes);
    }

    [TestMethod]
    public void OfflineFolder_RemainsSelectedWhenDriveIsUnchecked()
    {
        var path = _settings.FolderIndexes[0].Path;
        _settings.FolderIndexes[0].Path += '\\';
        var configured = NetworkDriveRefreshCoordinator.GetConfiguredFolders(_settings.FolderIndexes);
        NetworkDriveRowSyncHelper.RebuildRows(_vm, _service, () => { }, [], [], [], [], [path],
            new(), new(), [], new(), new(), configured);
        var row = Assert.ContainsSingle(_vm.FolderIndexes);
        Assert.IsFalse(row.IsPresent);
        Assert.IsTrue(row.IsEnabled);
        _vm.NetworkDrives.Add(new() { Id = "share", IsEnabled = false });
        _vm.HasPendingEdits = true;

        NetworkDriveApplyHelper.ApplyPendingEdits(_vm, _settings);

        Assert.IsEmpty(_settings.NetworkDrives);
        Assert.AreEqual("15Minutes", Assert.ContainsSingle(_settings.FolderIndexes).RefreshMode);
    }
}
