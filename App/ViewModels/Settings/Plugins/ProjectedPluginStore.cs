using Lertaro.App.Helpers;
using Lertaro.Core;

namespace Lertaro.App.ViewModels.Settings.Plugins;

public enum ProjectedPluginStatus
{
    Ready,
    Disabled,
    PendingEnable,
    Missing
}

/// <summary>
/// Lazily caches single-plugin ViewModels projected onto primary Settings pages (such as CoreExtensions
/// and ContentSearch) without forcing a full-assembly plugin scan, and shares those exact instances with
/// <see cref="PluginManagementViewModel"/> once the Plugins page is visited.
/// </summary>
public sealed class ProjectedPluginStore
{
    public const string CoreExtensionsDll = "Lertaro.Plugins.CoreExtensions.dll";
    public const string ContentSearchDll = "Lertaro.Plugins.ContentSearch.dll";

    private static readonly Dictionary<string, HashSet<string>> ProjectedFieldKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        [CoreExtensionsDll] = new(StringComparer.OrdinalIgnoreCase)
        {
            "CommandGroup",
            "ThumbnailGroup",
            "CustomFoldersGroup",
            "RecentFilesGroup",
            "SearchSettingsTrigger",
            "InlineSearchGroup",
            "SearchFiltersGroup",
            "CustomFiltersGroup"
        },
        [ContentSearchDll] = new(StringComparer.OrdinalIgnoreCase)
        {
            "TriggerKeyword",
            "MonitoredFolders",
            "IndexedExtensions",
            "MaxFileSizeMb",
            "MaxIndexSizeMb",
            "ExcludedNamePatterns",
            "ClearIndex",
            "RebuildIndex"
        }
    };

    /// <summary>Returns whether a plugin config group/field is projected onto a primary Settings page
    /// so dynamic search skips duplicating it and the Plugins page treats it as read-only.</summary>
    public static bool IsProjectedConfigField(string? dllFileName, string? fieldKey) =>
        !string.IsNullOrEmpty(dllFileName)
        && !string.IsNullOrEmpty(fieldKey)
        && ProjectedFieldKeys.TryGetValue(dllFileName, out var keys)
        && keys.Contains(fieldKey);

    private readonly UserSettings _userSettings;
    private readonly Func<string, UserSettings, PluginInfoViewModel?> _loader;
    private readonly Func<char>? _getTokenPrefix;
    private readonly Dictionary<string, PluginInfoViewModel> _cache = new(StringComparer.OrdinalIgnoreCase);

    public ProjectedPluginStore(UserSettings userSettings, Func<char>? getTokenPrefix = null)
        : this(userSettings, PluginLoaderHelper.BuildSinglePlugin, getTokenPrefix)
    {
    }

    internal ProjectedPluginStore(
        UserSettings userSettings,
        Func<string, UserSettings, PluginInfoViewModel?> loader,
        Func<char>? getTokenPrefix = null)
    {
        _userSettings = userSettings;
        _loader = loader;
        _getTokenPrefix = getTokenPrefix;
    }

    internal IEnumerable<string> ValidationErrors =>
        _cache.Values.SelectMany(p => p.ConfigFields).SelectMany(f => f.Validation.Errors);

    internal IEnumerable<PluginConfigFieldViewModel> LoadedFields =>
        _cache.Values.SelectMany(p => p.ConfigFields).SelectMany(f => f.Validation.LoadedFields());

    /// <summary>Returns an already-loaded plugin instance from <paramref name="loadedPlugins"/> or lazily
    /// builds and caches only that plugin.</summary>
    public PluginInfoViewModel? GetOrLoad(string dllFileName, IEnumerable<PluginInfoViewModel>? loadedPlugins = null)
    {
        if (string.IsNullOrWhiteSpace(dllFileName))
            return null;

        if (_cache.TryGetValue(dllFileName, out var cached))
            return cached;

        var existing = loadedPlugins?.FirstOrDefault(p =>
            p.DllFileName.Equals(dllFileName, StringComparison.OrdinalIgnoreCase));
        if (existing != null)
        {
            AttachTokenPrefix(existing);
            _cache[dllFileName] = existing;
            return existing;
        }

        var built = _loader(dllFileName, _userSettings);
        if (built != null)
        {
            AttachTokenPrefix(built);
            _cache[dllFileName] = built;
        }
        return built;
    }

    private void AttachTokenPrefix(PluginInfoViewModel plugin)
    {
        if (_getTokenPrefix == null) return;
        foreach (var field in plugin.ConfigFields)
            field.GetTokenPrefix = _getTokenPrefix;
    }

    /// <summary>Replaces matching newly-scanned plugins with already-projected live instances so edits
    /// staged on primary pages and edits on the Plugins page operate on the same ViewModel.</summary>
    internal List<PluginInfoViewModel> MergeIntoLoadedList(List<PluginInfoViewModel> scanned)
    {
        if (_cache.Count == 0)
            return scanned;

        for (var i = 0; i < scanned.Count; i++)
        {
            if (_cache.TryGetValue(scanned[i].DllFileName, out var live))
                scanned[i] = live;
        }

        return scanned;
    }

    /// <summary>Resolves projected config fields from a plugin by optional group key and/or field keys.
    /// When <paramref name="groupKey"/> is given, returns that group's children (or filtered by
    /// <paramref name="fieldKeys"/>); when only <paramref name="fieldKeys"/> is given, resolves fields
    /// anywhere in the plugin's config tree in the requested order.</summary>
    public static IReadOnlyList<PluginConfigFieldViewModel> ResolveFields(
        PluginInfoViewModel? plugin,
        string? groupKey = null,
        IReadOnlyList<string>? fieldKeys = null)
    {
        if (plugin == null || plugin.ConfigFields.Count == 0)
            return [];

        if (!string.IsNullOrWhiteSpace(groupKey))
        {
            var group = FindFieldByKey(plugin.ConfigFields, groupKey);
            if (group == null)
                return [];

            var source = group.Children is { Count: > 0 } ? (IEnumerable<PluginConfigFieldViewModel>)group.Children : [group];
            if (fieldKeys is not { Count: > 0 })
                return source.ToList();

            return fieldKeys
                .Select(key => FindFieldByKey(source, key))
                .Where(f => f != null)
                .Cast<PluginConfigFieldViewModel>()
                .ToList();
        }

        if (fieldKeys is { Count: > 0 })
        {
            return fieldKeys
                .Select(key => FindFieldByKey(plugin.ConfigFields, key))
                .Where(f => f != null)
                .Cast<PluginConfigFieldViewModel>()
                .ToList();
        }

        return plugin.ConfigFields.ToList();
    }

    public IEnumerable<PluginInfoViewModel> CachedPlugins => _cache.Values;

    public ProjectedPluginStatus ResolvePluginStatus(string dllFileName, IEnumerable<PluginInfoViewModel>? loadedPlugins = null)
    {
        var plugin = GetOrLoad(dllFileName, loadedPlugins);
        if (plugin == null)
            return ProjectedPluginStatus.Missing;

        if (!plugin.IsPluginEnabled)
            return ProjectedPluginStatus.Disabled;

        return plugin.ConfigFields.Count > 0
            ? ProjectedPluginStatus.Ready
            : ProjectedPluginStatus.PendingEnable;
    }

    public bool EnablePlugin(string dllFileName, IEnumerable<PluginInfoViewModel>? loadedPlugins = null)
    {
        var plugin = GetOrLoad(dllFileName, loadedPlugins);
        if (plugin == null)
            return false;

        plugin.IsPluginEnabled = true;
        return true;
    }

    public void CommitPendingConfigs()
    {
        if (_cache.Count == 0)
            return;
        PluginManagementViewModel.SavePluginEnablement(_userSettings, _cache.Values);
        var disabled = new HashSet<string>(_userSettings.DisabledPluginComponents, StringComparer.OrdinalIgnoreCase);
        var componentsChanged = false;
        foreach (var c in _cache.Values.SelectMany(p => p.RawComponents).Where(c => c.IsToggleable && c.IsDirty))
        {
            if (c.IsEnabled) disabled.Remove(c.ComponentId);
            else disabled.Add(c.ComponentId);
            componentsChanged = true;
        }
        if (componentsChanged)
            _userSettings.DisabledPluginComponents = disabled.ToList();
        PluginConfigCommitSupport.CommitPending(_cache.Values);
    }

    public void RollbackAll()
    {
        foreach (var plugin in _cache.Values)
            plugin.RollbackConfig();
    }

    public void NotifyLanguageChanged()
    {
        foreach (var plugin in _cache.Values)
        {
            foreach (var field in Flatten(plugin.ConfigFields))
                field.NotifyLanguageChanged();
        }
    }

    private static PluginConfigFieldViewModel? FindFieldByKey(
        IEnumerable<PluginConfigFieldViewModel> fields,
        string key)
    {
        foreach (var field in fields)
        {
            if (field.SchemaField.Key.Equals(key, StringComparison.OrdinalIgnoreCase))
                return field;

            if (field.Children is { Count: > 0 })
            {
                var nested = FindFieldByKey(field.Children, key);
                if (nested != null)
                    return nested;
            }
        }
        return null;
    }

    private static IEnumerable<PluginConfigFieldViewModel> Flatten(IEnumerable<PluginConfigFieldViewModel> fields)
    {
        foreach (var field in fields)
        {
            yield return field;
            if (field.Children is { Count: > 0 })
            {
                foreach (var child in Flatten(field.Children))
                    yield return child;
            }
        }
    }
}
