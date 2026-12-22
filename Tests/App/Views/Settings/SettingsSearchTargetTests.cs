using System.Windows;
using System.Windows.Controls;
using Lertaro.App.Helpers;
using Lertaro.App.Views.Controls;
using Lertaro.App.Views.Settings;
using Lertaro.App.ViewModels.Settings;
using Lertaro.App.ViewModels.Settings.Plugins;
using Lertaro.App.ViewModels.Settings.QuickPanel;
using Lertaro.Core;

namespace Lertaro.App.Tests.Views.Settings;

[TestClass]
[DoNotParallelize]
public sealed class SettingsSearchTargetTests
{
    private readonly SettingsViewModel _vm = new();

    [TestCleanup]
    public void Cleanup() => _vm.Cleanup();

    [StaTestMethod]
    public void DialogFolders_UsesSharedControlsAndStagesChangesUntilApply()
    {
        var settings = new UserSettings();
        var history = new HistorySettingsViewModel(settings) { SelectedTab = "DialogFolders" };
        var page = new HistorySettingsPage { DataContext = history };
        var host = new Window
        {
            Content = page, Width = 900, Height = 620, Left = -10000, Top = -10000,
            ShowActivated = false, ShowInTaskbar = false, WindowStyle = WindowStyle.None
        };
        try
        {
            host.Show();
            host.UpdateLayout();
            var panel = Assert.IsInstanceOfType<HistoryListControl>(page.FindName("TabDialogFolders"));
            var limit = Assert.IsInstanceOfType<ComboBox>(panel.FindName("FolderLimit"));
            var toggle = Assert.IsInstanceOfType<CheckBox>(panel.FindName("ChkEnable"));
            Assert.IsTrue(limit.IsVisible && toggle.IsVisible);
            Assert.HasCount(10, limit.Items);
            Assert.AreEqual(5, limit.SelectedItem);
            limit.SelectedItem = 7;
            toggle.IsChecked = false;
            Assert.AreEqual(7, history.DialogFolders.PerProgramLimit);
            Assert.IsFalse(history.DialogFolders.IsHistoryEnabled);
            Assert.AreEqual(5, settings.DialogFolderHistoryLimit);
            Assert.IsTrue(settings.EnableDialogFolderHistory);

            foreach (var (tab, name) in new[] { ("Search", "TabSearchHistory"), ("Keyword", "TabKeywordHistory"), ("Associations", "TabQueryAssociations") })
            {
                history.SelectedTab = tab;
                host.UpdateLayout();
                var other = Assert.IsInstanceOfType<HistoryListControl>(page.FindName(name));
                Assert.IsTrue(other.IsVisible);
                Assert.IsFalse(Assert.IsInstanceOfType<ComboBox>(other.FindName("FolderLimit")).IsVisible);
                Assert.IsFalse(panel.IsVisible);
            }
        }
        finally
        {
            host.Close();
            history.Cleanup();
        }
    }

    [TestMethod]
    public void DialogFolders_ActivatesHistoryAndItsOwnControls()
    {
        foreach (var suffix in new[] { "", "/ChkEnable", "/FolderLimit", "/BtnClearAll" })
        {
            _vm.History.SelectedTab = "Search";
            var entry = SettingsSearchIndex.Entries.Single(e => e.TargetElementName == "TabHistory/TabDialogFolders" + suffix);
            entry.Activate!(_vm);
            Assert.AreEqual("History", _vm.Navigation.LibraryTab);
            Assert.AreEqual("DialogFolders", _vm.History.SelectedTab);
        }
    }

    [TestMethod]
    public void QueryAssociations_ActivatesItsOwnHistoryControls()
    {
        foreach (var target in new[] { "TabHistory/TabQueryAssociations", "TabHistory/TabQueryAssociations/ChkEnable", "TabHistory/TabQueryAssociations/BtnClearAll" })
        {
            _vm.History.SelectedTab = "Search";
            var entry = SettingsSearchIndex.Entries.Single(e => e.TargetElementName == target);
            entry.Activate!(_vm);
            Assert.AreEqual("History", _vm.Navigation.LibraryTab);
            Assert.AreEqual("Associations", _vm.History.SelectedTab);
        }
    }

    [TestMethod]
    public void WorkspaceFields_OnlyExpandTheFirstApplicableSource()
    {
        var panel = _vm.QuickPanel;
        var tab = new QuickPanelTabSettingsViewModel(new QuickPanelTab());
        panel.SelectedTab = tab;
        var recent = QuickPanelSourceRowViewModel.ForFolder(QuickPanelFolderSource.For("shell:Desktop"));
        var folder = QuickPanelSourceRowViewModel.ForFolder(QuickPanelFolderSource.For("shell:Downloads", QuickPanelSourceKind.All));
        tab.Sources.Clear();
        tab.Sources.Add(recent);
        var recursive = SettingsSearchIndex.Entries.Single(e => e.LabelKey == "QuickPanel_Recursive");
        Assert.IsFalse(recursive.IsVisible!(_vm));
        tab.Sources.Add(folder);
        Assert.IsTrue(recursive.IsVisible(_vm));
        Assert.IsFalse(folder.IsExpanded);
        panel.SelectedSection = "PluginTabs";
        panel.SelectedSubTab = "Processes";
        recursive.Activate!(_vm);
        Assert.AreSame(tab, panel.SelectedTab);
        Assert.AreEqual("Workspaces", panel.SelectedSection);
        Assert.AreEqual("Sources", panel.SelectedSubTab);
        Assert.IsFalse(recent.IsExpanded);
        Assert.IsTrue(folder.IsExpanded);

        var processes = SettingsSearchIndex.Entries.Single(e => e.LabelKey == "QuickPanel_ProcessesDesc");
        Assert.AreEqual("TabQuickPanel/WorkspaceTabs/RowQuickPanelProcesses", processes.TargetElementName);
        processes.Activate!(_vm);
        Assert.AreEqual("QuickPanel", _vm.Navigation.WindowsTab);
        Assert.AreEqual("Processes", panel.SelectedSubTab);
        panel.SelectedTab = null;
        Assert.IsFalse(processes.IsVisible!(_vm));
        Assert.IsFalse(recursive.IsVisible(_vm));
    }

    [TestMethod]
    public void ConditionalTargets_DoNotShiftSdkPositions()
    {
        var before = SettingsWindowSearchExtensions.BuildAllEntries(_vm, false);
        foreach (var enabled in new[] { false, true })
        {
            _vm.LocalSend.QuickSave = enabled;
            var live = SettingsWindowSearchExtensions.BuildAllEntries(_vm);
            Assert.AreEqual(enabled, live.Any(x => x.TargetElementName == "RowLocalSendDownloadDir"));
            Assert.AreEqual(_vm.QuickPanel.HasPluginTabs, live.Any(x => x.TargetElementName == "TabQuickPanel/QuickPanelPluginTabsList/RowPluginTabViewList"));
            var sdk = SettingsWindowSearchExtensions.BuildAllEntries(_vm, false);
            CollectionAssert.AreEqual(before.Select(x => x.Label).ToArray(), sdk.Select(x => x.Label).ToArray());
        }
    }

    [TestMethod]
    public void DuplicateComponentNames_KeepDistinctBreadcrumbsAndTargets()
    {
        var first = new PluginComponentViewModel("c1", PluginComponentType.ActivePathCollector, "Explorer", true);
        var second = new PluginComponentViewModel("c2", PluginComponentType.InlineSearchAdapter, "Explorer", true);
        _vm.Plugins.Plugins.Clear();
        _vm.Plugins.Plugins.Add(new PluginInfoViewModel("Test", "1", "Test.dll", "1", [first, second], []));
        var entries = SettingsWindowSearchExtensions.BuildAllEntries(_vm).Where(x => x.Label == "Explorer").ToList();
        Assert.HasCount(2, entries);
        Assert.AreNotEqual(entries[0].SectionLabel, entries[1].SectionLabel);
        Assert.AreSame(first, entries[0].Reveal!.GroupItem);
        Assert.AreSame(second, entries[1].Reveal!.GroupItem);
    }

    [StaTestMethod]
    public void ExpandAncestorExpanders_OpensNestedCollapsedExpanders()
    {
        var leaf = new TextBlock { Text = "Leaf" };
        var inner = new Expander { IsExpanded = false, Content = leaf };
        var outer = new Expander { IsExpanded = false, Content = inner };

        var expanded = SettingsWindowSearchActivationHelper.ExpandAncestorExpanders(leaf);

        Assert.IsTrue(expanded);
        Assert.IsTrue(inner.IsExpanded);
        Assert.IsTrue(outer.IsExpanded);
        Assert.IsFalse(SettingsWindowSearchActivationHelper.ExpandAncestorExpanders(leaf));
    }

    [TestMethod]
    public void BuildLiveSearchEntries_DoesNotForcePluginManagementConstruction()
    {
        var entries = SettingsWindowSearchExtensions.BuildLiveSearchEntries(_vm);

        Assert.IsNotEmpty(entries);
        Assert.IsNull(_vm.ExistingPlugins);
    }

    [TestMethod]
    public void BuildAllEntries_SkipsProjectedPluginConfigFields()
    {
        var settings = new UserSettings();
        var projectedField = new PluginConfigFieldViewModel(
            "Lertaro.Plugins.ContentSearch",
            new PluginSdk.Abstractions.PluginConfigField { Key = "MonitoredFolders", LabelKey = "ProjectedMonitoredFolders" },
            settings);
        var unprojectedField = new PluginConfigFieldViewModel(
            "Lertaro.Plugins.ContentSearch",
            new PluginSdk.Abstractions.PluginConfigField { Key = "UnprojectedExtraOption", LabelKey = "UnprojectedExtraOption" },
            settings);

        _vm.Plugins.Plugins.Clear();
        _vm.Plugins.Plugins.Add(new PluginInfoViewModel(
            "ContentSearch",
            "1.0.0",
            ProjectedPluginStore.ContentSearchDll,
            "1.0.0",
            [],
            [projectedField, unprojectedField]));

        var dynamicEntries = SettingsWindowSearchExtensions.BuildAllEntries(_vm)
            .Where(e => e.Section == "Plugins")
            .Select(e => e.Label)
            .ToList();

        Assert.IsFalse(dynamicEntries.Contains("ProjectedMonitoredFolders"));
        Assert.IsTrue(dynamicEntries.Contains("UnprojectedExtraOption"));
    }

    [StaTestMethod]
    public void SelectSection_WithAnchor_ExpandsAndRevealsTheNamedTarget()
    {
        var window = new SettingsWindow();
        try
        {
            window.SelectSection("Windows/QuickPanel#RowProjectedRecentFiles");
            window.PageWindows.Measure(new Size(900, 500));
            window.PageWindows.Arrange(new Rect(0, 0, 900, 500));
            window.PageWindows.UpdateLayout();

            var frame = new System.Windows.Threading.DispatcherFrame();
            window.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.SystemIdle,
                new Action(() => frame.Continue = false));
            System.Windows.Threading.Dispatcher.PushFrame(frame);

            var expander = Assert.IsInstanceOfType<Expander>(window.PageWindows.FindName("ExpRecentFiles"));
            Assert.IsTrue(expander.IsExpanded);

            // A nested anchor (tab section / row) lands on the exact hotkey row, not just the page top.
            window.SelectSection("Hotkeys/Global#TabGlobal/RowQuickPanel");
            Assert.AreEqual("Global", ((SettingsViewModel)window.DataContext).Hotkeys.SelectedTab);
            window.PageHotkeys.Measure(new Size(900, 500));
            window.PageHotkeys.Arrange(new Rect(0, 0, 900, 500));
            window.PageHotkeys.UpdateLayout();
            var hotkeyFrame = new System.Windows.Threading.DispatcherFrame();
            window.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.SystemIdle,
                new Action(() => hotkeyFrame.Continue = false));
            System.Windows.Threading.Dispatcher.PushFrame(hotkeyFrame);
            Assert.IsNotNull(SettingsWindowSearchActivationHelper.ResolveNamedElement(window.PageHotkeys, "TabGlobal/RowQuickPanel"));
        }
        finally
        {
            (window.DataContext as SettingsViewModel)?.Cleanup();
            window.Close();
        }
    }

    [TestMethod]
    public void ApplyErrorMessage_UpdatesHasApplyErrorAndClearsViaDismissCommand()
    {
        Assert.IsFalse(_vm.HasApplyError);

        _vm.ApplyErrorMessage = "Disk full";
        Assert.IsTrue(_vm.HasApplyError);

        _vm.DismissApplyErrorCommand.Execute(null);
        Assert.IsFalse(_vm.HasApplyError);
        Assert.IsNull(_vm.ApplyErrorMessage);
    }

    // Constructing the window and every settings page resolves all StaticResource references in BAML,
    // catching missing dictionary merges (like LinkButton) that XAML compilation does not check.
    [StaTestMethod]
    public void SettingsWindow_AndAllSectionPages_BuildWithEveryStaticResourceResolved()
    {
        var window = new SettingsWindow();
        try
        {
            Assert.IsNotNull(window.Content);
            foreach (var section in new[] { "Home", "Search", "Windows", "Index", "Hotkeys", "Library", "LocalSend", "Plugins", "Appearance", "System" })
            {
                var page = window.GetSectionPage(section);
                Assert.IsNotNull(page, $"section '{section}' did not construct a page");
            }
            Assert.IsNotNull(new Lertaro.App.Views.Settings.Plugins.PluginCard().Content);
            Assert.IsNotNull(new Lertaro.App.Views.Settings.Plugins.PluginConfigSection().Content);

            // Backup & About embeds AboutSettingsPage (which sets DataContext = this); verify the
            // host container reveals it when selected without inheriting the wrong DataContext.
            window.SelectSection("System/BackupAbout");
            window.PageSystem.Measure(new Size(800, 600));
            window.PageSystem.Arrange(new Rect(0, 0, 800, 600));
            window.PageSystem.UpdateLayout();
            var aboutHost = window.PageSystem.FindName("TabBackupAboutHost") as FrameworkElement;
            var aboutTab = window.PageSystem.FindName("TabBackupAbout") as FrameworkElement;
            Assert.IsNotNull(aboutHost);
            Assert.IsNotNull(aboutTab);
            Assert.AreEqual(Visibility.Visible, aboutHost!.Visibility);
            Assert.AreEqual(Visibility.Visible, aboutTab!.Visibility);

            // Search -> Syntax embeds SearchSyntaxSettingsPage with TwoWay chapter binding.
            window.SelectSection("Search/Syntax");
            window.PageSearch.Measure(new Size(800, 600));
            window.PageSearch.Arrange(new Rect(0, 0, 800, 600));
            window.PageSearch.UpdateLayout();
            var syntaxTab = window.PageSearch.FindName("TabSearchSyntax") as SearchSyntaxSettingsPage;
            Assert.IsNotNull(syntaxTab);
            Assert.AreEqual(Visibility.Visible, syntaxTab!.Visibility);
            Assert.IsFalse(syntaxTab.ShowTitle);

            var regexEntry = SettingsSearchIndex.Entries.Single(e => e.LabelKey == "SearchSyntax_Tab_Regex");
            regexEntry.Activate!((SettingsViewModel)window.DataContext);
            window.PageSearch.UpdateLayout();
            Assert.AreEqual("Regex", syntaxTab.SelectedChapter);
        }
        finally
        {
            (window.DataContext as SettingsViewModel)?.Cleanup();
            window.Close();
        }
    }

    [TestMethod]
    public void ToggleHotkeyDisplayValue_AppendsDoubleTapHintOnlyForBareModifier()
    {
        _vm.Hotkeys.ToggleHotkeyValue = "Ctrl";
        Assert.IsTrue(_vm.Hotkeys.IsToggleModifierClick);
        Assert.Contains(
            Lertaro.App.Services.TranslationManager.Instance["Hotkeys_ToggleDoubleTapHint"],
            _vm.Hotkeys.ToggleHotkeyDisplayValue);

        _vm.Hotkeys.ToggleHotkeyValue = "Alt+Space";
        Assert.IsFalse(_vm.Hotkeys.IsToggleModifierClick);
        Assert.AreEqual("Alt+Space", _vm.Hotkeys.ToggleHotkeyDisplayValue);
    }
}
