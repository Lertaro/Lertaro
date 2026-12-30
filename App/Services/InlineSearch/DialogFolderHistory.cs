using System.Collections.Concurrent;
using System.IO;
using System.Text.Json;
using Lertaro.Core;
using Lertaro.Core.Hook;

namespace Lertaro.App.Services.InlineSearch;

public readonly record struct DialogFolderVisit(string Program, string Folder);

// Visits are independent of search frequency and learned queries. The first row is the newest.
internal sealed class DialogFolderHistory(string filePath)
{
    internal static DialogFolderHistory Current { get; } =
        new(Path.Combine(Logger.UserDataDir, "dialog-folder-history.json"));

    private readonly object _gate = new();
    private volatile DialogFolderVisit[]? _entries;
    private readonly ConcurrentDictionary<string, (int Id, string Folder)> _pending = new(StringComparer.OrdinalIgnoreCase);
    private int _generation;
    internal event Action? Changed;

    internal static string? ProgramFor(nint hwnd)
    {
        if (hwnd == 0) return null;
        ExplorerNativeHooks.GetWindowThreadProcessId(hwnd, out var pid);
        return pid != Environment.ProcessId && ProcessNameResolver.TryGetImagePath(pid, out var path) ? path : null;
    }

    internal IReadOnlyList<DialogFolderVisit> Snapshot()
    {
        if (_entries is { } loaded) return loaded;
        lock (_gate)
        {
            if (_entries != null) return _entries;
            try
            {
                return _entries = Normalize(JsonSerializer.Deserialize<DialogFolderVisit[]>(File.ReadAllText(filePath)) ?? [], UserSettings.MaxDialogFolderHistory);
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { return _entries = []; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                Logger.Log($"[DialogFolderHistory] Cannot read history: {ex.Message}", LogLevel.Warn);
                return [];
            }
        }
    }

    internal IEnumerable<string> Folders(string? program, UserSettings settings)
    {
        if (!settings.EnableDialogFolderHistory || string.IsNullOrEmpty(program)) return [];
        return Snapshot().Where(v => v.Program.Equals(program, StringComparison.OrdinalIgnoreCase))
            .Take(settings.DialogFolderHistoryLimit).Select(v => v.Folder);
    }

    // The dialog can report several intermediate paths during initialization and Quick Switch.
    // Capture its identity before handing off to the worker, never from the later foreground window.
    internal async Task ObserveAsync(string program, string folder, UserSettings settings)
    {
        if (!settings.EnableDialogFolderHistory || !ValidPath(program) || !ValidPath(folder)) return;
        var pending = (Interlocked.Increment(ref _generation), NormalizeFolder(folder));
        _pending[program] = pending;
        await Task.Delay(600).ConfigureAwait(false);
        lock (_gate)
        {
            if (!_pending.TryRemove(KeyValuePair.Create(program, pending)) || !settings.EnableDialogFolderHistory) return;
            try
            {
                var visits = Snapshot().Prepend(new DialogFolderVisit(program, folder));
                if (_entries == null || !Save(visits, settings.DialogFolderHistoryLimit)) return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Logger.Log($"[DialogFolderHistory] Cannot save history: {ex.Message}", LogLevel.Warn);
                return;
            }
        }
        Changed?.Invoke();
    }

    // Apply only the rows edited in Settings so visits made while it was open survive.
    internal void Apply(UserSettings settings, bool enabled, int limit, IReadOnlySet<DialogFolderVisit> removed, bool clear)
    {
        lock (_gate)
        {
            if (!enabled || clear) _pending.Clear();
            foreach (var visit in removed)
            {
                if (_pending.TryGetValue(visit.Program, out var pending) &&
                    pending.Folder.Equals(visit.Folder, StringComparison.OrdinalIgnoreCase))
                    _pending.TryRemove(KeyValuePair.Create(visit.Program, pending));
            }
            if (clear || removed.Count > 0 || limit != settings.DialogFolderHistoryLimit)
            {
                if (clear) Save([], limit);
                else
                {
                    var visits = Snapshot();
                    if (_entries != null) Save(visits.Where(v => !removed.Contains(v)), limit);
                }
            }
            settings.EnableDialogFolderHistory = enabled;
            settings.DialogFolderHistoryLimit = limit;
        }
    }

    private bool Save(IEnumerable<DialogFolderVisit> visits, int limit)
    {
        var next = Normalize(visits, limit);
        if (_entries != null && _entries.SequenceEqual(next)) return false;
        AtomicFileStore.Write(filePath, JsonSerializer.Serialize(next));
        _entries = next;
        return true;
    }

    private static readonly char[] InvalidPathChars = Path.GetInvalidPathChars();
    private static bool ValidPath(string? path) =>
        !string.IsNullOrWhiteSpace(path) && Path.IsPathFullyQualified(path) && path.IndexOfAny(InvalidPathChars) < 0;

    private static string NormalizeFolder(string folder) => Path.TrimEndingDirectorySeparator(folder.Replace('/', '\\'));

    private static DialogFolderVisit[] Normalize(IEnumerable<DialogFolderVisit> visits, int limit)
    {
        var programs = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        var result = new List<DialogFolderVisit>();
        foreach (var visit in visits)
        {
            if (!ValidPath(visit.Program) || !ValidPath(visit.Folder)) continue;
            if (!programs.TryGetValue(visit.Program, out var folders))
                programs[visit.Program] = folders = new(StringComparer.OrdinalIgnoreCase);
            var folder = NormalizeFolder(visit.Folder);
            if (folders.Count < limit && folders.Add(folder))
                result.Add(visit with { Folder = folder });
        }
        return result.ToArray();
    }
}
