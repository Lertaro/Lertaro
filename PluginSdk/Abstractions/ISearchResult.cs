namespace Lertaro.PluginSdk.Abstractions;

/// <summary>
/// Read-only search result data structure exposed to plugins.
/// </summary>
public interface ISearchResult
{
    /// <summary>Indexed allocation of the unnamed file stream, or null when unavailable.</summary>
    long? AllocatedSize => null;

    /// <summary>Name of the file or folder.</summary>
    string Name { get; }

    /// <summary>Full absolute path of the file or folder.</summary>
    string FullPath { get; }

    /// <summary>Directory context where the result action is invoked.</summary>
    string ContextDirectory { get; }

    /// <summary>True for menu items invoked from a file or folder picker, including nested menus.</summary>
    bool IsFileDialogContext => false;

    /// <summary>True when Quick Navigation supplied a default folder without an active directory.</summary>
    bool IsFallbackDirectory => false;

    /// <summary>True if this is a directory, false if a file.</summary>
    bool IsDir { get; }

    /// <summary>True if this search result represents an application.</summary>
    bool IsApplication { get; }

    /// <summary>
    /// Returns a custom highlight mask if supported.
    /// </summary>
    bool[]? GetHighlightMask(string text, string query) => null;

    /// <summary>
    /// Size/Created/Modified/Accessed, already known from the index for most file-index-backed
    /// results (no disk I/O or IPC needed) -- <c>default</c> for results this doesn't apply to (e.g.
    /// plugin-provided, non-file results). See <see cref="FileMetadata"/> for how to tell a
    /// genuinely-unknown value apart from a legitimate zero/default one.
    /// </summary>
    FileMetadata Metadata => default;

    /// <summary>
    /// The host-side instant result's <c>ActionArgument</c>, exactly as the instant provider emitted it
    /// (e.g. <c>activatewindow:12345</c>, <c>kill:4321</c>, <c>cc_exec:{...}</c>). This default is null.
    /// The host's own result type also reports it for other rows that hold one -- a searchable item's
    /// <c>ActionArgument</c> (a Start Menu app's path, for example), an application history row's launch
    /// path, an instant provider's row the host mapped as a file or folder (a content-search hit's path) --
    /// and null for every row that holds none or an empty one, such as index files and folders,
    /// favorites and plugin search actions, whose action is driven by <see cref="FullPath"/> and friends.
    /// Providers that act on what an instant result points at (rather than on a path) read this to identify
    /// that target, so test the kind (<see cref="IsInstantResult"/>) rather than assuming non-null means
    /// an instant result.
    /// </summary>
    string? InstantActionArgument => null;

    /// <summary>
    /// True when the host built this row as an instant result: a provider's answer that is not a file, a
    /// folder or an application (a calculator result, a process or window row, a system settings entry).
    /// Such a row's <see cref="FullPath"/> is a placeholder or, when rooted, only the path of its icon, so
    /// it says nothing about what the row is. An instant provider's row whose Execute target the host finds
    /// on disk, or whose fully qualified UNC or WSL target the item explicitly marks "File" or "Directory",
    /// is reported as that filesystem kind. Missing local targets and untyped remote targets stay instant.
    /// The default is false.
    /// </summary>
    bool IsInstantResult => false;
}
