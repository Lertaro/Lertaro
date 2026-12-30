using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using Lertaro.App.Views.Settings;

namespace Lertaro.App.Tests.Helpers.Visuals;

[TestClass]
[DoNotParallelize]
public sealed class TypographyTokenTests
{
    // WPF's pack scheme is registered by the Application type, and these tests run without one.
    public TypographyTokenTests() => _ = Application.ResourceAssembly;

    private static readonly Dictionary<string, double> ExpectedTokens = new()
    {
        ["FontSizeGlyphTiny"] = 7,
        ["FontSizeGlyphExtraSmall"] = 8,
        ["FontSizeGlyphSmall"] = 9,
        ["FontSizeCaptionSmall"] = 10,
        ["FontSizeCaption"] = 11,
        ["FontSizeBodySmall"] = 12,
        ["FontSizeBody"] = 13,
        ["FontSizeBodyLarge"] = 14,
        ["FontSizeSubtitle"] = 15,
        ["FontSizeTitleSmall"] = 16,
        ["FontSizeTitle"] = 18,
        ["FontSizeTitleLarge"] = 20,
        ["FontSizeHeadline"] = 22,
        ["FontSizeDisplaySmall"] = 24,
        ["FontSizeDisplayMedium"] = 28,
        ["FontSizeDisplay"] = 32,
        ["FontSizeDisplayLarge"] = 36,
    };

    [StaTestMethod]
    public void TypographyDictionaryDefinesTheWholeScale()
    {
        var tokens = LoadTypographyTokens();
        CollectionAssert.AreEquivalent(ExpectedTokens.Keys.ToList(), tokens.Keys.ToList());
        foreach (var (key, expected) in ExpectedTokens)
            Assert.AreEqual(expected, tokens[key], 0.001, key);
    }

    [StaTestMethod]
    public void AppXamlAndCodeResolveOnlyDefinedTokens()
    {
        var tokens = LoadTypographyTokens();
        var root = FindRepositoryRoot();
        var xamlRefs = new List<string>();
        var literalSizes = new List<string>();
        var comment = new Regex(@"<!--.*?-->", RegexOptions.Singleline);
        var tokenRef = new Regex(@"\{DynamicResource (FontSize\w+)\}");
        var literal = new Regex(@"FontSize=""[0-9]|Property=""FontSize""[^>]*?Value=""[0-9]");
        var roots = new[] { "App", "Plugins", "PluginSdk" };
        foreach (var folder in roots)
            foreach (var file in Directory.EnumerateFiles(Path.Combine(root, folder), "*.xaml", SearchOption.AllDirectories)
                         .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                                     && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")))
            {
                var text = File.ReadAllText(file);
                foreach (Match match in tokenRef.Matches(text)) xamlRefs.Add(match.Groups[1].Value);
                var withoutComments = comment.Replace(text, string.Empty);
                if (literal.IsMatch(withoutComments))
                    literalSizes.Add(Path.GetRelativePath(root, file));
            }

        Assert.IsEmpty(literalSizes, $"literal font sizes must use typography tokens: {string.Join(", ", literalSizes)}");
        CollectionAssert.IsSubsetOf(xamlRefs.Distinct().ToList(), tokens.Keys.ToList());
        Assert.HasCount(ExpectedTokens.Count, xamlRefs.Distinct().ToList(), "every token should be referenced by the UI");

        var codeRef = new Regex(@"ResolveFontSize\(""(FontSize\w+)""");
        var codeRefs = Directory.EnumerateFiles(Path.Combine(root, "App"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                        && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .SelectMany(file => codeRef.Matches(File.ReadAllText(file)).Select(m => m.Groups[1].Value))
            .Distinct()
            .ToList();
        CollectionAssert.IsSubsetOf(codeRefs, tokens.Keys.ToList());
    }

    [StaTestMethod]
    public void StylesDictionaryResolvesTypographyTokens()
    {
        var styles = new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/Lertaro.App;component/Resources/Styles.xaml", UriKind.Absolute)
        };
        Assert.AreEqual(13.0, styles["FontSizeBody"]);
        Assert.AreEqual(11.0, styles["FontSizeCaption"]);
    }

    [StaTestMethod]
    public void ThemeCardTextIsNotCachedButTheShadowedThumbnailIs()
    {
        var page = new AppearanceSettingsPage();
        var listStyle = (Style)page.Resources["ThemeCardListBox"];
        Assert.IsFalse(
            listStyle.Setters.OfType<Setter>().Any(setter => setter.Property == UIElement.CacheModeProperty),
            "caching the list would rasterise the theme-name labels");

        var template = new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/Lertaro.App;component/Views/Settings/AppearanceThemeCardTemplate.xaml", UriKind.Absolute)
        };
        var wrapperStyle = (Style)template["PreviewCardShadowWrapperStyle"];
        var cacheSetter = wrapperStyle.Setters.OfType<Setter>().Single(setter => setter.Property == UIElement.CacheModeProperty);
        Assert.IsInstanceOfType<BitmapCache>(cacheSetter.Value);
    }

    private static Dictionary<string, double> LoadTypographyTokens()
    {
        var dictionary = new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/Lertaro.App;component/Resources/Styles/Tokens/Typography.xaml", UriKind.Absolute)
        };
        return dictionary.Keys.Cast<string>()
            .Where(key => key.StartsWith("FontSize", StringComparison.Ordinal))
            .ToDictionary(key => key, key => (double)dictionary[key]);
    }

    private static string FindRepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "AGENTS.md"))) dir = dir.Parent;
        Assert.IsNotNull(dir, "could not locate the repository root");
        return dir.FullName;
    }
}
