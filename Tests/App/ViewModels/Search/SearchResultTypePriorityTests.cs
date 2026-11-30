using Lertaro.App.ViewModels.Search;
using Lertaro.PluginSdk.Abstractions.Plugins;

namespace Lertaro.App.Tests.ViewModels.Search;

// The quick window resolves a candidate's display type rank for every row it maps, so the dictionary form
// has to agree with the list form it replaced -- including the two details that decide real rankings: the
// first occurrence wins, and an id that is not listed at all sorts after every listed one.
[TestClass]
public sealed class SearchResultTypePriorityTests
{
    private const string Files = SearchResultTypePriority.FilesTypeId;
    private const string Folders = SearchResultTypePriority.FoldersTypeId;

    private static readonly IReadOnlySet<string> AppsAndSettings = new HashSet<string> { "apps", "settings" };

    [TestMethod]
    public void FoldersBehindAnotherType_CountsEveryTypeAboveFoldersExceptFiles()
    {
        Assert.IsFalse(SearchResultTypePriority.FoldersBehindAnotherType([Folders, "apps", Files]));
        // The reported VPN case: Files first must keep an exact folder's identity, with Folders listed or not.
        Assert.IsFalse(SearchResultTypePriority.FoldersBehindAnotherType([Files, Folders, "apps"]));
        Assert.IsFalse(SearchResultTypePriority.FoldersBehindAnotherType([Files, "apps", "settings"]),
            "a pre-Folders order gets Folders right after Files");
        Assert.IsTrue(SearchResultTypePriority.FoldersBehindAnotherType(["apps", Files, Folders]));
        Assert.IsTrue(SearchResultTypePriority.FoldersBehindAnotherType([Files, "apps", Folders]));
        // No saved order at all: unlisted types stay neutral and the cap keeps applying, as before.
        Assert.IsTrue(SearchResultTypePriority.FoldersBehindAnotherType([]));
        Assert.IsTrue(SearchResultTypePriority.FoldersBehindAnotherType(["apps", "settings"]));
    }

    [TestMethod]
    public void WithFolders_PutsFoldersRightAfterFilesInAnOrderSavedBeforeIt()
    {
        CollectionAssert.AreEqual(
            new[] { "apps", Files, Folders, "settings" },
            SearchResultTypePriority.WithFolders(["apps", Files, "settings"]));
        CollectionAssert.AreEqual(
            new[] { Folders, "apps", Files },
            SearchResultTypePriority.WithFolders([Folders, "apps", Files]),
            "a placed Folders entry stays where the user put it");
        Assert.IsEmpty(SearchResultTypePriority.WithFolders([]), "nothing saved: still no type order");
        CollectionAssert.AreEqual(new[] { "apps" }, SearchResultTypePriority.WithFolders(["apps"]));

        var ranks = SearchResultTypePriority.BuildRanks(["apps", Files, "settings"]);
        Assert.AreEqual(2, SearchResultTypePriority.Rank(Folders, ranks));
        Assert.AreEqual(3, SearchResultTypePriority.Rank("settings", ranks));
    }

    [TestMethod]
    public void FilesRankBehindAnotherType_NamesTheFilesRankOnlyWhenSomethingOutranksIt()
    {
        const string files = SearchResultTypePriority.FilesTypeId;
        Assert.AreEqual(1, SearchResultTypePriority.FilesRankBehindAnotherType(["apps", files, "settings"]));
        Assert.AreEqual(2, SearchResultTypePriority.FilesRankBehindAnotherType(["apps", "settings", files]));
        Assert.IsNull(SearchResultTypePriority.FilesRankBehindAnotherType([files, "apps", "settings"]));
        // Only Folders above Files: the type order already settles that pair, and capping the exact file
        // would let the apps row the user ranked below Files take the top slot.
        Assert.IsNull(SearchResultTypePriority.FilesRankBehindAnotherType([Folders, files, "apps"]));
        Assert.AreEqual(2, SearchResultTypePriority.FilesRankBehindAnotherType([Folders, "apps", files]));
        // Unlisted, Files shares int.MaxValue with every other unlisted row, so its rank picks out nothing.
        Assert.IsNull(SearchResultTypePriority.FilesRankBehindAnotherType(["apps", "settings"]));
        Assert.IsNull(SearchResultTypePriority.FilesRankBehindAnotherType([]));
    }

    // The dispatcher's caps come from QuickWindowCaps over the order as Settings lists it. A provider switched
    // off or uninstalled after the order was saved keeps its id until the next Settings save moves it; Settings
    // no longer shows it, so it turns neither cap on and takes no position.
    [TestMethod]
    public void QuickWindowCaps_CountOnlyTheTypesSettingsLists()
    {
        Assert.AreEqual((false, (int?)null), Caps(["pluginX", Files, Folders, "apps"], AppsAndSettings, false),
            "Settings shows Files and Folders first");
        Assert.AreEqual((false, (int?)null), Caps(["apps", Folders, Files], new HashSet<string>(), false),
            "the Applications provider itself disabled");
        Assert.AreEqual((true, (int?)1), Caps(["pluginX", "apps", Files, Folders], AppsAndSettings, false),
            "an enabled type above Files still counts, at the position Settings shows");
        Assert.AreEqual((true, (int?)1), Caps(
            ["pluginX", Files, Folders, "apps"], new HashSet<string> { "pluginX", "apps" }, false));
        Assert.AreEqual((true, (int?)null), Caps(["apps", Files, Folders], AppsAndSettings, true),
            "the inline card caps its folders and never its files");
        Assert.IsEmpty(SearchResultTypePriority.QuickWindowCaps(["apps", Files, Folders], AppsAndSettings, true).TypeOrder,
            "and has no type order");
    }

    // Ranks are positions and only the first four are type ranks (IsCoreTypeRank). Two stale ids above Files
    // used to push it to 4: no type order for file rows, no cap and no TypeBeforeStart, while Settings showed
    // Files third. The mapper's ranks and the caps read the same listed order, so they agree on Files' rank.
    [TestMethod]
    public void ListedOrder_DropsStaleIdsSoFilesKeepsThePositionSettingsShows()
    {
        List<string> saved = ["goneA", "goneB", "apps", "settings", Files, Folders];

        var listed = SearchResultTypePriority.ListedOrder(saved, AppsAndSettings);
        CollectionAssert.AreEqual(new[] { "apps", "settings", Files, Folders }, listed);

        var filesRank = SearchResultTypePriority.Rank(Files, SearchResultTypePriority.BuildRanks(listed));
        Assert.AreEqual(2, filesRank);
        Assert.IsTrue(SearchResultTypePriority.IsCoreTypeRank(filesRank));
        Assert.AreEqual((true, (int?)filesRank), Caps(saved, AppsAndSettings, false));
        CollectionAssert.AreEqual(listed, SearchResultTypePriority.QuickWindowCaps(saved, AppsAndSettings, false).TypeOrder,
            "the order the dispatcher hands the mapper is the one the caps were built from");
    }

    private static (bool, int?) Caps(List<string> order, IReadOnlySet<string> enabled, bool isInline)
    {
        var caps = SearchResultTypePriority.QuickWindowCaps(order, enabled, isInline);
        return (caps.DemoteDirectoryIdentity, caps.DemotedFilesTypeRank);
    }

    [TestMethod]
    public void BuildRanks_MatchesTheListOverload()
    {
        var orders = new[]
        {
            new List<string>(),
            ["apps", "files", "apps"],
            [SearchResultTypePriority.FilesTypeId, "apps"],
            ["settings"],
        };

        foreach (var order in orders)
        {
            var ranks = SearchResultTypePriority.BuildRanks(order);
            foreach (var typeId in order.Append("unlisted").Append(SearchResultTypePriority.FilesTypeId))
            {
                Assert.AreEqual(
                    SearchResultTypePriority.Rank(typeId, order),
                    SearchResultTypePriority.Rank(typeId, ranks),
                    $"{typeId} in [{string.Join(", ", order)}]");
            }
        }
    }

    [TestMethod]
    public void BuildRanks_FirstOccurrenceWins()
    {
        var ranks = SearchResultTypePriority.BuildRanks(["apps", "files", "apps"]);

        Assert.AreEqual(0, SearchResultTypePriority.Rank("apps", ranks));
        Assert.AreEqual(1, SearchResultTypePriority.Rank("files", ranks));
    }

    [TestMethod]
    public void Rank_UnknownTypeIsMaxValue()
    {
        var ranks = SearchResultTypePriority.BuildRanks(["apps"]);

        Assert.AreEqual(int.MaxValue, SearchResultTypePriority.Rank("nope", ranks));
    }

    [TestMethod]
    public void Rank_CaseSensitiveLikeTheOldIndexOf()
    {
        var ranks = SearchResultTypePriority.BuildRanks(["Apps"]);

        Assert.AreEqual(int.MaxValue, SearchResultTypePriority.Rank("apps", ranks));
    }

    // An empty order is the inline window's shape: no type layer at all, every row tied.
    [TestMethod]
    public void Rank_EmptyOrderPutsEverythingLast() => Assert.AreEqual(
            int.MaxValue,
            SearchResultTypePriority.Rank(SearchResultTypePriority.FilesTypeId, SearchResultTypePriority.BuildRanks([])));

    // A shortcut is ranked as whichever of its two identities the user put first. Min is what makes
    // "Files" before "Applications" a no-op for shortcuts instead of a silent demotion.
    [TestMethod]
    public void ShortcutRank_KeepsWhicheverIdentityIsRankedHigher()
    {
        Assert.AreEqual(0, SearchResultTypePriority.ShortcutRank(appRank: 0, filesRank: 2));
        Assert.AreEqual(0, SearchResultTypePriority.ShortcutRank(appRank: 2, filesRank: 0));
        Assert.AreEqual(1, SearchResultTypePriority.ShortcutRank(int.MaxValue, 1));
        Assert.AreEqual(int.MaxValue, SearchResultTypePriority.ShortcutRank(int.MaxValue, int.MaxValue));
    }

    [TestMethod]
    public void IsShortcutPath_RecognisesTheShortcutExtensionsRegardlessOfCase()
    {
        Assert.IsTrue(SearchResultTypePriority.IsShortcutPath(@"D:\tools\smalltools\Auslogics Duplicate File Finder.lnk"));
        Assert.IsTrue(SearchResultTypePriority.IsShortcutPath(@"D:\tools\App.APPREF-MS"));
    }

    [TestMethod]
    public void IsShortcutPath_LeavesAnExecutableAndPlainPathsAlone()
    {
        Assert.IsFalse(SearchResultTypePriority.IsShortcutPath(@"D:\tools\smalltools\重复文件"));
        Assert.IsFalse(SearchResultTypePriority.IsShortcutPath(@"D:\tools\app.exe"));
        Assert.IsFalse(SearchResultTypePriority.IsShortcutPath(@"D:\tools\notes.lnk.txt"));
        Assert.IsFalse(SearchResultTypePriority.IsShortcutPath(@"D:\tools\Portal.URL"),
            "a web shortcut opens a page, so it is not an application identity");
    }

    [TestMethod]
    public void TypeRankForRow_OnlyMovesAShortcutFileStillOnTheFilesRank()
    {
        const int files = 2, app = 0;

        Assert.AreEqual(app, SearchResultTypePriority.TypeRankForRow(files, false, @"D:\a.lnk", files, app));
        Assert.AreEqual(files, SearchResultTypePriority.TypeRankForRow(files, true, @"D:\a.lnk", files, app),
            "a directory keeps whatever rank its type gave it");
        Assert.AreEqual(files, SearchResultTypePriority.TypeRankForRow(files, false, @"D:\a.exe", files, app),
            "an executable is a file, not an application shortcut");
        Assert.AreEqual(files, SearchResultTypePriority.TypeRankForRow(files, false, @"D:\a.url", files, app),
            "a .url is a file, not an application shortcut");
        Assert.AreEqual(1, SearchResultTypePriority.TypeRankForRow(1, false, @"D:\a.lnk", files, app),
            "a row already carrying the app rank is left alone");
    }

    // The app type is resolved from what the provider declares, not from a name or a hard-coded id: this
    // is what lets a .lnk inherit the application rank even though the app provider never indexed it.
    [TestMethod]
    public void RankForResultKind_ResolvesOnlyTheProviderDeclaringThatKind()
    {
        ISearchableItemProvider[] providers = [new FakeAppProvider(), new FakeSettingsProvider(), new FakePlainProvider()];
        var appId = SearchResultTypePriority.GetProviderTypeId(providers[0]);
        var settingsId = SearchResultTypePriority.GetProviderTypeId(providers[1]);
        var appFirst = SearchResultTypePriority.BuildRanks([appId, settingsId, SearchResultTypePriority.FilesTypeId]);
        var settingsFirst = SearchResultTypePriority.BuildRanks([settingsId, appId, SearchResultTypePriority.FilesTypeId]);

        Assert.AreEqual(0, SearchResultTypePriority.RankForResultKind(SearchResultTypePriority.ApplicationResultKind, providers, appFirst));
        Assert.AreEqual(1, SearchResultTypePriority.RankForResultKind(SearchResultTypePriority.ApplicationResultKind, providers, settingsFirst));
        Assert.AreEqual(1, SearchResultTypePriority.RankForResultKind("Settings", providers, appFirst));
        Assert.AreEqual(int.MaxValue, SearchResultTypePriority.RankForResultKind(
            SearchResultTypePriority.ApplicationResultKind, providers, SearchResultTypePriority.BuildRanks([])));
    }

    [TestMethod]
    public void RankForApplication_FallsBackToTheBestNonFilesRankWhenNoProviderIsLoaded()
    {
        var ranks = SearchResultTypePriority.BuildRanks(
            [SearchResultTypePriority.FilesTypeId, "settings", "third"]);

        // The Start Menu provider is absent, so no provider declares "Application"; a .lnk must still
        // borrow the best listed bucket that is not a file bucket -- Folders sits at rank 1 here and must not
        // be the one it borrows.
        Assert.AreEqual(2, SearchResultTypePriority.RankForApplication([], [], ranks));
    }

    [TestMethod]
    public void RankForApplication_PrefersTheProviderThatDeclaresApplication()
    {
        ISearchableItemProvider[] providers = [new FakeAppProvider(), new FakeSettingsProvider()];
        var appId = SearchResultTypePriority.GetProviderTypeId(providers[0]);
        var settingsId = SearchResultTypePriority.GetProviderTypeId(providers[1]);
        var ranks = SearchResultTypePriority.BuildRanks(
            [settingsId, appId, SearchResultTypePriority.FilesTypeId]);

        Assert.AreEqual(1, SearchResultTypePriority.RankForApplication(providers, providers, ranks));
    }

    // The fallback is for a missing Start Menu provider only. Disabled, its type is one Settings does not show,
    // and enabled but missing from the order it shows last: borrowing System settings' rank 0 there lifted
    // every shortcut over the files under [Settings, Files, Folders, Applications].
    [TestMethod]
    public void RankForApplication_BorrowsNothingWhenTheApplicationsProviderIsLoadedButNotListed()
    {
        ISearchableItemProvider[] loaded = [new FakeAppProvider(), new FakeSettingsProvider()];
        var settingsId = SearchResultTypePriority.GetProviderTypeId(loaded[1]);
        var ranks = SearchResultTypePriority.BuildRanks([settingsId, Files, Folders]);

        Assert.AreEqual(int.MaxValue, SearchResultTypePriority.RankForApplication([loaded[1]], loaded, ranks), "disabled");
        Assert.AreEqual(int.MaxValue, SearchResultTypePriority.RankForApplication(loaded, loaded, ranks), "not in the order");
        Assert.AreEqual(0, SearchResultTypePriority.RankForApplication([loaded[1]], [loaded[1]], ranks), "not loaded: the fallback");
    }

    [TestMethod]
    public void IsCoreTypeRank_OnlyAcceptsTheFourBuiltInBuckets()
    {
        Assert.IsTrue(SearchResultTypePriority.IsCoreTypeRank(0));
        Assert.IsTrue(SearchResultTypePriority.IsCoreTypeRank(3));
        Assert.IsFalse(SearchResultTypePriority.IsCoreTypeRank(4));
        Assert.IsFalse(SearchResultTypePriority.IsCoreTypeRank(int.MaxValue));
    }

    private sealed class FakeAppProvider : ISearchableItemProvider
    {
        public string? ItemResultKind => SearchResultTypePriority.ApplicationResultKind;
        public IEnumerable<SearchableItem> GetSearchableItems() => [];
        public event Action? ItemsChanged { add { } remove { } }
    }

    private sealed class FakeSettingsProvider : ISearchableItemProvider
    {
        public string? ItemResultKind => "Settings";
        public IEnumerable<SearchableItem> GetSearchableItems() => [];
        public event Action? ItemsChanged { add { } remove { } }
    }

    private sealed class FakePlainProvider : ISearchableItemProvider
    {
        public IEnumerable<SearchableItem> GetSearchableItems() => [];
        public event Action? ItemsChanged { add { } remove { } }
    }
}
