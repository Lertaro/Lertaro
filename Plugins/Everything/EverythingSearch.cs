using System.Buffers;
using System.IO;
using System.Security.Principal;
using Lertaro.Core.Services.Installation;
using Lertaro.PluginSdk.Abstractions.Plugins;
using static Lertaro.Plugins.Everything.Native;

namespace Lertaro.Plugins.Everything;

internal static class EverythingSearch
{
    // Each search owns its IPC connection. Overlapping Quick and Full searches
    // cannot overwrite each other's query, viewport, results or cancellation.
    internal static IEnumerable<InstantResultItem> Find(string query, int limit, bool byUsage = false,
        string? instance = null, bool matchPath = false, bool matchCase = false)
    {
        if (limit <= 0 || string.IsNullOrWhiteSpace(query) || query.Contains('\0'))
            yield break;

        nint results;
        try
        {
            results = Request(instance, query, limit, byUsage, matchPath, matchCase);
        }
        catch (Exception e) when (e is DllNotFoundException or BadImageFormatException or EntryPointNotFoundException)
        {
            // Keep Lertaro's other search providers usable when the SDK isn't installed.
            yield break;
        }
        if (results == 0) yield break;

        try
        {
            var count = (int)Math.Min((nuint)limit, Everything3_GetResultListViewportCount(results));
            if (count == 0) yield break;

            var hidden = OtherProfiles();
            if (hidden == null) yield break;
            var buffer = ArrayPool<char>.Shared.Rent(32768);
            try
            {
                for (nuint i = 0; i < (nuint)count; i++)
                {
                    var path = ReadPath(results, i, buffer);
                    if (path == null) continue;

                    var folder = Everything3_IsFolderResult(results, i) != 0;
                    if (folder && path.Length == 2 && path[1] == ':') path += "\\";
                    if (!IsVisible(path, hidden)) continue;
                    var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
                    yield return new InstantResultItem
                    {
                        Title = name.Length == 0 ? path : name,
                        Description = Path.GetDirectoryName(path) ?? "",
                        ActionType = "Execute",
                        ActionArgument = path,
                        ResultKind = folder ? "Directory" : "File"
                    };
                }
            }
            finally { ArrayPool<char>.Shared.Return(buffer, clearArray: true); }
        }
        finally { Everything3_DestroyResultList(results); }
    }

    private static string[]? OtherProfiles()
    {
        try
        {
            using var caller = WindowsIdentity.GetCurrent();
            var sid = caller.User?.Value;
            return UserProfiles.Read().Where(p => p.Key != sid)
                .Select(p => Path.TrimEndingDirectorySeparator(p.Value)).ToArray();
        }
        catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            return null;
        }
    }

    // Everything bypasses the index service's profile filter. Only accept canonical
    // drive paths, without probing each hit (including offline or remote volumes).
    internal static bool IsVisible(string path, string[] hidden)
    {
        if (path.Length < 3 || !char.IsAsciiLetter(path[0]) || path[1] != ':' || path[2] != '\\' ||
            path.AsSpan(2).IndexOfAny('/', ':', '\0') >= 0 || path.Contains(@"\\") ||
            path.Contains(@"\..\") || path.EndsWith(@"\..", StringComparison.Ordinal) ||
            path.Contains(@"\.\") || path.EndsWith(@"\.", StringComparison.Ordinal)) return false;
        return !hidden.Any(root => path.StartsWith(root, StringComparison.OrdinalIgnoreCase) &&
            (path.Length == root.Length || path[root.Length] == '\\'));
    }

    private static nint Request(string? instance, string query, int limit, bool byUsage, bool matchPath, bool matchCase)
    {
        // null is the user's primary, unnamed instance. Never fall back to another index.
        var client = Everything3_ConnectW(instance);
        if (client == 0) return 0;

        var state = nint.Zero;
        try
        {
            state = Everything3_CreateSearchState();
            if (state == 0 || Everything3_SetSearchTextW(state, query) == 0) return 0;
            // This SDK build sets the viewport but always returns FALSE for this call.
            Everything3_SetSearchViewportCount(state, (nuint)limit);
            if (matchPath) Everything3_SetSearchMatchPath(state, 1);
            if (matchCase) Everything3_SetSearchMatchCase(state, 1);
            if (byUsage)
            {
                Everything3_SetSearchSortMix(state, 1);
                Everything3_SetSearchSort(state, RunCount, 0);
            }

            // ShutdownClient only interrupts this connection. Dispose the callback
            // before freeing the client, including when the timeout races the response.
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            using var cancel = deadline.Token.Register(() => Everything3_ShutdownClient(client));
            return Everything3_Search(client, state);
        }
        finally
        {
            if (state != 0) Everything3_DestroySearchState(state);
            Everything3_DestroyClient(client);
        }
    }
}
