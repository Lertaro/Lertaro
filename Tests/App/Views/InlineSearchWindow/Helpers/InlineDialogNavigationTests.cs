using Lertaro.App.Views.InlineSearchWindow.Helpers;

namespace Lertaro.App.Tests.Views.InlineSearchWindow.Helpers;

[TestClass]
public sealed class InlineDialogNavigationTests
{
    [TestMethod]
    [DataRow(@"Y:\abc123.txt", false, @"Y:\abc123.txt", true)]
    [DataRow(@"Y:\abc123.txt", true, @"\\nas\share\abc123.txt", false)]
    [DataRow(@"Y:\资料\README", true, @"\\nas\share\资料\README", false)]
    [DataRow(@"D:\abc123.txt", false, @"D:\abc123.txt", false)]
    [DataRow(@"\\nas\share\abc123.txt", false, @"\\nas\share\abc123.txt", false)]
    [DataRow(@"Y:relative.txt", false, @"Y:relative.txt", false)]
    public void FileRoute_UsesUserMappingOnlyForAccessibleDialogs(string path, bool needsHook, string expected, bool inApp)
    {
        var route = InlineDialogNavigation.FileRoute(path, letter => letter == "Y" ? @"\\nas\share\" : "", () => needsHook);
        Assert.AreEqual((expected, inApp), route);
    }

    [TestMethod]
    [DataRow("OpenedFolder")]
    [DataRow("JumpToExplorerPath")]
    public void FolderTarget_KeepsMappedSubfolderFromThePathList(string kind)
    {
        var row = new AppSearchResult { ResultKind = kind, FullPath = @"Z:\Team\2026.12", IsDir = true };
        Assert.AreEqual(@"Z:\Team\2026.12\", InlineDialogNavigation.FolderTarget(row));
    }

    [TestMethod]
    [DataRow(@"Z:\", true, false, @"Z:\")]
    [DataRow(@"Z:\archive.2026", true, false, @"Z:\archive.2026\")]
    [DataRow(@"Z:\archive.2026\", true, true, @"Z:\archive.2026\")]
    [DataRow(@"D:\123", true, false, @"D:\123\")]
    [DataRow(@"\\server\share\reports", true, false, @"\\server\share\reports\")]
    [DataRow(@"Z:\archive.2026\contract.pdf", false, true, @"Z:\archive.2026\")]
    [DataRow(@"Z:\archive.2026\contract.pdf", false, false, @"Z:\archive.2026\contract.pdf")]
    [DataRow(@"Z:\README", false, false, @"Z:\README")]
    [DataRow("shell:Downloads", true, true, "shell:Downloads")]
    public void TargetPath_OnlyMarksFilesystemFolders(string path, bool isDir, bool folderOnly, string expected)
        => Assert.AreEqual(expected, InlineDialogNavigation.TargetPath(path, isDir, folderOnly));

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
