using Lertaro.App.ViewModels.Settings.General;
using Lertaro.Core;

namespace Lertaro.App.Tests.ViewModels.Settings.General;

[TestClass]
public sealed class UiFontSettingsViewModelTests
{
    [TestMethod]
    public void FontSizeDefaultsToNormalAndOffersBothTiers()
    {
        var vm = new UiFontSettingsViewModel(new UserSettings());

        Assert.AreEqual(UiFontSizeModes.Normal, vm.UiFontSize);
        CollectionAssert.AreEqual(
            new[] { UiFontSizeModes.Normal, UiFontSizeModes.Large },
            vm.FontSizeOptions.Select(option => option.Value).ToList());
        Assert.IsTrue(vm.FontSizeOptions.All(option => !string.IsNullOrWhiteSpace(option.Label)));
    }

    [TestMethod]
    public void UnknownStoredFontSizeDisplaysAsNormal()
    {
        var vm = new UiFontSettingsViewModel(new UserSettings { UiFontSize = "Huge" });

        Assert.AreEqual(UiFontSizeModes.Normal, vm.UiFontSize);
    }
}
