using Lertaro.App.Views.SpaceAnalyzer;
using Lertaro.Core.IndexV2.Space;
using CheckBox = System.Windows.Controls.CheckBox;

namespace Lertaro.App.Tests.Views.SpaceAnalyzer;

[TestClass]
public sealed class SpaceAnalyzerSizeOnDiskToggleTests
{
    private static SpaceIndexEntry Directory(string path) => new(path, path, 0, true, false);

    [StaTestMethod]
    public void ApplyHomeEntries_OnlyUnsupportedSources_DisablesActiveToggle()
    {
        var checkBox = new CheckBox { IsChecked = true };
        var toggle = new SpaceAnalyzerSizeOnDiskToggle(checkBox);

        var disabled = toggle.ApplyHomeEntries([Directory(@"\\server\share")]);

        Assert.IsTrue(disabled);
        Assert.IsFalse(checkBox.IsChecked == true);
    }

    [StaTestMethod]
    public void ApplyHomeEntries_UnsupportedSources_LeavesInactiveToggleAlone()
    {
        var checkBox = new CheckBox { IsChecked = false };
        var toggle = new SpaceAnalyzerSizeOnDiskToggle(checkBox);

        var disabled = toggle.ApplyHomeEntries([Directory(@"\\server\share")]);

        Assert.IsFalse(disabled);
        Assert.IsFalse(checkBox.IsChecked == true);
    }

    [StaTestMethod]
    public void Update_UnsupportedLocation_DisablesToggleAndShowsUnsupportedHint()
    {
        var checkBox = new CheckBox { IsChecked = true };
        var toggle = new SpaceAnalyzerSizeOnDiskToggle(checkBox);

        toggle.ApplyLocation(@"\\server\share");
        toggle.DisableIfUnsupported();
        toggle.Update(loading: false);

        Assert.IsFalse(checkBox.IsEnabled);
        Assert.IsFalse(checkBox.IsChecked == true);
        Assert.AreEqual("[Space_AllocationUnsupported]", checkBox.ToolTip);
    }

    [StaTestMethod]
    public void Update_WhileLoading_DisablesToggleAndKeepsSupportedHint()
    {
        var checkBox = new CheckBox();
        var toggle = new SpaceAnalyzerSizeOnDiskToggle(checkBox);

        toggle.Update(loading: true);

        Assert.IsFalse(checkBox.IsEnabled);
        Assert.AreEqual("[Space_AllocationHint]", checkBox.ToolTip);

        toggle.Update(loading: false);
        Assert.IsTrue(checkBox.IsEnabled);
    }
}
