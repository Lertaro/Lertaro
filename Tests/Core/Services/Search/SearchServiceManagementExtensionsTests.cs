using System.Diagnostics;
using Lertaro.Core.Services.Search;

namespace Lertaro.Core.Tests.Services.Search;

[TestClass]
public sealed class SearchServiceManagementExtensionsTests
{
    [TestMethod]
    public void IsOnlyAppProcess_RechecksTheCallerWhenAnotherInstanceStartsAndExits()
    {
        // Keep two console readers alive on stdin under a unique name, independent of any live App.
        var root = Directory.CreateTempSubdirectory("LertaroExit_");
        var name = "ExitTest_" + Guid.NewGuid().ToString("N");
        var exe = Path.Combine(root.FullName, name + ".exe");
        var start = new ProcessStartInfo(exe, "test") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true };
        try
        {
            File.Copy(Path.Combine(Environment.SystemDirectory, "findstr.exe"), exe);
            Assert.IsFalse(SearchServiceManagementExtensions.IsOnlyAppProcess(Environment.ProcessId, name));
            using var caller = Process.Start(start)!;
            try
            {
                Assert.IsTrue(SearchServiceManagementExtensions.IsOnlyAppProcess(caller.Id, name));
                Assert.IsFalse(SearchServiceManagementExtensions.IsOnlyAppProcess(Environment.ProcessId, name));
                using var other = Process.Start(start)!;
                try
                {
                    Assert.IsFalse(SearchServiceManagementExtensions.IsOnlyAppProcess(caller.Id, name));
                    Assert.IsFalse(SearchServiceManagementExtensions.IsOnlyAppProcess(other.Id, name));
                }
                finally { CloseReader(other); }
                Assert.IsTrue(SearchServiceManagementExtensions.IsOnlyAppProcess(caller.Id, name));
            }
            finally { CloseReader(caller); }
        }
        finally { root.Delete(true); }
    }

    private static void CloseReader(Process process)
    {
        process.StandardInput.Close();
        Assert.IsTrue(process.WaitForExit(5000));
    }
}
