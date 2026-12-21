namespace Lertaro.Core.Hook;

internal sealed class FileDialogNavigationTracker
{
    private readonly Dictionary<IntPtr, string?> _lastProviderByDialog = [];
    private string? _lastActiveExplorerPath;

    public string? LastActiveExplorerPath => _lastActiveExplorerPath;

    public void SetLastActiveExplorerPath(string? path)
    {
        if (string.Equals(path, _lastActiveExplorerPath, StringComparison.OrdinalIgnoreCase)) return;
        _lastActiveExplorerPath = path;
    }

    /// <summary>
    /// Returns the folder to follow on reactivation. A direct return counts even if the same
    /// folder was visited again. After an intervening app, only follow a changed provider path.
    /// </summary>
    public string? NoteDialogSeen(IntPtr mainDialog, bool previousWasPathProvider,
        Func<string?>? readProviderPath = null, string? desktopPath = null)
    {
        if (!_lastProviderByDialog.TryGetValue(mainDialog, out var previous))
        {
            if (_lastProviderByDialog.Count >= 100)
                foreach (var hwnd in _lastProviderByDialog.Keys.Where(h => !ExplorerNativeHooks.IsWindow(h)).ToArray())
                    _lastProviderByDialog.Remove(hwnd);
            _lastProviderByDialog[mainDialog] = _lastActiveExplorerPath;
            return null;
        }

        if (previousWasPathProvider && readProviderPath?.Invoke() is { Length: > 0 } freshPath)
            SetLastActiveExplorerPath(freshPath);

        // Consume the visit even when following is disabled, so enabling it cannot replay an old trip.
        _lastProviderByDialog[mainDialog] = _lastActiveExplorerPath;
        if (desktopPath != null) return desktopPath;
        return previousWasPathProvider || !SameFolder(previous, _lastActiveExplorerPath) ? _lastActiveExplorerPath : null;
    }

    internal static string? FollowTarget(string? folder, string? current, bool enabled)
    {
        if (!enabled || string.IsNullOrEmpty(folder) || !Path.IsPathFullyQualified(folder) || SameFolder(folder, current))
            return null;
        // The Hook may not see the drive mapping. Never submit a folder as a file name.
        return Path.EndsInDirectorySeparator(folder) ? folder : folder + '\\';
    }

    private static bool SameFolder(string? left, string? right) =>
        string.Equals(left?.TrimEnd('\\', '/'), right?.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);

    public void Clear()
    {
        _lastProviderByDialog.Clear();
        _lastActiveExplorerPath = null;
    }
}
