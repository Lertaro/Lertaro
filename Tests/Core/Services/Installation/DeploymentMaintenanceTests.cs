using System.Diagnostics;
using System.Text;
using Lertaro.Core.Services.Installation;
using Lertaro.Core.Services.Update;

namespace Lertaro.Core.Tests.Services.Installation;

[TestClass]
public sealed class DeploymentMaintenanceTests
{
    [TestMethod]
    public async Task Upgrade_RestoresRunningAppsWithVerifiedAccountsAndSkipsCli()
    {
        var note = await RunAsync("""
            $request = Stop-LertaroDeployment $root $true
            if ($request -notlike 'resume:*' -or $events -ne 'close:2,close:3,close:4,stop,') { throw $events }
            Restore-LertaroDeployment $root $request.Substring(7)
            if ($events -ne 'close:2,close:3,close:4,stop,note,start,') { throw $events }
            $script:note
            """);
        Assert.IsTrue(UpdateRelaunchMarker.TryParse(note, DateTimeOffset.UtcNow, out var sessions), note);
        Assert.HasCount(2, sessions);
        Assert.AreEqual(CurrentUserIdentity.Hash("S-1-5-21-1001"), sessions[2]);
        Assert.AreEqual(CurrentUserIdentity.Hash("S-1-5-21-1002"), sessions[3]);
    }

    [TestMethod]
    [DataRow("Stop-LertaroDeployment $root $false", "close:2,close:3,close:4,stop,delete,")]
    [DataRow("$owned = $false; Stop-LertaroDeployment $root $false", "close:2,close:3,close:4,")]
    [DataRow("$owned = $false; Stop-LertaroDeployment $root $true", "close:2,close:3,close:4,")]
    public async Task OnlyRemoveOurServiceAndNeverRelaunchOnCleanup(string action, string expected) =>
        Assert.AreEqual(expected, await RunAsync(action + Environment.NewLine + "$events"));

    [TestMethod]
    public async Task Cleanup_RefusesToRemoveAServiceThatDidNotStop()
    {
        var output = await RunAsync("""
            $failStop = $true
            try { Stop-LertaroDeployment $root $false; throw 'Ignored stop failure' }
            catch { if ($_.Exception.Message -notlike '*service timeout*') { throw } }
            $events
            """);
        Assert.AreEqual("close:2,close:3,close:4,stop,", output);
    }

    [TestMethod]
    public async Task Cleanup_WaitsForHookExitBeforeDeletingTheService()
    {
        var output = await RunAsync("""
            function Wait-LertaroServiceExit { throw 'hook still running' }
            try { Stop-LertaroDeployment $root $false; throw 'Ignored lingering hook' }
            catch { if ($_.Exception.Message -ne 'hook still running') { throw } }
            $events
            """);
        Assert.AreEqual("close:2,close:3,close:4,stop,", output);
    }

    [TestMethod]
    public async Task Upgrade_IfNobodyWasRunningRestartOnlyTheService()
    {
        var output = await RunAsync("""
            function Get-LertaroClients {}
            $request = Stop-LertaroDeployment $root $true
            if ($request -ne 'resume:') { throw 'Unexpected sessions' }
            Restore-LertaroDeployment $root $request.Substring(7)
            $events
            """);
        Assert.AreEqual("stop,start,", output);
    }

    [TestMethod]
    public async Task Upgrade_UnverifiedSessionAbortsBeforeAnyProcessIsStopped()
    {
        var output = await RunAsync("""
            function Get-LertaroOwnerSid { throw 'owner unavailable' }
            try { Stop-LertaroDeployment $root $true; throw 'Ignored missing identity' }
            catch { if ($_.Exception.Message -ne 'owner unavailable') { throw } }
            $events
            """);
        Assert.AreEqual(string.Empty, output);
    }

    [TestMethod]
    public async Task Restore_RestartsServiceEvenWhenWritingTheNoteFails()
    {
        var output = await RunAsync("""
            $service.Status = 'Stopped'
            function Write-LertaroRelaunchNote { throw 'write failed' }
            try { Restore-LertaroDeployment $root ('2=' + 'b' * 64); throw 'Ignored write failure' }
            catch { if ($_.Exception.Message -ne 'write failed') { throw } }
            $events
            """);
        Assert.AreEqual("start,", output);
    }

    [TestMethod]
    public async Task RegisteredCommands_RequireExactExecutableInTheSelectedFolder()
    {
        var output = await RunAsync("""
            $exe = Join-Path $root 'Lertaro.Service.exe'
            Test-LertaroCommand ('"' + $exe.ToUpperInvariant() + '" --service') $exe
            Test-LertaroCommand ($exe + ' --service') $exe
            Test-LertaroCommand ($exe + '.old') $exe
            Test-LertaroCommand ($root + '2\Lertaro.Service.exe --service') $exe
            Test-LertaroCommand $null $exe
            $app = Join-Path $root 'Lertaro.App.exe'
            Test-LertaroCommand ('"' + $app + '" "%1"') $app
            """);
        CollectionAssert.AreEqual(new[] { "True", "True", "False", "False", "False", "True" }, output.Split(Environment.NewLine));
    }

    // Run Windows PowerShell with process, service and machine-wide writes replaced by test doubles.
    private static async Task<string> RunAsync(string action)
    {
        var script = """
            $ErrorActionPreference = 'Stop'
            . (Join-Path $env:LERTARO_MAINTENANCE_TEST 'portable-cleanup.ps1')
            $root = 'C:\Test Folder ! & ''\Lertaro'
            $events = ''
            $owned = $true
            $failStop = $false
            $service = [pscustomobject]@{ Status = 'Running' }
            $service | Add-Member ScriptMethod Stop { $script:events += 'stop,'; $this.Status = 'Stopped' }
            $service | Add-Member ScriptMethod Start { $script:events += 'start,'; $this.Status = 'Running' }
            $service | Add-Member ScriptMethod Dispose {}
            $service | Add-Member ScriptMethod WaitForStatus {
                if ($script:failStop -or $args[0] -ne $this.Status) { throw 'service timeout' }
            }
            function Get-Service { param($Name) $script:service }
            function Test-LertaroServiceHere { $script:owned }
            function Wait-LertaroServiceExit {}
            function Remove-LertaroService { $script:events += 'delete,' }
            function Write-LertaroRelaunchNote { param($Note) $script:events += 'note,'; $script:note = $Note }
            function Get-LertaroOwnerSid { param($Process) $Process.Sid }
            function Get-LertaroClients {
                foreach ($id in 2,3,4) {
                    $p = [pscustomobject]@{
                        SessionId = $id; HasExited = $false
                        ProcessName = if ($id -eq 4) { 'lff' } else { 'Lertaro.App' }
                        Sid = 'S-1-5-21-' + (999 + $id)
                    }
                    $p | Add-Member ScriptMethod CloseMainWindow { $false }
                    $p | Add-Member ScriptMethod Kill { $script:events += "close:$($this.SessionId),"; $this.HasExited = $true }
                    $p | Add-Member ScriptMethod WaitForExit { $this.HasExited }
                    $p | Add-Member ScriptMethod Dispose {}
                    $p
                }
            }
            """ + Environment.NewLine + action;
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        start.Environment["LERTARO_MAINTENANCE_TEST"] = AppContext.BaseDirectory;
        foreach (var arg in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-EncodedCommand",
                     Convert.ToBase64String(Encoding.Unicode.GetBytes(script)) })
            start.ArgumentList.Add(arg);

        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException) { process.Kill(entireProcessTree: true); throw; }
        Assert.AreEqual(0, process.ExitCode, await stderr);
        return (await stdout).Trim();
    }
}
