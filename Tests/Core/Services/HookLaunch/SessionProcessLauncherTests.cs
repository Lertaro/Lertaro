using System.Diagnostics;
using System.Security.Principal;
using Lertaro.Core.Services.Installation;
using Lertaro.Core.Services.Pipe;
using Lertaro.Core.Services.HookLaunch;

namespace Lertaro.Core.Tests.Services.HookLaunch;

[TestClass]
public sealed class SessionProcessLauncherTests
{
    private static readonly Dictionary<string, string> NoPins = new(StringComparer.OrdinalIgnoreCase);

    private static string Block(params string[] entries) => string.Join('\0', entries) + "\0\0";

    private static string[] Entries(string block) => block.Split('\0', StringSplitOptions.RemoveEmptyEntries);

    [TestMethod]
    public void MatchesUser_RelaunchRequiresTheOriginalAppAccount()
    {
        using var process = Process.GetCurrentProcess();
        using var identity = WindowsIdentity.GetCurrent();
        var user = PipeClientIdentity.GetProcessUser(process);

        Assert.IsNotNull(user);
        Assert.IsTrue(SessionProcessLauncher.MatchesUser(identity.Token, CurrentUserIdentity.Hash(user.Value)));
        Assert.IsFalse(SessionProcessLauncher.MatchesUser(identity.Token, CurrentUserIdentity.Hash("different-user")));
    }

    [TestMethod]
    [DataRow(true, true, "LinkedAdminToken")]
    [DataRow(true, false, "LinkedAdminToken")]
    [DataRow(false, true, "OwnTokenIsElevated")]
    [DataRow(false, false, "Refused")]
    public void ElevatedLaunch_PrefersLinkedTokenThenOwnTokenThenRefuses(bool linkedTokenIsAdmin, bool ownTokenIsAdmin, string expected) =>
        // Refusing here is what took a standard user's global hotkeys away (issue #466): the hook works
        // unelevated, so its caller retries one level down on this refusal while the updater keeps treating
        // it as fatal.
        Assert.AreEqual(expected, SessionProcessLauncher.DecideElevatedToken(linkedTokenIsAdmin, ownTokenIsAdmin).ToString());

    [TestMethod]
    [DataRow("DOTNET_STARTUP_HOOKS=C:\\Users\\testuser\\hook.dll")]
    [DataRow("dotnet_startup_hooks=C:\\Users\\testuser\\hook.dll")]
    [DataRow("DOTNET_ROOT=C:\\Users\\testuser\\runtime")]
    [DataRow("COMPlus_EnableDiagnostics=1")]
    [DataRow("CORECLR_PROFILER={00000000-0000-0000-0000-000000000000}")]
    [DataRow("CORECLR_ENABLE_PROFILING=1")]
    [DataRow("COR_PROFILER_PATH=C:\\Users\\testuser\\profiler.dll")]
    public void FilterEnvironment_DropsRuntimeHookVariables(string entry)
    {
        var filtered = Entries(SessionProcessLauncher.FilterEnvironment(Block("PATH=C:\\Windows", entry, "TEMP=C:\\Temp"), NoPins));

        CollectionAssert.DoesNotContain(filtered, entry);
        CollectionAssert.AreEquivalent(new[] { "PATH=C:\\Windows", "TEMP=C:\\Temp" }, filtered);
    }

    [TestMethod]
    public void FilterEnvironment_KeepsOrdinaryVariables()
    {
        // A name that merely contains a hook prefix later on is not one of them.
        string[] ordinary = ["=C:=C:\\Users\\testuser", "COMPUTERNAME=TESTPC", "MY_DOTNET_TOOL=1", "Path=C:\\Windows", "TEMP=C:\\Temp", "USERNAME=testuser"];

        var filtered = Entries(SessionProcessLauncher.FilterEnvironment(Block(ordinary), NoPins));

        CollectionAssert.AreEquivalent(ordinary, filtered);
    }

    [TestMethod]
    public void FilterEnvironment_PinnedVariablesReplaceTheUsersValues()
    {
        var pins = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["SystemRoot"] = "C:\\Windows",
            ["PATHEXT"] = ".COM;.EXE;.BAT;.CMD",
        };

        var filtered = Entries(SessionProcessLauncher.FilterEnvironment(
            Block("SYSTEMROOT=C:\\Users\\testuser\\fake", "PathExt=.JS", "TEMP=C:\\Temp"), pins));

        CollectionAssert.AreEquivalent(new[] { "SystemRoot=C:\\Windows", "PATHEXT=.COM;.EXE;.BAT;.CMD", "TEMP=C:\\Temp" }, filtered);
    }

    [TestMethod]
    public void FilterEnvironment_IsDoubleNulTerminatedAndSortedByName()
    {
        var filtered = SessionProcessLauncher.FilterEnvironment(Block("b=2", "=C:=C:\\", "A=1", "DOTNET_X=1"), NoPins);

        Assert.EndsWith("\0\0", filtered);
        Assert.IsFalse(filtered.EndsWith("\0\0\0", StringComparison.Ordinal));
        CollectionAssert.AreEqual(new[] { "=C:=C:\\", "A=1", "b=2" }, Entries(filtered));
    }

    // The launch reports success whichever token answered, so the level it is logged at is the only signal that
    // an elevated request quietly handed over a child that still cannot reach an elevated window. Not asking at
    // all is the configured choice, and a Medium child is exactly what was wanted then.
    [TestMethod]
    public void LaunchVerdict_WarnsWhenAnElevatedRequestLandsBelowHigh()
    {
        Assert.AreEqual(LogLevel.Warn, SessionProcessLauncher.LaunchVerdict(requestElevation: true, childIsHighIntegrity: false));
        Assert.AreEqual(LogLevel.Info, SessionProcessLauncher.LaunchVerdict(requestElevation: true, childIsHighIntegrity: true));
        Assert.AreEqual(LogLevel.Info, SessionProcessLauncher.LaunchVerdict(requestElevation: false, childIsHighIntegrity: false));
    }
}
