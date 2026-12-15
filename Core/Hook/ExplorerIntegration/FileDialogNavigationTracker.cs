namespace Lertaro.Core.Hook;

internal sealed class FileDialogNavigationTracker
{
    private readonly HashSet<IntPtr> _seenDialogs = [];
    private string? _lastActiveExplorerPath;

    public string? LastActiveExplorerPath => _lastActiveExplorerPath;

    public void SetLastActiveExplorerPath(string? path)
    {
        if (string.Equals(path, _lastActiveExplorerPath, StringComparison.OrdinalIgnoreCase)) return;
        _lastActiveExplorerPath = path;
    }

    /// <summary>
    /// Records that a dialog is in front again. Only a real return from a path provider needs a fresh
    /// host read, and only after the dialog's first sighting: re-reading an unrelated remembered window
    /// on every dialog activation is wasted work.
    /// </summary>
    /// <remarks>
    /// This deliberately does NOT navigate the dialog. Following the last browsed folder used to drag a
    /// dialog back after the user had navigated it somewhere else, and the follow ran on its own task
    /// while holding the adapter's navigation gate against the user's own click.
    /// </remarks>
    public void NoteDialogSeen(IntPtr mainDialog, bool previousWasPathProvider, Func<string?>? readProviderPath = null)
    {
        if (_seenDialogs.Add(mainDialog))
        {
            if (_seenDialogs.Count > 100)
                _seenDialogs.RemoveWhere(hwnd => !ExplorerNativeHooks.IsWindow(hwnd));
            return;
        }

        if (previousWasPathProvider && readProviderPath?.Invoke() is { Length: > 0 } freshPath)
            SetLastActiveExplorerPath(freshPath);
    }

    public void Clear()
    {
        _seenDialogs.Clear();
        _lastActiveExplorerPath = null;
    }
}
