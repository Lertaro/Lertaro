using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Principal;
using Lertaro.Core.Services.HookLaunch;
using Lertaro.Core.Services.Installation;
using Lertaro.Core.Services.Pipe;
using Lertaro.Core.Wire;

namespace Lertaro.Core.Services.Update;

/// <summary>
/// Verifies a staged ApplyUpdate package and starts an elevated updater in the caller's session.
/// </summary>
/// <remarks>
/// Derive caller identity from the pipe handle and the installation path from this process's location.
/// The request supplies only the staging directory. Verify the package signature before extraction.
///
/// Extract into the protected installation directory so an unprivileged user cannot replace files
/// between verification and the elevated copy. User-writable staging files must never be copied directly.
///
/// The service checks that the caller is this installation's Lertaro.App.exe. The App owns user consent
/// and the silent-update preference. Report verification failures before the App exits for installation.
/// </remarks>
internal static class UpdateApplyRequestHandler
{
    private static readonly object UpdateGate = new();
    private static Process? _applier;
    /// <summary>Subdirectory of the install directory the verified payload is unpacked into for the copier.</summary>
    internal const string PayloadStagingFolderName = "update-payload";

    /// <summary>
    /// How long the handler watches a freshly started updater before answering Ok. Long enough to catch one
    /// that dies on the spot, short enough that the copier's wait for the update lock (15 s) is unaffected.
    /// </summary>
    private static readonly TimeSpan UpdaterStartGracePeriod = TimeSpan.FromSeconds(1.5);

    public static PipeResponse Handle(NamedPipeServerStream pipe, string? sourceDir)
    {
        lock (UpdateGate) return HandleCore(pipe, sourceDir);
    }

    private static PipeResponse HandleCore(NamedPipeServerStream pipe, string? sourceDir)
    {
        try
        {
            if (!PipeClientIdentity.TryGetClientProcessId(pipe, out var callerPid) ||
                !PipeClientIdentity.TryGetClientSessionId(pipe, out var sessionId) || sessionId <= 0)
                return Reject("Unable to identify caller.");

            if (!PipeClientIdentity.IsAuthorizedApp(pipe, administrator: true))
                return Reject("Updating this installation requires an administrator account running this installation's App.");
            if (_applier is { HasExited: false }) return Reject("An update is already running.");
            _applier?.Dispose();
            _applier = null;

            var installDir = Path.TrimEndingDirectorySeparator(AppDomain.CurrentDomain.BaseDirectory);
            using var lease = AcquireUpdateLock(installDir);
            var updaterScript = Path.Combine(installDir, "portable-updater.ps1");
            if (!File.Exists(updaterScript))
                return Reject("Updater script is missing from this install.");

            // A leftover from a run that died between unpacking and copying would otherwise be copied over
            // as part of this one.
            var unpackDir = Path.Combine(installDir, PayloadStagingFolderName, Guid.NewGuid().ToString("N"));

            // Read as the caller, not as LocalSystem: the staging directory is the caller's to name, and
            // this process must not reach into it (or through a link in it, or out to a share) with its own
            // rights and credentials. What was read is then verified and unpacked from memory, so the files
            // can change afterwards without it mattering. Deleting the staging directory is the App's job;
            // it owns it, and a delete by LocalSystem of a path someone else chose is a delete of anything.
            byte[]? zip = null, signature = null;
            string? readError = null;
            string? callerHash = null;
            var read = false;
            pipe.RunAsClient(() =>
            {
                using var caller = WindowsIdentity.GetCurrent(ifImpersonating: true);
                if (caller?.User is not { } user) return;
                callerHash = CurrentUserIdentity.Hash(user.Value);
                read = UpdatePackage.TryReadStagedPackage(sourceDir, out zip, out signature, out readError);
            });
            if (callerHash == null)
                return Reject("Unable to identify the updating user.");
            if (!read)
                return Reject(readError ?? "Unusable update package.");

            if (!UpdatePackage.TryVerifyAndExtract(zip!, signature!, unpackDir, out var payloadDir, out var packageError))
                return Reject(packageError ?? "Unusable update package.");

            // Run the script in the system PowerShell host, which holds none of our binaries open.
            //
            // Recorded before the copier starts, because the copier stops this service and this service is
            // the only process that can hand the App back to the session at its own integrity level.
            var sessions = SelectAppSessions(installDir, sessionId, callerHash, RunningApps());
            UpdateRelaunchMarker.Write(sessionId, sessions, DateTimeOffset.UtcNow);

            // No user profile, no PATH lookup for the host; the script also restricts module discovery.
            var system32 = Environment.GetFolderPath(Environment.SpecialFolder.System);
            var arguments = $"-NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"{updaterScript}\" -Source \"{payloadDir}\" -Destination \"{installDir}\"";
            var powershell = Path.Combine(system32, "WindowsPowerShell", "v1.0", "powershell.exe");
            if (!SessionProcessLauncher.TryLaunch(sessionId, powershell, arguments, requestElevation: true,
                    detachFromConsole: false, out var pid, out var error, expectedUserHash: callerHash))
            {
                // Nothing was copied and this service stays running, so the note would only make some later
                // start of the service launch an App nobody asked for.
                UpdateRelaunchMarker.Clear();
                return Reject(error ?? "Could not start the updater.");
            }

            // Covers the handoff until the updater opens the same lock file. It acquires that lock
            // before stopping the service and holds it through copy/rollback and service restart.
            var previous = _applier;
            _applier = null;
            previous?.Dispose();
            var applier = Process.GetProcessById(pid);

            // The App quits as soon as it is told Ok, and only the copier can bring it back. A copier that
            // dies within a moment -- blocked by an execution policy, refused elevation, a broken script --
            // would take the App down with it and leave a stale relaunch note behind for the next service
            // start. Watching it for a moment turns that into a refusal the App can report while it is still
            // up; a real run keeps running, since it has to stop a service and copy the whole application.
            try
            {
                if (applier.WaitForExit((int)UpdaterStartGracePeriod.TotalMilliseconds))
                {
                    var exitCode = applier.ExitCode;
                    applier.Dispose();
                    UpdateRelaunchMarker.Clear();
                    if (exitCode != 0)
                        return Reject($"The updater stopped before it started (exit code {exitCode}).");
                    Logger.Log($"[UsnService] Update applier (PID {pid}) finished within the start grace period.");
                    return new PipeResponse { Kind = PipeResponseKind.Ok };
                }
            }
            catch (Exception ex)
            {
                Logger.Log($"[UsnService] Could not watch the update applier: {ex.Message}", LogLevel.Warn);
            }

            _applier = applier;

            Logger.Log($"[UsnService] Update applier launched (PID {pid}) into session {sessionId} for PID {callerPid}.");
            return new PipeResponse { Kind = PipeResponseKind.Ok };
        }
        catch (Exception ex)
        {
            Logger.Log($"[UsnService] ApplyUpdate error: {ex.Message}", LogLevel.Error);
            return new PipeResponse { Kind = PipeResponseKind.Error, Message = ex.Message };
        }
    }

    // The updater closes this installation's App in every session, including disconnected desktops.
    // Keep the verified caller first even if process enumeration races with its exit.
    internal static Dictionary<int, string> SelectAppSessions(string installDir, int callerSession, string callerHash,
        IEnumerable<(int Session, string? Image, string? UserHash)> running)
    {
        var sessions = new Dictionary<int, string> { [callerSession] = callerHash };
        var app = Path.Combine(installDir, "Lertaro.App.exe");
        foreach (var (session, image, userHash) in running)
        {
            if (session > 0 && userHash != null && app.Equals(image, StringComparison.OrdinalIgnoreCase))
                sessions.TryAdd(session, userHash);
        }
        return sessions;
    }

    private static IEnumerable<(int Session, string? Image, string? UserHash)> RunningApps()
    {
        var apps = new List<(int, string?, string?)>();
        Process[] processes;
        try { processes = Process.GetProcessesByName("Lertaro.App"); }
        catch (Exception ex)
        {
            Logger.Log($"[UpdateRelaunch] Could not enumerate other App sessions: {ex.Message}", LogLevel.Warn);
            return apps;
        }
        foreach (var process in processes)
        {
            using (process)
            {
                try
                {
                    var sid = PipeClientIdentity.GetProcessUser(process);
                    apps.Add((process.SessionId, process.MainModule?.FileName, sid == null ? null : CurrentUserIdentity.Hash(sid.Value)));
                }
                catch (Exception ex)
                {
                    Logger.Log($"[UpdateRelaunch] Could not inspect an App process: {ex.Message}", LogLevel.Warn);
                }
            }
        }
        return apps;
    }

    internal static FileStream AcquireUpdateLock(string installDirectory) =>
        new(Path.Combine(installDirectory, "update.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);

    private static PipeResponse Reject(string reason)
    {
        // Loud on purpose: a rejection here is either a mispaired install or something trying to use the
        // service as a way to write files it cannot write itself.
        Logger.Log($"[UsnService] Rejected ApplyUpdate: {reason}", LogLevel.Warn);
        return new PipeResponse { Kind = PipeResponseKind.Error, Message = reason };
    }
}
