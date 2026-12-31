namespace Lertaro.Core.Tests.Settings;

[TestClass]
public sealed class DefaultDisabledPluginsTests
{
    [TestMethod]
    public void FreshSettings_StartsWithAllDefaultDisabledPlugins()
    {
        var settings = new UserSettings();

        CollectionAssert.AreEqual(DefaultDisabledPlugins.Assemblies.ToList(), settings.DisabledPluginAssemblies);
    }

    [TestMethod]
    public void TryParse_ExistingProfile_KeepsItsCurrentPluginState()
    {
        const string legacy = """{"DisabledPluginAssemblies":[]}""";

        var settings = UserSettings.TryParse(legacy)!;
        Assert.IsEmpty(settings.DisabledPluginAssemblies);
    }

    [TestMethod]
    public void CorePlugins_AndDefaultDisabled_CoverEveryBuiltInPluginWithoutOverlap()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "AGENTS.md")))
            root = root.Parent;
        Assert.IsNotNull(root, "could not locate the repository root");

        var builtIn = Directory.EnumerateFiles(Path.Combine(root!.FullName, "Plugins"), "*.csproj", SearchOption.AllDirectories)
            .Select(File.ReadAllText)
            .SelectMany(text => System.Text.RegularExpressions.Regex.Matches(text, "<AssemblyName>([^<]+)</AssemblyName>").Select(m => m.Groups[1].Value))
            .Where(name => name.StartsWith("Lertaro.Plugins.", StringComparison.Ordinal))
            .Select(name => name + ".dll")
            .ToList();

        Assert.IsEmpty(CorePlugins.Assemblies.Intersect(DefaultDisabledPlugins.Assemblies, StringComparer.OrdinalIgnoreCase));
        CollectionAssert.AreEquivalent(builtIn, CorePlugins.Assemblies.Concat(DefaultDisabledPlugins.Assemblies).ToList());
        Assert.IsTrue(CorePlugins.IsCore("lertaro.plugins.coreextensions.DLL"));
        Assert.IsFalse(CorePlugins.IsCore("Lertaro.Plugins.Translator.dll"));
    }
}
