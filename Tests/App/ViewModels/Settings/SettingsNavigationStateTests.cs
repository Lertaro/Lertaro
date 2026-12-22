using Lertaro.App.ViewModels.Settings;

namespace Lertaro.App.Tests.ViewModels.Settings;

[TestClass]
public sealed class SettingsNavigationStateTests
{
    [TestMethod]
    public void ResolveRoute_MapsLegacySectionsToNewCanonicalRoutes()
    {
        Assert.AreEqual(("System", "Diagnostics"), SettingsNavigationState.ResolveRoute("Service"));
        Assert.AreEqual(("Search", "Matching"), SettingsNavigationState.ResolveRoute("General"));
        Assert.AreEqual(("Library", "Favorites"), SettingsNavigationState.ResolveRoute("Favorites"));
        Assert.AreEqual(("Windows", "QuickLaunch"), SettingsNavigationState.ResolveRoute("QuickLaunch"));
        Assert.AreEqual(("Library", "History"), SettingsNavigationState.ResolveRoute("History"));
        Assert.AreEqual(("Windows", "QuickPanel"), SettingsNavigationState.ResolveRoute("QuickPanel"));
        Assert.AreEqual(("Search", "Syntax"), SettingsNavigationState.ResolveRoute("SearchSyntax"));
        Assert.AreEqual(("System", "BackupAbout"), SettingsNavigationState.ResolveRoute("About"));
        Assert.AreEqual(("Home", null), SettingsNavigationState.ResolveRoute(null));
    }

    [TestMethod]
    public void ResolveRoute_NormalizesNestedSubTabsCaseInsensitively()
    {
        Assert.AreEqual(("Windows", "QuickSearch"), SettingsNavigationState.ResolveRoute("windows/quicksearch"));
        Assert.AreEqual(("Windows", "QuickLaunch"), SettingsNavigationState.ResolveRoute("windows/quicklaunch"));
        Assert.AreEqual(("Windows", "InlineSearch"), SettingsNavigationState.ResolveRoute("Windows/inline"));
        Assert.AreEqual(("Index", "ContentSearch"), SettingsNavigationState.ResolveRoute("index/content"));
        Assert.AreEqual(("System", "StartupUpdates"), SettingsNavigationState.ResolveRoute("system/updates"));
        Assert.AreEqual(("Search", "AppSources"), SettingsNavigationState.ResolveRoute("search/portable"));
        Assert.AreEqual(("Search", "Filters"), SettingsNavigationState.ResolveRoute("search/filters"));
        Assert.AreEqual(("Hotkeys", "Global"), SettingsNavigationState.ResolveRoute("Hotkeys/global"));
        Assert.AreEqual(("Hotkeys", "PluginActions"), SettingsNavigationState.ResolveRoute("hotkeys/pluginactions"));
        Assert.AreEqual(("Hotkeys", "Blacklist"), SettingsNavigationState.ResolveRoute("Hotkeys/blacklist"));
        Assert.AreEqual(("Hotkeys", null), SettingsNavigationState.ResolveRoute("Hotkeys/unknown"));
        Assert.AreEqual(("Search", "Syntax"), SettingsNavigationState.ResolveRoute("search/syntax"));
        Assert.AreEqual(("Search", "Syntax"), SettingsNavigationState.ResolveRoute("search/regex"));
    }

    [TestMethod]
    public void ApplySubTab_UpdatesTargetViewModelTabs()
    {
        var vm = new SettingsViewModel();
        try
        {
            vm.Navigation.ApplySubTab(vm, "Search", "Commands");
            Assert.AreEqual("Commands", vm.Navigation.SearchTab);

            vm.Navigation.ApplySubTab(vm, "Windows", "Preview");
            Assert.AreEqual("Preview", vm.Navigation.WindowsTab);

            vm.QuickPanel.SelectedSection = "PluginTabs";
            vm.QuickPanel.SelectedSubTab = "Processes";
            vm.Navigation.ApplySubTab(vm, "Windows", "QuickPanel");
            Assert.AreEqual("Workspaces", vm.QuickPanel.SelectedSection);
            Assert.AreEqual("Sources", vm.QuickPanel.SelectedSubTab);

            vm.QuickLaunch.SelectedSection = "Sources";
            vm.Navigation.ApplySubTab(vm, "Windows", "QuickLaunch");
            Assert.AreEqual("Items", vm.QuickLaunch.SelectedSection);

            vm.Plugins.IsRuntimeStatusTab = true;
            vm.Navigation.ApplySubTab(vm, "Plugins", "Management");
            Assert.IsFalse(vm.Plugins.IsRuntimeStatusTab);

            vm.Navigation.ApplySubTab(vm, "Index", "ContentSearch");
            Assert.AreEqual("ContentSearch", vm.LocalDrive.SelectedTab);

            vm.Navigation.ApplySubTab(vm, "Library", "History");
            Assert.AreEqual("History", vm.Navigation.LibraryTab);

            vm.Navigation.ApplySubTab(vm, "System", "BackupAbout");
            Assert.AreEqual("BackupAbout", vm.Navigation.SystemTab);
        }
        finally
        {
            vm.Cleanup();
        }
    }

    [TestMethod]
    public void OnboardingCard_StartsExpandedForNewUsersAndCollapsedForExistingUsers()
    {
        var fresh = new Core.UserSettings { OnboardingVersion = 0 };
        var persisted = 0;
        var navNew = new SettingsNavigationState(fresh, () => persisted++);

        Assert.IsTrue(navNew.IsOnboardingVisible);
        Assert.AreEqual(1, navNew.OnboardingStep);

        navNew.NextOnboardingStepCommand.Execute(null);
        Assert.AreEqual(2, navNew.OnboardingStep);
        Assert.IsTrue(navNew.CanGoBackOnboarding);

        navNew.NextOnboardingStepCommand.Execute(null);
        Assert.AreEqual(3, navNew.OnboardingStep);
        Assert.IsFalse(navNew.CanGoNextOnboarding);

        navNew.DismissOnboardingCommand.Execute(null);
        Assert.IsFalse(navNew.IsOnboardingVisible);
        Assert.AreEqual(Core.UserSettings.CurrentOnboardingVersion, fresh.OnboardingVersion);
        Assert.AreEqual(1, persisted);

        var existing = new Core.UserSettings { OnboardingVersion = Core.UserSettings.CurrentOnboardingVersion };
        var navExisting = new SettingsNavigationState(existing);
        Assert.IsFalse(navExisting.IsOnboardingVisible);

        string? navigatedRoute = null;
        navExisting.NavigateRequested += route => navigatedRoute = route;
        navExisting.OpenOnboardingCommand.Execute(null);
        Assert.IsTrue(navExisting.IsOnboardingVisible);
        Assert.AreEqual(1, navExisting.OnboardingStep);
        Assert.AreEqual("Home", navigatedRoute);
    }
}
