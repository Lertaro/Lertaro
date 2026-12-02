using System.Diagnostics;
using System.Windows.Automation;
using System.Text;
using System.Text.Json;
using Lertaro.PluginSdk.Abstractions.Plugins.WindowAdapters;

namespace Lertaro.Plugins.Arke.Tests;

[TestClass]
public sealed class ArkeIntegrationTests
{
    private nint _window;

    [TestInitialize]
    public void RequireArke()
    {
        _window = ArkeApi.FindWindow("ArkeWindow", null);
        if (_window == 0) Assert.Inconclusive("Requires a running Arke window.");
    }

    [TestMethod]
    public void InlineCornerMeetsTheRightEndOfTheCommandBar()
    {
        var root = AutomationElement.FromHandle(_window);
        var bar = root.FindAll(TreeScope.Children,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ToolBar))
            .Cast<AutomationElement>().Where(element => !element.Current.IsOffscreen)
            .Select(element => element.Current.BoundingRectangle)
            .Where(rect => rect.Width > 0 && rect.Height > 0).OrderByDescending(rect => rect.Right).FirstOrDefault();
        if (bar.IsEmpty || bar.Width <= 0) Assert.Inconclusive("Requires a visible Arke command bar.");
        var expected = new System.Drawing.Point((int)Math.Round(bar.Right), (int)Math.Round(bar.Bottom));
        Assert.AreEqual(expected, new ArkeInlineSearchAdapter().GetDockTopRight(_window));
    }

    [TestMethod]
    public async Task OpenFoldersAndActiveScope_MatchArkeCommandLine()
    {
        var pid = GetWindowProcessId(_window);
        using var owner = Process.GetProcessById(pid);
        var info = new ProcessStartInfo(owner.MainModule!.FileName)
        {
            UseShellExecute = false, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8,
            CreateNoWindow = true, ArgumentList = { "--api", """{"v":1,"cmd":"state","selection":false}""" }
        };
        using var cli = Process.Start(info)!;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var output = await cli.StandardOutput.ReadToEndAsync(timeout.Token);
        await cli.WaitForExitAsync(timeout.Token);
        Assert.AreEqual(0, cli.ExitCode);
        using var document = JsonDocument.Parse(output);
        List<OpenedFolder> expected = [];
        string? active = null;
        foreach (var window in document.RootElement.GetProperty("windows").EnumerateArray())
        {
            var handle = (nint)Convert.ToInt64(window.GetProperty("hwnd").GetString(), 16);
            foreach (var tab in window.GetProperty("tabs").EnumerateArray())
                foreach (var pane in tab.GetProperty("panes").EnumerateArray())
                {
                    var location = pane.GetProperty("location");
                    if (location.GetProperty("kind").GetString() != "folder") continue;
                    var path = location.GetProperty("path").GetString()!;
                    expected.Add(new(path, handle));
                    if (handle == _window && tab.GetProperty("active").GetBoolean() && pane.GetProperty("active").GetBoolean())
                        active = path;
                }
        }

        var collector = new ArkePathCollector();
        CollectionAssert.AreEquivalent(expected, collector.GetOpenedFolders().ToList());
        Assert.AreEqual(active, new ArkeInlineSearchAdapter().GetSearchScope(_window));
        Assert.IsNotNull(ArkeApi.Read(_window)?.Windows);
    }

    [TestMethod]
    public void ActiveScope_UsesRequestedWindowAndPaneAndIgnoresVirtualLocations()
    {
        var state = JsonSerializer.Deserialize<ArkeApi.State>("""
            {"v":1,"windows":[
              {"hwnd":"0x12","tabs":[{"active":true,"panes":[{"active":true,"location":{"kind":"home"}}]}]},
              {"hwnd":"0x34","tabs":[
                {"active":false,"panes":[{"active":true,"location":{"kind":"folder","path":"D:\\Backup"}}]},
                {"active":true,"panes":[{"active":false,"location":{"kind":"search","path":"C:\\"}},
                                        {"active":true,"location":{"kind":"folder","path":"C:\\Docs"}}]}]}]}
            """, JsonSerializerOptions.Web);
        Assert.IsEmpty(ArkePathCollector.Folders(state, 0x12));
        Assert.AreEqual(@"C:\Docs", Assert.ContainsSingle(ArkePathCollector.Folders(state, 0x34)).Path);
        Assert.HasCount(2, ArkePathCollector.Folders(state, 0).ToList());
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out int pid);

    private static int GetWindowProcessId(nint window)
    {
        GetWindowThreadProcessId(window, out var pid);
        return pid;
    }
}
