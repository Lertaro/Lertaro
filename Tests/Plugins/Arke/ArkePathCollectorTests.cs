using System.Text.Json;

namespace Lertaro.Plugins.Arke.Tests;

[TestClass]
public sealed class ArkePathCollectorTests
{
    [TestMethod]
    public void OpenedFolders_PutActiveTabAndPaneFirstWithinEachWindow()
    {
        var state = JsonSerializer.Deserialize<ArkeApi.State>("""
            {"v":1,"windows":[
              {"hwnd":"0x34","tabs":[
                {"active":false,"panes":[{"active":true,"location":{"kind":"folder","path":"D:\\Backup"}}]},
                {"active":true,"panes":[
                  {"active":false,"location":{"kind":"folder","path":"C:\\Side"}},
                  {"active":true,"location":{"kind":"folder","path":"C:\\Docs"}}]}]},
              {"hwnd":"0x56","tabs":[
                {"active":true,"panes":[{"active":true,"location":{"kind":"folder","path":"E:\\Current"}}]},
                {"active":false,"panes":[{"active":true,"location":{"kind":"folder","path":"F:\\Old"}}]}]}]}
            """, JsonSerializerOptions.Web);

        var folders = ArkePathCollector.Folders(state, 0).ToList();

        CollectionAssert.AreEqual(
            new[] { @"C:\Docs", @"C:\Side", @"D:\Backup", @"E:\Current", @"F:\Old" },
            folders.Select(folder => folder.Path).ToArray());
    }
}
