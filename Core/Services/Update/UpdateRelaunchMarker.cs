using System.Security.Principal;
using System.Text.Json;

namespace Lertaro.Core.Services.Update;

/// <summary>
/// One-shot list of sessions to restore when the service starts after an in-app update.
/// </summary>
/// <remarks>
/// An update has to stop this service to unlock the files it replaces, so whatever has to happen after the
/// copy cannot live in the stopped service's memory, and it cannot be done by the copier either: the copier
/// runs elevated, and an elevated process handing a launch to the user's non-elevated shell is dropped by
/// UI Privilege Isolation (measured: the App simply never came back). The service restarting is the only
/// process that both outlives the copy and holds the privilege to start something at the session's own
/// integrity level, so the handover goes through a file.
///
/// ProgramData rather than the install directory because a portable copy's install directory is the user's
/// own data directory, and <see cref="Logger.SharedDataDir"/> resolves to the right place for both.
/// </remarks>
public static class UpdateRelaunchMarker
{
    /// <summary>
    /// How old a note may be and still be acted on. A leftover from an update that died would otherwise
    /// launch the App at some unrelated service start much later.
    /// </summary>
    internal static readonly TimeSpan FreshFor = TimeSpan.FromMinutes(5);

    private static string FilePath => Path.Combine(Logger.SharedDataDir, "update-relaunch");

    /// <summary>
    /// Records the request. Best effort: when this fails the App will not come back on its own after the
    /// update, so it says so at Error rather than swallowing it.
    /// </summary>
    /// <remarks>
    /// Deleted first so the note is created afresh by this process and carries its owner: a note left
    /// behind by anyone else keeps that owner through an overwrite, and <see cref="TryTake"/> refuses it.
    /// </remarks>
    internal static void Write(int callerSession, Dictionary<int, string> sessions, DateTimeOffset now)
    {
        try
        {
            Directory.CreateDirectory(Logger.SharedDataDir);
            File.Delete(FilePath);
            File.WriteAllText(FilePath, Format(callerSession, sessions, now));
        }
        catch (Exception ex)
        {
            Logger.Log($"[UpdateRelaunch] Could not record the pending relaunch: {ex.Message}", LogLevel.Error);
        }
    }

    /// <summary>
    /// Drops the note without acting on it, for the path where the copier never started.
    /// </summary>
    public static void Clear()
    {
        try
        {
            if (File.Exists(FilePath))
                File.Delete(FilePath);
        }
        catch (Exception ex)
        {
            Logger.Log($"[UpdateRelaunch] Could not discard the pending relaunch: {ex.Message}", LogLevel.Warn);
        }
    }

    /// <summary>
    /// Reads and consumes the note, whether or not it is acted on -- a note is only ever for one start-up.
    /// </summary>
    /// <remarks>
    /// The note decides which session gets a process started in it, so only a note this service (or an
    /// administrator) wrote is acted on: the directory it lives in has not always been closed to other
    /// users, and one of them could otherwise pick the session. Which program starts is not read from the
    /// note at all; the caller always starts its own install's App.
    /// </remarks>
    public static bool TryTake(out Dictionary<int, string?> sessions, DateTimeOffset now)
    {
        sessions = [];

        string content;
        SecurityIdentifier? owner;
        try
        {
            if (!File.Exists(FilePath))
                return false;

            owner = new FileInfo(FilePath).GetAccessControl().GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier;
            content = File.ReadAllText(FilePath);
            File.Delete(FilePath);
        }
        catch (Exception ex)
        {
            Logger.Log($"[UpdateRelaunch] Could not read the pending relaunch: {ex.Message}", LogLevel.Warn);
            return false;
        }

        if (owner is null || !IsTrustedOwner(owner))
        {
            Logger.Log($"[UpdateRelaunch] Rejected a relaunch note owned by {owner?.Value ?? "nobody"}; only SYSTEM or Administrators may write it.", LogLevel.Warn);
            return false;
        }

        return TryParse(content, now, out sessions);
    }

    /// <summary>
    /// Whether a note owned by <paramref name="owner"/> can have come from this service. A file LocalSystem
    /// creates is owned by LocalSystem or, depending on the token's default owner, by Administrators.
    /// </summary>
    internal static bool IsTrustedOwner(SecurityIdentifier owner) =>
        owner.IsWellKnown(WellKnownSidType.LocalSystemSid) || owner.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid);

    // Old services ignore the third field (formerly an executable path), so rollback still restores the caller.
    internal static string Format(int callerSession, Dictionary<int, string> sessions, DateTimeOffset now) =>
        $"{now.UtcTicks}\t{callerSession}\tv2:{JsonSerializer.Serialize(sessions)}";

    internal static bool TryParse(string content, DateTimeOffset now, out Dictionary<int, string?> sessions)
    {
        sessions = [];
        var parts = content.Split('\t', 3);
        if (parts.Length < 2)
            return false;

        if (!long.TryParse(parts[0], out var writtenTicks) ||
            writtenTicks <= 0 || writtenTicks > DateTime.MaxValue.Ticks)
            return false;

        if (!int.TryParse(parts[1], out var session) || session <= 0)
            return false;

        var age = now - new DateTimeOffset(writtenTicks, TimeSpan.Zero);

        // A note from the future is as untrustworthy as an old one: a clock that moved backwards (an NTP
        // correction, a dead CMOS battery) must not make some much later start of the service launch an App.
        if (age < TimeSpan.Zero || age > FreshFor)
        {
            Logger.Log($"[UpdateRelaunch] Discarded a relaunch note (age {age}).", LogLevel.Warn);
            return false;
        }

        if (parts.Length == 2 || !parts[2].StartsWith("v2:", StringComparison.Ordinal))
        {
            sessions[session] = null; // Legacy notes only identified the updater's session.
            return true;
        }

        try
        {
            var saved = JsonSerializer.Deserialize<Dictionary<int, string?>>(parts[2].AsSpan(3));
            if (saved == null || !saved.ContainsKey(session)) return false;
            foreach (var (id, hash) in saved)
            {
                if (id <= 0 || hash is not { Length: 64 } || !hash.All(char.IsAsciiHexDigit))
                    return false;
            }
            sessions = saved;
            return true;
        }
        catch (JsonException) { return false; }
    }
}
