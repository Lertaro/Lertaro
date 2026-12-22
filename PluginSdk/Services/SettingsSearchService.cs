namespace Lertaro.PluginSdk.Services;

/// <summary>
/// A decoupled service that exposes the host's static list of searchable settings entries to plugins,
/// so a plugin can offer its own "jump straight to a specific setting" feature without a direct
/// reference to the host app (plugins can't reference the App project).
/// </summary>
public static class SettingsSearchService
{
    /// <summary>
    /// Delegate function set by the main application to enumerate every currently-reachable settings
    /// entry. The host uses each entry's opaque index when it receives a direct navigation request.
    /// </summary>
    public static Func<IReadOnlyList<SettingsSearchEntryInfo>> GetEntriesFunc { get; set; } = () => Array.Empty<SettingsSearchEntryInfo>();

    /// <summary>Delegate function set by the host to invalidate its cached entry snapshot.</summary>
    public static Action? InvalidateFunc { get; set; }

    /// <summary>
    /// Delegate function set by the host to run its unified multi-field semantic ranker (label,
    /// colloquial aliases, breadcrumb, description, and cross-field multi-term matching) over the
    /// searchable settings catalog.
    /// </summary>
    public static Func<string, IReadOnlyList<SettingsSearchEntryInfo>>? SearchFunc { get; set; }

    /// <summary>
    /// Gets every currently-reachable settings entry.
    /// </summary>
    public static IReadOnlyList<SettingsSearchEntryInfo> GetEntries() => GetEntriesFunc();

    /// <summary>
    /// Searches settings entries using the host's unified multi-field ranker when wired.
    /// </summary>
    public static IReadOnlyList<SettingsSearchEntryInfo> Search(string query) =>
        SearchFunc != null ? SearchFunc(query) : Array.Empty<SettingsSearchEntryInfo>();

    /// <summary>Notifies the host that the searchable settings entry list may have changed.</summary>
    public static void Invalidate() => InvalidateFunc?.Invoke();
}

/// <summary>
/// One searchable settings entry, as exposed to plugins.
/// </summary>
/// <param name="Label">The setting's translated display label.</param>
/// <param name="Breadcrumb">The translated "Section &gt; Tab &gt; SubTab" path this entry lives under.</param>
/// <param name="Index">This entry's position in the host's internal list. It is not stable across app
/// restarts or settings-page changes, and is only meaningful within the same running process.</param>
/// <param name="Description">Optional translated short description shown as subtitle and searched at lower weight.</param>
/// <param name="Aliases">Optional translated colloquial keywords searched alongside the label.</param>
/// <param name="MatchedAlias">Optional colloquial alias token that matched the current search query.</param>
public sealed record SettingsSearchEntryInfo(
    string Label,
    string Breadcrumb,
    int Index,
    string Description = "",
    string Aliases = "",
    string MatchedAlias = "");
