using Lertaro.App.Views.InlineSearchWindow.Helpers;

namespace Lertaro.App.Tests.Views.InlineSearchWindow.Helpers;

[TestClass]
public sealed class InlineDialogNavigationTests
{
    [TestMethod]
    [DataRow(@"C:\draft.docx", false, @"C:\")]
    [DataRow(@"Z:\archive.2026\contract.pdf", false, @"Z:\archive.2026\")]
    [DataRow(@"\\server\share\report", false, @"\\server\share\")]
    [DataRow(@"C:\Projects", true, @"C:\Projects\")]
    [DataRow(@"C:\Projects\", true, @"C:\Projects\")]
    public void FolderTarget_PreservesDirectoryIntent(string path, bool isDir, string expected)
    {
        var row = new AppSearchResult { FullPath = path, IsDir = isDir };
        Assert.AreEqual(expected, InlineDialogNavigation.FolderTarget(row));
    }

    [TestMethod]
    [DataRow("File", "__SHOW_MORE__")]
    [DataRow("File", "relative.txt")]
    [DataRow("InstantResult", @"C:\answer.txt")]
    [DataRow("PluginAction", @"C:\action.exe")]
    [DataRow("SectionHeader", "")]
    public void FolderTarget_RejectsNonFileRows(string kind, string path)
    {
        var row = new AppSearchResult { FullPath = path, ResultKind = kind };
        Assert.IsNull(InlineDialogNavigation.FolderTarget(row));
    }
}
