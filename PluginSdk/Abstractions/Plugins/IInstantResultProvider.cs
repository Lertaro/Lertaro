namespace Lertaro.PluginSdk.Abstractions.Plugins;

/// <summary>
/// Represents a provider that can process the search query in real-time
/// and output instant results directly to the search result list.
/// </summary>
public interface IInstantResultProvider : IPluginComponent
{


    /// <summary>
    /// Processes the query and returns instant result items.
    /// Returns null or empty if this query is not handled by the provider.
    /// </summary>
    IEnumerable<InstantResultItem> GetInstantResults(string query);

    /// <summary>Directory captured for this search. Existing providers keep their original entry point.</summary>
    IEnumerable<InstantResultItem> GetInstantResults(string query, string? contextDirectory) => GetInstantResults(query);

    /// <summary>Opt in to the explorer inline window; command providers can use its directory context.</summary>
    bool SupportsInlineSearch => false;

    /// <summary>
    /// Returns a custom highlight mask if supported.
    /// </summary>
    bool[]? GetHighlightMask(string text, string query) => null;

    /// <summary>
    /// Returns this provider's configured leading trigger words, read fresh on each call. Empty means the
    /// provider matches query content without a trigger.
    ///
    /// The host strips a trigger from file/application queries and highlights, while GetInstantResults
    /// receives the original text. Use Services.TriggerWord so both agree on recognition. The host strips
    /// only when an argument follows; ISearchResultAction may also activate a bare keyword or complete a
    /// partial keyword.
    /// </summary>
    IReadOnlyList<string> QueryTriggerKeywords => [];
}

/// <summary>
/// Represents an individual instant result item to be displayed in the results list.
/// </summary>
public class InstantResultItem
{
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;

    /// <summary>Optional vector path string for a custom icon.</summary>
    public string? IconData { get; set; }

    /// <summary>Optional custom hex color (e.g. #3399FF) for the vector icon.</summary>
    public string? IconColor { get; set; }

    /// <summary>
    /// Action to perform when double clicked or entered.
    /// "Copy" (copy ActionArgument to clipboard),
    /// "Execute" (run command/script),
    /// "None"
    /// </summary>
    public string ActionType { get; set; } = "Copy";

    /// <summary>The argument associated with the action (e.g. the text to copy).</summary>
    public string ActionArgument { get; set; } = string.Empty;

    /// <summary>Optional "File" or "Directory" kind for a fully qualified UNC or WSL Execute target.
    /// The host avoids probing these paths and keeps untyped results as instant rows.</summary>
    public string? ResultKind { get; set; }

    /// <summary>Optional custom text to fill the search box with when Tab is pressed.</summary>
    public string? TabCompletion { get; set; }

    /// <summary>
    /// Optional pre-loaded icon as a GDI HBITMAP (Win32 handle), taking priority over IconData when
    /// set. The host takes ownership and calls DeleteObject once it's done with it -- do not reuse or
    /// free this handle yourself after handing it over. Mirrors SearchableItem.HBitmapIcon.
    /// </summary>
    public IntPtr HBitmapIcon { get; set; }

    /// <summary>
    /// Optional direct execution callback invoked when this result is selected.
    /// </summary>
    public Action? OnExecute { get; set; }

    /// <summary>
    /// Optional execution callback returning whether the search window should hide (true) or stay open (false).
    /// </summary>
    public Func<bool>? OnExecuteFunc { get; set; }

    /// <summary>Asynchronous execution returning whether to hide the search window; takes precedence over synchronous callbacks.</summary>
    public Func<ValueTask<bool>>? OnExecuteAsync { get; set; }

    /// <summary>Suppresses file and custom previews for this result.</summary>
    public bool SuppressPreview { get; set; }
}
