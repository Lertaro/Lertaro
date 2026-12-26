namespace Lertaro.Plugins.Everything.Tests;

[TestClass]
public sealed class ConfigurationTests
{
    [TestMethod]
    public void Create_AllOptionsAreTranslatedAndSearchIsOptIn()
    {
        var plugin = new EverythingPlugin();
        var tabs = plugin.GetConfigSchema().Fields;
        var fields = tabs.SelectMany(tab => tab.SubFields!).ToList();
        Assert.AreEqual(false, fields.Single(f => f.Key == "EnableSearch").DefaultValue);
        var keys = tabs.Concat(fields).SelectMany(f => new[] { f.LabelKey, f.DescriptionKey })
            .Concat(fields.SelectMany(f => f.ChoiceOptions ?? []).Select(c => c.LabelKey))
            .Where(key => key.Length > 0).Append("Everything_PluginName").Append("Everything_PluginDesc").ToArray();
        var english = plugin.GetTranslations("en-US");
        Assert.HasCount(7, plugin.SupportedCultures);
        foreach (var culture in plugin.SupportedCultures)
        {
            var strings = plugin.GetTranslations(culture);
            CollectionAssert.AreEquivalent(english.Keys.ToArray(), strings.Keys.ToArray());
            foreach (var key in keys)
                Assert.IsFalse(string.IsNullOrWhiteSpace(strings[key]), $"{culture} {key}");
            foreach (var value in strings.Values)
                _ = string.Format(value, DateTime.UnixEpoch, 1, 2, 3);
        }
    }
}
