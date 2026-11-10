using System.Windows.Media;
using Lertaro.PluginSdk.Abstractions;
using Lertaro.PluginSdk.Helpers;
using Lertaro.PluginSdk.Services;
using Lertaro.Plugins.CoreExtensions.Models;
using Lertaro.Plugins.CoreExtensions.Providers.Filters;
using Lertaro.Plugins.CoreExtensions.Providers.QueryTokens;

namespace Lertaro.Plugins.CoreExtensions.Tests.Providers.Filters;

[TestClass]
[DoNotParallelize]
public sealed class TypeFilterProviderTests
{
    [TestInitialize]
    [TestCleanup]
    public void ResetSettings() => PluginSettingsService.GetSettingFunc = null;

    private sealed class FakeResult : ISearchResult
    {
        public string Name { get; init; } = "";
        public string FullPath { get; init; } = "";
        public string ContextDirectory { get; init; } = "";
        public bool IsDir { get; init; }
        public bool IsApplication { get; init; }
        public string? InstantActionArgument { get; init; }
        public bool IsInstantResult { get; init; }
    }

    // A row type that only implements what ISearchResult requires, the way a plugin written before
    // IsInstantResult existed does: it gets the interface's default.
    private sealed class SdkOnlyResult : ISearchResult
    {
        public string Name { get; init; } = "";
        public string FullPath { get; init; } = "";
        public string ContextDirectory { get; init; } = "";
        public bool IsDir { get; init; }
        public bool IsApplication { get; init; }
    }

    private static Func<ISearchResult, bool> GetPredicate(string id)
    {
        var provider = new TypeFilterProvider();
        var group = provider.GetFilterGroups().Single();
        return group.Items.Single(i => i.Id == id).MatchPredicate;
    }

    [TestMethod]
    public void TypeFolder_Directory_IsIncluded() => Assert.IsTrue(GetPredicate("Type_Folder")(new FakeResult { IsDir = true }));

    [TestMethod]
    public void TypeFolder_ApplicationFlaggedDirectory_IsExcluded() => Assert.IsFalse(GetPredicate("Type_Folder")(new FakeResult { IsDir = true, IsApplication = true }));

    [TestMethod]
    public void TypeFile_RegularFile_IsIncluded() => Assert.IsTrue(GetPredicate("Type_File")(new FakeResult { FullPath = @"D:\report.txt" }));

    // The rows below are shaped the way the host builds them, because the Files tab's predicate is asked about
    // every row on the quick window's list, not only the index's (SearchResultMapper.BuildQuickResults filters
    // the instant pass and the ranked candidates with it), and the full window's sidebar counts with it too.

    // An index file, and the history, Windows Recent and favorite rows for one: a rooted path,
    // not an application, not an instant result.
    [TestMethod]
    public void TypeFile_IndexFile_IsIncluded() => Assert.IsTrue(GetPredicate("Type_File")(new FakeResult { FullPath = @"C:\Users\me\Documents\plan.docx" }));

    [TestMethod]
    public void TypeFile_FileOnANetworkShare_IsIncluded() => Assert.IsTrue(GetPredicate("Type_File")(new FakeResult { FullPath = @"\\nas\share\plan.docx" }));

    [TestMethod]
    public void TypeFile_ExtendedLengthPath_IsIncluded() => Assert.IsTrue(GetPredicate("Type_File")(new FakeResult { FullPath = @"\\?\C:\Users\me\Documents\plan.docx" }));

    // A shortcut the index, history, a favorite or Recent found is a file: the Files tab keeps it whatever it
    // points at, while the narrower tabs file it by its target.
    [TestMethod]
    [DataRow(@"C:\Users\me\Desktop\Notepad++.lnk")]
    [DataRow(@"C:\Users\me\Favorites\Docs.url")]
    [DataRow(@"C:\Users\me\Desktop\Tool.appref-ms")]
    public void TypeFile_IndexShortcut_IsIncluded(string path) => Assert.IsTrue(GetPredicate("Type_File")(new FakeResult { FullPath = path }));

    [TestMethod]
    public void TypeFile_IndexFolder_IsExcluded() => Assert.IsFalse(GetPredicate("Type_File")(new FakeResult { FullPath = @"C:\Users\me\Documents", IsDir = true }));

    // StartMenuAppItemProvider's row: ResultKind "Application", and SearchableItemMapper keeps its ActionArgument
    // (the Start Menu .lnk) as both the path and the instant argument. Application history rows look the same.
    [TestMethod]
    public void TypeFile_StartMenuApplication_IsExcluded()
    {
        const string lnk = @"C:\ProgramData\Microsoft\Windows\Start Menu\Programs\Notepad++.lnk";
        Assert.IsFalse(GetPredicate("Type_File")(new FakeResult { FullPath = lnk, IsApplication = true, InstantActionArgument = lnk }));
    }

    // SystemSettingsItemProvider sets no ResultKind and no ActionArgument, so SearchableItemMapper maps the row
    // to "InstantResult" with the placeholder path and an empty instant argument (which reads back as null).
    [TestMethod]
    public void TypeFile_SystemSettingsRow_IsExcluded() => Assert.IsFalse(GetPredicate("Type_File")(
        new FakeResult { Name = "蓝牙和其他设备", FullPath = "__SEARCHABLE_ITEM__:SystemSettingsItemProvider:蓝牙和其他设备", IsInstantResult = true }));

    // Any other searchable-item provider's row without a ResultKind gets the same placeholder shape.
    [TestMethod]
    public void TypeFile_OtherCatalogRow_IsExcluded() => Assert.IsFalse(GetPredicate("Type_File")(
        new FakeResult { FullPath = "__SEARCHABLE_ITEM__:SomeCatalogProvider:Entry", InstantActionArgument = "https://example.com/entry", IsInstantResult = true }));

    // A calculator answer: PluginSearchResultMapper gives a non-file instant row a placeholder path.
    [TestMethod]
    public void TypeFile_CalculatorInstantResult_IsExcluded() => Assert.IsFalse(GetPredicate("Type_File")(
        new FakeResult { Name = "4", FullPath = "__INSTANT_RESULT__:Calculator:4", InstantActionArgument = "4", IsInstantResult = true }));

    // The process and window lists hand the mapper "path:<exe>" as their icon, and the mapper uses that icon
    // path as the row's FullPath. The row is about the process or the window, not the .exe file -- under Files
    // and under Applications alike.
    private static FakeResult ExeIconRow(string action) =>
        new() { FullPath = @"C:\Program Files\Google\Chrome\Application\chrome.exe", InstantActionArgument = action, IsInstantResult = true };

    [TestMethod]
    [DataRow("kill:4321")]
    [DataRow("activatewindow:132456")]
    public void TypeFile_InstantRowBorrowingAnExeForItsIcon_IsExcluded(string action) => Assert.IsFalse(GetPredicate("Type_File")(ExeIconRow(action)));

    [TestMethod]
    [DataRow("kill:4321")]
    [DataRow("activatewindow:132456")]
    public void TypeApp_InstantRowBorrowingAnExeForItsIcon_IsExcluded(string action) => Assert.IsFalse(GetPredicate("Type_App")(ExeIconRow(action)));

    // FlowInstantResultProvider's installed-plugin row: ActionType "None" and no ActionArgument. When its icon
    // cannot be loaded as a bitmap it falls back to "path:<icon>", which the mapper puts in FullPath, so the row
    // carries an ordinary-looking .png path and nothing else that tells it apart from an index image.
    private static FakeResult FlowIconFallbackRow() =>
        new() { Name = "Everything v1.0", FullPath = @"C:\Users\me\AppData\Roaming\FlowLauncher\Plugins\Everything\Images\icon.png", IsInstantResult = true };

    [TestMethod]
    public void TypeFile_FlowPluginRowWithAFallbackIconPath_IsExcluded() => Assert.IsFalse(GetPredicate("Type_File")(FlowIconFallbackRow()));

    [TestMethod]
    public void TypeImage_FlowPluginRowWithAFallbackIconPath_IsExcluded() => Assert.IsFalse(GetPredicate("Type_Image")(FlowIconFallbackRow()));

    // An instant row whose Execute target is a file on disk is mapped as ResultKind "File", not as an instant
    // result, with the target as both its path and its instant argument: a real file, for Files and for the
    // narrower tab its extension names.
    private static FakeResult InstantRealFileRow() => new() { FullPath = @"D:\notes\todo.txt", InstantActionArgument = @"D:\notes\todo.txt" };

    [TestMethod]
    public void TypeFile_InstantRowThatIsARealFile_IsIncluded() => Assert.IsTrue(GetPredicate("Type_File")(InstantRealFileRow()));

    [TestMethod]
    public void TypeDoc_InstantRowThatIsARealFile_IsIncluded() => Assert.IsTrue(GetPredicate("Type_Doc")(InstantRealFileRow()));

    [TestMethod]
    public void TypeFile_FlowPreviewRow_IsExcluded() => Assert.IsFalse(GetPredicate("Type_File")(
        new FakeResult { FullPath = "flow-preview:some-plugin:item", InstantActionArgument = "flow-preview:some-plugin:item", IsInstantResult = true }));

    [TestMethod]
    public void TypeFile_PluginSearchAction_IsExcluded() => Assert.IsFalse(GetPredicate("Type_File")(new FakeResult { Name = "Translate", FullPath = "__PLUGIN_ACTION__:7" }));

    [TestMethod]
    public void TypeFile_SectionHeader_IsExcluded() => Assert.IsFalse(GetPredicate("Type_File")(new FakeResult { Name = "Actions", FullPath = "__SECTION_HEADER__" }));

    // FavoriteSearchHelper builds a web-address favorite as a "File" row whose path is the URL itself.
    [TestMethod]
    public void TypeFile_WebAddressFavorite_IsExcluded() => Assert.IsFalse(GetPredicate("Type_File")(new FakeResult { FullPath = "https://example.com/" }));

    // The same favorite under the narrow tabs: a host suffix is not an extension.
    [TestMethod]
    public void TypeApp_WebAddressFavorite_IsExcluded() => Assert.IsFalse(GetPredicate("Type_App")(new FakeResult { FullPath = "https://github.com" }));

    [TestMethod]
    public void TypeImage_WebAddressFavorite_IsExcluded() => Assert.IsFalse(GetPredicate("Type_Image")(new FakeResult { FullPath = "https://claude.ai" }));

    // A row that does not implement IsInstantResult reads the interface's default, which must leave a rooted
    // file where it was before the member existed.
    [TestMethod]
    public void TypeFile_RowWithoutIsInstantResult_IsIncluded() => Assert.IsTrue(GetPredicate("Type_File")(new SdkOnlyResult { FullPath = @"D:\notes\plan.docx" }));

    [TestMethod]
    public void TypeDoc_RowWithoutIsInstantResult_IsIncluded() => Assert.IsTrue(GetPredicate("Type_Doc")(new SdkOnlyResult { FullPath = @"D:\notes\plan.docx" }));

    // SearchableItemMapper's settings row is an instant result with a placeholder path, and Settings is the one tab
    // that files instant rows: the placeholder names the system settings provider.
    [TestMethod]
    public void TypeSettings_SystemSettingsRow_IsIncluded() => Assert.IsTrue(GetPredicate("Type_Settings")(
        new FakeResult { Name = "蓝牙和其他设备", FullPath = "__SEARCHABLE_ITEM__:SystemSettingsItemProvider:蓝牙和其他设备", IsInstantResult = true }));

    [TestMethod]
    [DataRow("SystemSettingsItemProvider", true)]
    [DataRow("OtherProvider", false)]
    [DataRow("OtherSystemSettingsItemProvider", false)]
    public void TypeSettings_UsesTheProviderFieldEvenWhenTheTitlesMatch(string provider, bool included)
    {
        var row = new FakeResult { FullPath = $"__SEARCHABLE_ITEM__:{provider}:SystemSettings.exe", IsInstantResult = true };
        Assert.AreEqual(included, GetPredicate("Type_Settings")(row));
    }

    // A process row for the Settings app borrows SystemSettings.exe as its icon; it is a process, not a setting.
    [TestMethod]
    public void TypeSettings_ProcessRowBorrowingTheSettingsExeForItsIcon_IsExcluded() => Assert.IsFalse(GetPredicate("Type_Settings")(
        new FakeResult { FullPath = @"C:\Windows\ImmersiveControlPanel\SystemSettings.exe", InstantActionArgument = "kill:4321", IsInstantResult = true }));

    // Instant rows with a vector icon get the placeholder __INSTANT_RESULT__:{provider}:{title}, so the title's
    // last dot reads as an extension. WebUrlInstantProvider for "github.com": ".com" is in the application table.
    [TestMethod]
    [DataRow("https://github.com")]
    [DataRow("http://github.com")]
    [DataRow("ping github.com")]
    public void TypeApp_WebAddressInstantRow_IsExcluded(string title) => Assert.IsFalse(GetPredicate("Type_App")(
        new FakeResult { Name = title, FullPath = "__INSTANT_RESULT__:Web Address:" + title, InstantActionArgument = title, IsInstantResult = true }));

    // "claude.ai": ".ai" is in the image table.
    [TestMethod]
    public void TypeImage_WebAddressInstantRow_IsExcluded() => Assert.IsFalse(GetPredicate("Type_Image")(
        new FakeResult { Name = "https://claude.ai", FullPath = "__INSTANT_RESULT__:Web Address:https://claude.ai", IsInstantResult = true }));

    // WebSearchInstantProvider's "Search with {0}: {1}" for the query "notes.txt".
    [TestMethod]
    public void TypeDoc_WebSearchInstantRow_IsExcluded() => Assert.IsFalse(GetPredicate("Type_Doc")(
        new FakeResult { Name = "Search with Google: notes.txt", FullPath = "__INSTANT_RESULT__:Web Search:Search with Google: notes.txt", IsInstantResult = true }));

    // A content-search hit on a UNC share. The mapper does not probe UNC or WSL targets, but a full-search file
    // provider's items are files by contract, so it maps the hit as a "File" row with the share path.
    [TestMethod]
    public void UncContentHit_IsListedUnderFilesAndDocuments()
    {
        var row = new FakeResult { Name = "report.pdf", FullPath = @"\\nas\share\report.pdf", InstantActionArgument = @"\\nas\share\report.pdf" };
        Assert.IsTrue(GetPredicate("Type_File")(row));
        Assert.IsTrue(GetPredicate("Type_Doc")(row));
    }

    // Settings files an instant row only when it is a searchable item: a web search whose text names the Settings
    // app is not a setting.
    [TestMethod]
    [DataRow("Search with Google: SystemSettings.exe")]
    [DataRow("Search with Google: immersivecontrolpanel")]
    public void TypeSettings_InstantRowWhoseTitleNamesTheSettingsApp_IsExcluded(string title) => Assert.IsFalse(GetPredicate("Type_Settings")(
        new FakeResult { Name = title, FullPath = "__INSTANT_RESULT__:Web Search:" + title, IsInstantResult = true }));

    [TestMethod]
    public void TypeFile_NarrowsTheCandidateBudgetBeforeTakingThePage()
    {
        var item = new TypeFilterProvider().GetFilterGroups().Single().Items.Single(row => row.Id == "Type_File");
        var candidates = Enumerable.Range(0, 204)
            .Select(i => new FakeResult { FullPath = $@"D:\report{i}", IsDir = true })
            .Append(new FakeResult { FullPath = @"D:\report.txt" });

        var page = candidates.Where(row => SearchCategoryClassifier.Matches(
            item.Category ?? SearchCategoryFilter.All, row.FullPath, row.IsDir)).Take(204);
        var files = page.Where(item.MatchPredicate).ToList();

        Assert.AreEqual(@"D:\report.txt", Assert.ContainsSingle(files).FullPath);
    }

    [TestMethod]
    public void TypeDoc_TxtExtension_IsIncluded() => Assert.IsTrue(GetPredicate("Type_Doc")(new FakeResult { FullPath = @"C:\a.txt" }));

    [TestMethod]
    public void TypeDoc_ExtensionMatchIsCaseInsensitive() => Assert.IsTrue(GetPredicate("Type_Doc")(new FakeResult { FullPath = @"C:\a.TXT" }));

    [TestMethod]
    public void TypeImage_JpgExtension_IsIncluded() => Assert.IsTrue(GetPredicate("Type_Image")(new FakeResult { FullPath = @"C:\photo.jpg" }));

    [TestMethod]
    public void TypeImage_TxtExtension_IsExcluded() => Assert.IsFalse(GetPredicate("Type_Image")(new FakeResult { FullPath = @"C:\a.txt" }));

    [TestMethod]
    public void TypeVideo_Mp4Extension_IsIncluded() => Assert.IsTrue(GetPredicate("Type_Video")(new FakeResult { FullPath = @"C:\clip.mp4" }));

    [TestMethod]
    public void GetFilterGroups_DisabledBuiltInFilter_IsOmitted()
    {
        PluginSettingsService.GetSettingFunc = (pluginId, key, fallback) =>
            key == TypeFilterProvider.ImageFilterEnabledKey ? false : fallback;

        var ids = new TypeFilterProvider().GetFilterGroups().Single().Items.Select(i => i.Id).ToList();

        Assert.DoesNotContain("Type_Image", ids);
        Assert.Contains("Type_Doc", ids);
        Assert.Contains("Type_Video", ids);
    }

    [TestMethod]
    public void GetFilterGroups_CustomFilter_ExpandsRuleAndKeepsIcon()
    {
        PluginSettingsService.GetSettingFunc = (pluginId, key, fallback) => key == CustomFilterQueryTokenProvider.SettingKey
            ? new List<CustomFilterItem>
            {
                new() { Keyword = "executables", Rule = "*.ps1; *.exe", Icon = "M1 2", ShowAsRow = true }
            }
            : fallback;

        var items = new TypeFilterProvider().GetFilterGroups().Single().Items;
        var item = items.Single(i => i.Id == "Type_Custom_0");

        Assert.AreEqual("executables", item.DisplayName);
        Assert.AreEqual("M1 2", item.IconData);
        Assert.IsTrue(item.MatchPredicate(new FakeResult { Name = "build.ps1" }));
        Assert.IsTrue(item.MatchPredicate(new FakeResult { Name = "tool.exe" }));
        Assert.IsFalse(item.MatchPredicate(new FakeResult { Name = "readme.txt" }));
    }

    [TestMethod]
    public void GetFilterGroups_CustomFilterReference_UsesDisabledQueryFilter()
    {
        PluginSettingsService.GetSettingFunc = (pluginId, key, fallback) => key switch
        {
            // The rule reference uses the same trigger character the query tokens use (see
            // CustomFilterQueryTokenProvider.GetConfiguredPrefix, which reads the host's
            // SearchSyntaxService), so with no host wired in this test the default backslash applies.
            CustomFilterQueryTokenProvider.SettingKey => new List<CustomFilterItem>
            {
                new() { Keyword = "executables", Rule = @"\scripts; *.exe", ShowAsRow = true },
                // The referenced entry is disabled on purpose: a row may still borrow its rule, which is the
                // one way the merged list differs from "enabled means reachable" -- the keyword is unreachable,
                // the reference is not.
                new() { Enabled = false, Keyword = "scripts", Rule = "*.ps1" },
            },
            _ => fallback
        };

        var item = new TypeFilterProvider().GetFilterGroups().Single().Items.Single(i => i.Id == "Type_Custom_0");

        Assert.IsTrue(item.MatchPredicate(new FakeResult { Name = "build.ps1" }));
        Assert.IsTrue(item.MatchPredicate(new FakeResult { Name = "tool.exe" }));
    }

    [TestMethod]
    public void GetFilterGroups_CustomFilterWithMissingRuleReference_IsOmitted()
    {
        PluginSettingsService.GetSettingFunc = (pluginId, key, fallback) => key == CustomFilterQueryTokenProvider.SettingKey
            ? new List<CustomFilterItem> { new() { Keyword = "missing", Rule = @"\unknown", ShowAsRow = true } }
            : fallback;

        var ids = new TypeFilterProvider().GetFilterGroups().Single().Items.Select(i => i.Id).ToList();

        Assert.DoesNotContain("Type_Custom_0", ids);
    }

    [TestMethod]
    public void GetFilterGroups_CustomFilterWithEmptyName_IsOmitted()
    {
        PluginSettingsService.GetSettingFunc = (pluginId, key, fallback) => key == CustomFilterQueryTokenProvider.SettingKey
            ? new List<CustomFilterItem> { new() { Keyword = "  ", Rule = "*.exe", ShowAsRow = true } }
            : fallback;

        var ids = new TypeFilterProvider().GetFilterGroups().Single().Items.Select(item => item.Id);

        Assert.DoesNotContain("Type_Custom_0", ids);
    }

    [TestMethod]
    public void GetFilterGroups_DisabledSidebarFilter_IsHidden()
    {
        PluginSettingsService.GetSettingFunc = (pluginId, key, fallback) => key == CustomFilterQueryTokenProvider.SettingKey
            ? new List<CustomFilterItem> { new() { Enabled = false, Keyword = "scripts", Rule = "*.ps1", ShowAsRow = true } }
            : fallback;

        var ids = new TypeFilterProvider().GetFilterGroups().Single().Items.Select(item => item.Id);

        Assert.DoesNotContain("Type_Custom_0", ids);
    }

    [TestMethod]
    public void GetFilterGroups_AnEnabledEntry_OnlyBecomesARowWhenFlagged()
    {
        // One list, two triggers: typing must keep working for an entry nobody wants as a row, and the row
        // must not appear just because the entry exists.
        PluginSettingsService.GetSettingFunc = (pluginId, key, fallback) => key == CustomFilterQueryTokenProvider.SettingKey
            ? new List<CustomFilterItem>
            {
                new() { Keyword = "typedonly", Rule = "*.ps1" },
                new() { Keyword = "shown", Rule = "*.ps1", ShowAsRow = true },
            }
            : fallback;

        var items = new TypeFilterProvider().GetFilterGroups().Single().Items;

        Assert.AreEqual(1, items.Count(i => i.Id.StartsWith("Type_Custom_", StringComparison.Ordinal)));
        Assert.AreEqual("shown", items.Single(i => i.Id.StartsWith("Type_Custom_", StringComparison.Ordinal)).DisplayName);
    }

    [TestMethod]
    public void GetFilterGroups_ARowWithALabel_ReadsAsItsLabelAndNotItsKeyword()
    {
        // The keyword is what the user types and what @ references resolve against; the label is the row's
        // display name, which is the only way a row can display a localized label while the keyword stays doc.
        PluginSettingsService.GetSettingFunc = (pluginId, key, fallback) => key == CustomFilterQueryTokenProvider.SettingKey
            ? new List<CustomFilterItem> { new() { Keyword = "notes", Label = "笔记", Rule = "*.md", ShowAsRow = true } }
            : fallback;

        var item = new TypeFilterProvider().GetFilterGroups().Single().Items.Single(i => i.Id.StartsWith("Type_Custom_", StringComparison.Ordinal));

        Assert.AreEqual("笔记", item.DisplayName);
        Assert.IsTrue(item.MatchPredicate(new FakeResult { Name = "a.md" }));
    }

    [TestMethod]
    public void GetFilterGroups_ReturnsEveryTypeCategoryInDisplayOrder()
    {
        var provider = new TypeFilterProvider();

        var ids = provider.GetFilterGroups().Single().Items.Select(i => i.Id).ToList();

        // This order IS the quick window's filter bar: the bar reads these rows rather than keeping a list of
        // its own, so Applications and Settings -- which the bar had and the sidebar did not -- are rows here now too.
        CollectionAssert.AreEqual(new[]
        {
            "Type_Folder", "Type_App", "Type_Settings", "Type_File",
            "Type_Doc", "Type_Image", "Type_Video", "Type_Audio", "Type_Zip",
        }, ids);
    }

    [TestMethod]
    public void EveryBuiltInRow_CarriesAGlyphThatParses()
    {
        // The sidebar binds Path.Data straight to this string, so a typo doesn't fail the build and doesn't
        // even fall back to the default mark -- it draws nothing. Geometry.Parse is the only check that
        // catches it before a user notices a missing icon.
        foreach (var item in new TypeFilterProvider().GetFilterGroups().Single().Items)
        {
            // A custom row's glyph is whatever the user typed into its Icon field, so an empty one is the
            // configured answer, not a defect: the sidebar's default mark exists for exactly those rows.
            if (item.Id.StartsWith("Type_Custom_", StringComparison.Ordinal))
                continue;

            Assert.IsFalse(string.IsNullOrEmpty(item.IconData), $"{item.Id} has no glyph");

            var geometry = Geometry.Parse(item.IconData!);
            Assert.IsFalse(geometry.IsEmpty(), $"{item.Id} parses to an empty geometry");
            Assert.IsFalse(geometry.Bounds.IsEmpty, $"{item.Id} has no bounds to stretch");
        }
    }

    [TestMethod]
    public void EveryBuiltInRow_CarriesTheCategoryItsPredicateTests()
    {
        foreach (var item in new TypeFilterProvider().GetFilterGroups().Single().Items)
        {
            if (item.Category == null)
                continue;

            var category = item.Category.Value;
            foreach (var sample in Samples(category))
            {
                Assert.IsTrue(item.MatchPredicate(sample),
                    $"{category} row must keep the row the classifier files as {category}: {sample.FullPath}");
                // Files is the one row that keeps a file no narrower category claims.
                if (category != SearchCategoryFilter.File)
                    Assert.IsFalse(item.MatchPredicate(new FakeResult { FullPath = @"D:\other.xyz" }),
                        "and nothing the classifier files nowhere");
            }
        }
    }

    private static IEnumerable<ISearchResult> Samples(SearchCategoryFilter category) => category switch
    {
        SearchCategoryFilter.Folder => [new FakeResult { FullPath = @"D:\dir", IsDir = true }],
        SearchCategoryFilter.Application => [new FakeResult { FullPath = @"D:pp.exe" }],
        // Shaped as SearchableItemMapper builds it: the settings provider sets no ResultKind, so not an application.
        SearchCategoryFilter.Settings => [new FakeResult { FullPath = "__SEARCHABLE_ITEM__:SystemSettingsItemProvider:显示网络设置", IsInstantResult = true }],
        SearchCategoryFilter.File => [new FakeResult { FullPath = @"D:\notes.xyz" }],
        SearchCategoryFilter.Document => [new FakeResult { FullPath = @"D:.docx" }],
        SearchCategoryFilter.Image => [new FakeResult { FullPath = @"D:.png" }],
        SearchCategoryFilter.Video => [new FakeResult { FullPath = @"D:.mkv" }],
        SearchCategoryFilter.Audio => [new FakeResult { FullPath = @"D:.flac" }],
        SearchCategoryFilter.Archive => [new FakeResult { FullPath = @"D:.zip" }],
        _ => [],
    };

    [TestMethod]
    public void TheExtensionRows_AnswerTheSameTableTheFilterTabsDo()
    {
        // WPS and OpenDocument formats, and .jxl: each was outside the sidebar's own shorter list while :@doc
        // and :@img already claimed it. A file the settings page calls a document cannot be anything else
        // under the Documents tab.
        Assert.IsTrue(GetPredicate("Type_Doc")(new FakeResult { FullPath = @"C:\简历.wps" }));
        Assert.IsTrue(GetPredicate("Type_Doc")(new FakeResult { FullPath = @"C:\paper.ods" }));
        Assert.IsTrue(GetPredicate("Type_Image")(new FakeResult { FullPath = @"C:\photo.jxl" }));
        Assert.IsTrue(GetPredicate("Type_Audio")(new FakeResult { FullPath = @"C:\song.opus" }));
        Assert.IsTrue(GetPredicate("Type_Zip")(new FakeResult { FullPath = @"C:\disk.iso" }));
        Assert.IsTrue(GetPredicate("Type_App")(new FakeResult { FullPath = @"C:\setup.msi" }));

        // A path's own kind outranks a row's claim to be launchable: the app indexer marks a Start Menu
        // shortcut's row as an application, so without this a shortcut to a document would sit under Applications
        // purely because the shell can launch it.
        Assert.IsTrue(GetPredicate("Type_Doc")(new FakeResult { FullPath = @"C:\report.docx", IsApplication = true }));
        Assert.IsFalse(GetPredicate("Type_App")(new FakeResult { FullPath = @"C:\report.docx", IsApplication = true }));
    }
}
