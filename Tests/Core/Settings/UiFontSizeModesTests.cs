namespace Lertaro.Core.Tests.Settings;

[TestClass]
public sealed class UiFontSizeModesTests
{
    [TestMethod]
    [DataRow(null, "Normal")]
    [DataRow("", "Normal")]
    [DataRow("Normal", "Normal")]
    [DataRow("Large", "Large")]
    [DataRow("large", "Large")]
    [DataRow("  LARGE  ", "Large")]
    [DataRow("Huge", "Normal")]
    public void Normalize_AcceptsOnlyTheTwoTiersAndFallsBackToNormal(string? value, string expected) =>
        Assert.AreEqual(expected, UiFontSizeModes.Normalize(value));

    [TestMethod]
    public void SettingsDefaultToNormalAndParsingNormalizesUnknownTiers()
    {
        Assert.AreEqual(UiFontSizeModes.Normal, new UserSettings().UiFontSize);
        Assert.AreEqual(UiFontSizeModes.Normal, UserSettings.TryParse("{}")!.UiFontSize);
        Assert.AreEqual(UiFontSizeModes.Large, UserSettings.TryParse("""{"UiFontSize":"Large"}""")!.UiFontSize);
        Assert.AreEqual(UiFontSizeModes.Large, UserSettings.TryParse("""{"UiFontSize":"large"}""")!.UiFontSize);
        Assert.AreEqual(UiFontSizeModes.Normal, UserSettings.TryParse("""{"UiFontSize":"Huge"}""")!.UiFontSize);
    }
}
