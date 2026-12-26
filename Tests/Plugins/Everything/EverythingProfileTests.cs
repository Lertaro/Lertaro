namespace Lertaro.Plugins.Everything.Tests;

[TestClass]
public sealed class EverythingProfileTests
{
    [TestMethod]
    public void Parse_OnlyKeepsRecognizedBooleanPreferences()
    {
        using var text = new StringReader("alpha_instance=0\ninstance_name=\nmatch_case=1\nmatch_path=0\nindex_size=unknown\nother=1");
        var profile = EverythingProfile.Parse(text, DateTime.UnixEpoch);
        Assert.IsNotNull(profile);
        Assert.IsNull(profile.Instance);
        Assert.AreEqual(DateTime.UnixEpoch, profile.Saved);
        Assert.IsTrue(profile.Flag("match_case"));
        Assert.IsFalse(profile.Flag("match_path"));
        Assert.IsNull(profile.Flag("index_size"));
        Assert.HasCount(2, profile.Flags);
    }

    [TestMethod]
    [DataRow("match_case=1")]
    [DataRow("alpha_instance=1\nmatch_case=1")]
    public void Parse_AlphaPreferencesBelongToNamedInstance(string input)
    {
        using var text = new StringReader(input);
        Assert.AreEqual("1.5a", EverythingProfile.Parse(text, default)?.Instance);
    }

    [TestMethod]
    [DataRow("alpha_instance=0\nmatch_path=1\ninstance_name=other")]
    [DataRow("alpha_instance=invalid\nmatch_path=1")]
    [DataRow("unknown=1")]
    public void Parse_IgnoresOtherOrUnusableProfiles(string input)
    {
        using var text = new StringReader(input);
        Assert.IsNull(EverythingProfile.Parse(text, default));
    }
}
