using System.Windows.Controls;
using Lertaro.App.Services.ShellMenu.QuickNav;

namespace Lertaro.App.Tests.Services.ShellMenu.QuickNav;

[TestClass]
public sealed class QuickNavigationMenuTests
{
    [TestMethod]
    [DataRow(0, 0, true, false, false)]
    [DataRow(1, 0, true, true, false)]
    [DataRow(1, 0, false, true, false)]
    [DataRow(1, 1, false, true, true)]
    public void CreateMenuContext_DistinguishesFallbackFromFolderAndDialog(int hwnd, int dialog, bool desktop, bool hasFolder, bool isDialog)
    {
        var trigger = new QuickNavTriggerContext(dialog, hwnd, null, desktop);
        var result = QuickNavigationMenu.CreateMenuContext(trigger, @"C:\Home", @"C:\Home");

        Assert.IsTrue(result.IsDir);
        Assert.AreEqual(!hasFolder, result.IsFallbackDirectory);
        Assert.AreEqual(isDialog, result.IsFileDialogContext);
        Assert.AreEqual(@"C:\Home", result.ContextDirectory);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CreateActionTarget_SubmenuRetainsDialogContextAndFolder(bool dialog)
    {
        var path = System.IO.Path.GetTempPath();
        var result = QuickNavigationMenu.CreateActionTarget(path, true, dialog);

        Assert.IsTrue(result.IsDir);
        Assert.AreEqual(path, result.ContextDirectory);
        Assert.AreEqual(dialog, result.IsFileDialogContext);
        Assert.AreEqual(!dialog, new Plugins.CoreExtensions.Actions.RunCommandHereAction().CanExecute([result]));
    }

    [TestMethod]
    public void CreateMenuContext_MissingFolderDoesNotPromoteFallback()
    {
        var trigger = new QuickNavTriggerContext(0, 1, null, false);
        var result = QuickNavigationMenu.CreateMenuContext(trigger, @"C:\Home", null);

        Assert.IsTrue(result.IsDir);
        Assert.IsTrue(result.IsFallbackDirectory);
        Assert.AreEqual(string.Empty, result.ContextDirectory);
    }

    [StaTestMethod]
    public void FindVisualParent_SelfIsMatchingType_ReturnsSelf()
    {
        var grid = new Grid();

        Assert.AreSame(grid, QuickNavigationMenu.FindVisualParent<Grid>(grid));
    }

    [StaTestMethod]
    public void FindVisualParent_LogicalParentMatches_ReturnsParent()
    {
        // MenuItem is a FrameworkContentElement-free visual FrameworkElement whose logical parent is set
        // via AddLogicalChild; VisualTreeHelper only walks the *visual* tree, but Grid.Children.Add wires
        // both the visual and logical parent for a UIElement, which is what the walk actually needs here.
        var grid = new Grid();
        var child = new TextBlock();
        grid.Children.Add(child);

        Assert.AreSame(grid, QuickNavigationMenu.FindVisualParent<Grid>(child));
    }

    [StaTestMethod]
    public void FindVisualParent_NoMatchingAncestor_ReturnsNull()
    {
        var grid = new Grid();
        var child = new TextBlock();
        grid.Children.Add(child);

        Assert.IsNull(QuickNavigationMenu.FindVisualParent<Button>(child));
    }

    [StaTestMethod]
    public void FindVisualParent_NullChild_ReturnsNull() =>
        Assert.IsNull(QuickNavigationMenu.FindVisualParent<Grid>(null));

    [StaTestMethod]
    public void FindVisualParent_MultipleLevels_WalksPastNonMatchingAncestor()
    {
        // The middle ancestor (StackPanel) is deliberately not a Grid, proving the walk climbs past a
        // non-matching level rather than only ever checking the immediate parent.
        var outer = new Grid();
        var middle = new StackPanel();
        var leaf = new TextBlock();
        outer.Children.Add(middle);
        middle.Children.Add(leaf);

        Assert.AreSame(outer, QuickNavigationMenu.FindVisualParent<Grid>(leaf));
    }

    [StaTestMethod]
    public void FindVisualParent_NearestMatchingAncestor_ReturnsNearestNotOutermost()
    {
        var outer = new Grid();
        var inner = new Grid();
        var leaf = new TextBlock();
        outer.Children.Add(inner);
        inner.Children.Add(leaf);

        Assert.AreSame(inner, QuickNavigationMenu.FindVisualParent<Grid>(leaf));
    }
}
