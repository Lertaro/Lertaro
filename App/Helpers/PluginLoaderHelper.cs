using System.Globalization;
using System.IO;
using System.Reflection;
using Lertaro.App.Services;
using Lertaro.App.ViewModels.Settings.Plugins;
using Lertaro.Core;
using Lertaro.PluginSdk.Abstractions;
using Lertaro.PluginSdk.Abstractions.Plugins;
using Lertaro.PluginSdk.Registries;

using Lertaro.App.Services.Plugin;

using Lertaro.Core.SearchIndex;
namespace Lertaro.App.Helpers;

public static class PluginLoaderHelper
{
    // assembly -> its types. GetTypes() forces every type in the assembly to load and is the single
    // most expensive call in this class, and BuildPluginList asked for it per assembly twice
    // (GetPluginDisplayName and ResolveConfigurable) -- plus once more in BuildSchemaDefaultsMap.
    // A loaded assembly's type set never changes, so this is safe to keep for the process lifetime.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Assembly, Type[]> TypesCache = new();

    internal static Type[] GetCachedTypes(Assembly assembly) =>
        TypesCache.GetOrAdd(assembly, static a =>
        {
            try { return a.GetTypes(); }
            // ReflectionTypeLoadException is what a plugin whose own dependency is missing throws; the
            // types that DID load are still usable, and dropping the whole plugin here would hide it from
            // the page entirely instead of showing what it does provide.
            catch (ReflectionTypeLoadException ex) { return ex.Types.Where(t => t != null).ToArray()!; }
        });

    public static List<PluginInfoViewModel> BuildPluginList(UserSettings userSettings)
    {
        var result = new List<PluginInfoViewModel>();
        var manager = PluginManager.Instance;
        var disabledSet = new HashSet<string>(userSettings.DisabledPluginComponents);

        var pluginsDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Plugins");
        if (!Directory.Exists(pluginsDir))
        {
            return result;
        }

        // Only actual plugin entry assemblies (Lertaro.Plugins.*.dll) are processed; dependency DLLs are
        // resolved implicitly from the plugin's own directory and are not plugin candidates.
        var loadedAssemblies = AppDomain.CurrentDomain.GetAssemblies()
            .Where(a => !a.IsDynamic && a.Location.StartsWith(pluginsDir, StringComparison.OrdinalIgnoreCase)
                && Path.GetFileNameWithoutExtension(a.Location).StartsWith("Lertaro.Plugins.", StringComparison.OrdinalIgnoreCase))
            .ToList();

        foreach (var assembly in loadedAssemblies)
        {
            var vm = BuildPluginFromAssembly(assembly, manager, disabledSet, userSettings);
            if (vm != null)
                result.Add(vm);
        }

        AddDisabledPlugins(result, pluginsDir, userSettings);

        // Sorted here rather than at the one list that displays it, so the settings search index, which
        // builds from this same call, offers plugins in the order the page will show them.
        return SortForDisplay(result);
    }

    /// <summary>Builds a single plugin's ViewModel by DLL filename without reflecting over other plugin
    /// assemblies, keeping first-class settings pages that project CoreExtensions or ContentSearch fields
    /// off the full plugin scan path.</summary>
    public static PluginInfoViewModel? BuildSinglePlugin(string dllFileName, UserSettings userSettings)
    {
        if (string.IsNullOrWhiteSpace(dllFileName))
            return null;

        var pluginsDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Plugins");
        if (!Directory.Exists(pluginsDir))
            return null;

        var assembly = AppDomain.CurrentDomain.GetAssemblies()
            .FirstOrDefault(a => !a.IsDynamic
                && a.Location.StartsWith(pluginsDir, StringComparison.OrdinalIgnoreCase)
                && Path.GetFileName(a.Location).Equals(dllFileName, StringComparison.OrdinalIgnoreCase));

        if (assembly != null)
        {
            var disabledSet = new HashSet<string>(userSettings.DisabledPluginComponents);
            return BuildPluginFromAssembly(assembly, PluginManager.Instance, disabledSet, userSettings);
        }

        if (!userSettings.DisabledPluginAssemblies.Contains(dllFileName, StringComparer.OrdinalIgnoreCase))
            return null;

        var file = Directory.EnumerateFiles(pluginsDir, dllFileName, SearchOption.AllDirectories).FirstOrDefault();
        if (file == null)
            return null;

        var metadata = PluginMetadataReader.Read(file, TranslationManager.Instance.CurrentCulture);
        return new PluginInfoViewModel(metadata.Name, metadata.Version, dllFileName, metadata.SdkVersion, [], [],
            description: metadata.Description, isPluginEnabled: false);
    }

    private static PluginInfoViewModel? BuildPluginFromAssembly(
        Assembly assembly,
        PluginManager manager,
        HashSet<string> disabledSet,
        UserSettings userSettings)
    {
        var dllName = Path.GetFileName(assembly.Location);
        var sdkVersion = "1.0.0";
        var referencedSdk = assembly.GetReferencedAssemblies()
            .FirstOrDefault(r => r.Name != null && r.Name.Equals("PluginSdk", StringComparison.OrdinalIgnoreCase));
        if (referencedSdk?.Version != null)
            sdkVersion = referencedSdk.Version.ToString(3);

        var pluginName = GetPluginDisplayName(assembly, manager, out var pluginInstance);
        var pluginVersion = assembly.GetName().Version?.ToString(3) ?? "1.0.0";

        var components = new List<PluginComponentViewModel>();
        if (pluginInstance != null)
            components = PluginComponentBuilder.BuildComponents(pluginInstance, dllName, manager, disabledSet);
        else
            PluginComponentBuilder.AddAssemblyProviders(components, assembly, dllName, manager, disabledSet);

        var configFields = new List<PluginConfigFieldViewModel>();
        var schema = TryLoadConfigFields(assembly, dllName, pluginInstance, userSettings, configFields);

        // Skip assemblies that registered nothing at all (bundled dependency DLLs alongside a plugin).
        if (components.Count == 0 && configFields.Count == 0)
            return null;

        var description = GetPluginDescription(assembly, pluginInstance);
        return new PluginInfoViewModel(
            pluginName,
            pluginVersion,
            dllName,
            sdkVersion,
            components,
            configFields,
            description,
            schema?.OnSave,
            schema?.OnRollback,
            pluginInstance?.WebsiteUrl,
            pluginInstance?.WebsiteLabel,
            !userSettings.DisabledPluginAssemblies.Contains(dllName, StringComparer.OrdinalIgnoreCase));
    }

    internal static void AddDisabledPlugins(List<PluginInfoViewModel> result, string pluginsDir, UserSettings userSettings)
    {
        // A disabled plugin must remain manageable without executing constructors or config callbacks.
        foreach (var file in Directory.EnumerateFiles(pluginsDir, "Lertaro.Plugins.*.dll", SearchOption.AllDirectories))
        {
            var dllName = Path.GetFileName(file);
            if (!userSettings.DisabledPluginAssemblies.Contains(dllName, StringComparer.OrdinalIgnoreCase)
                || result.Any(p => p.DllFileName.Equals(dllName, StringComparison.OrdinalIgnoreCase))) continue;
            var metadata = PluginMetadataReader.Read(file, TranslationManager.Instance.CurrentCulture);
            result.Add(new PluginInfoViewModel(metadata.Name, metadata.Version, dllName, metadata.SdkVersion, [], [],
                description: metadata.Description, isPluginEnabled: false));
        }
    }

    internal static string GetPluginDescription(Assembly assembly, IPlugin? plugin)
    {
        var description = plugin != null ? PluginComponentBuilder.GetDescriptionWithFallback(plugin) : string.Empty;
        return !string.IsNullOrWhiteSpace(description) ? description
            : PluginMetadataReader.Read(assembly.Location, TranslationManager.Instance.CurrentCulture).Description;
    }

    /// <summary>Final display order of the plugin list: the core plugin first, then name, with the pinned
    /// galleries last. Fully-disabled plugins stay in place here -- sinking them is a separate toggle on the
    /// page, not part of the load order (a plugin must not jump just because its last component was
    /// toggled).</summary>
    internal static List<PluginInfoViewModel> SortForDisplay(IEnumerable<PluginInfoViewModel> plugins) => plugins
        .OrderBy(SortsLast)
        .ThenBy(p => SortsFirst(p) ? 0 : 1)
        .ThenBy(p => p, DisplayNameOrder())
        .ToList();

    /// <summary>Whether the plugin sits before every other one in whichever enabled/disabled block it is
    /// currently in. The core plugin is the one the page explains the rest of, so it leads while enabled and
    /// leads the disabled tail once the user turns it off -- it never jumps above the enabled block.</summary>
    internal static bool SortsFirst(PluginInfoViewModel plugin) =>
        plugin.DllFileName.Equals("Lertaro.Plugins.CoreExtensions.dll", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether the plugin sits after every other one, in both sort modes. These two galleries own
    /// no toggleable component, so the enabled/disabled split can never move them; keyed on the DLL file
    /// name rather than the display name so the rule holds when the name is localized.</summary>
    internal static bool SortsLast(PluginInfoViewModel plugin) => AlwaysLastDlls.Contains(plugin.DllFileName);

    private static readonly HashSet<string> AlwaysLastDlls = new(StringComparer.OrdinalIgnoreCase)
    {
        "Lertaro.Plugins.AnimeThemes.dll",
        "Lertaro.Plugins.CuratedThemes.dll",
    };

    /// <summary>Display-name order for the current interface language.</summary>
    internal static IComparer<PluginInfoViewModel> DisplayNameOrder() =>
        DisplayNameOrder(TranslationManager.Instance.CurrentCulture);

    /// <summary>Display-name order for one language: names led by that language's own script ahead of names
    /// led by ASCII, each block in the language's native collation -- pinyin under zh-CN, stroke count under
    /// zh-TW/zh-HK, jamo under ko-KR, gojūon under ja-JP. Taking it from the interface language is what makes
    /// the localized names readable; the OS culture is deliberately not consulted.</summary>
    internal static IComparer<PluginInfoViewModel> DisplayNameOrder(string cultureName)
    {
        var collation = StringComparer.Create(new CultureInfo(cultureName), ignoreCase: true);
        return Comparer<PluginInfoViewModel>.Create((x, y) =>
        {
            var block = LeadingNameBlock(x.Name).CompareTo(LeadingNameBlock(y.Name));
            return block != 0 ? block : collation.Compare(x.Name, y.Name);
        });
    }

    // Only the first character picks the block, so localized names starting with Latin letters
    // (such as "Flow.Launcher ..." or "QuickLook ...") sort with the Latin block regardless of
    // what script follows.
    private static int LeadingNameBlock(string name) =>
        name.Length > 0 && (char.IsAsciiLetter(name[0]) || char.IsAsciiDigit(name[0])) ? 1 : 0;

    /// <summary>Resolves the display name shown for a plugin -- Plugin Management's card header, and
    /// any other UI that groups components by their owning plugin (e.g. the plugin page's own component
    /// list). Prefers the IPlugin's own Name if this assembly has one, else the first named provider
    /// found via FallbackPluginName, else the DLL's bare filename.</summary>
    public static string GetPluginDisplayName(Assembly assembly, PluginManager manager) => GetPluginDisplayName(assembly, manager, out _);

    private static string GetPluginDisplayName(Assembly assembly, PluginManager manager, out IPlugin? pluginInstance)
    {
        var defaultName = Path.GetFileNameWithoutExtension(assembly.Location);
        var pluginType = GetCachedTypes(assembly).FirstOrDefault(t => typeof(IPlugin).IsAssignableFrom(t) && !t.IsInterface && !t.IsAbstract);
        pluginInstance = pluginType != null ? manager.Plugins.FirstOrDefault(p => p.GetType() == pluginType) : null;
        return pluginInstance != null ? pluginInstance.Name : FallbackPluginName(assembly, defaultName);
    }

    private static string FallbackPluginName(Assembly assembly, string defaultName)
    {
        var firstAliasProv = AliasProviderRegistry.GetAllProviders().FirstOrDefault(p => p.GetType().Assembly == assembly);
        if (firstAliasProv != null && !string.IsNullOrWhiteSpace(firstAliasProv.Name)) return firstAliasProv.Name;

        var firstPathCol = ActivePathCollectorRegistry.GetAllCollectors().FirstOrDefault(p => p.GetType().Assembly == assembly);
        if (firstPathCol != null && !string.IsNullOrWhiteSpace(firstPathCol.Name)) return firstPathCol.Name;

        var firstAdapter = FileDialogAdapterRegistry.GetAllAdapters().FirstOrDefault(p => p.GetType().Assembly == assembly);
        if (firstAdapter != null && !string.IsNullOrWhiteSpace(firstAdapter.Name)) return firstAdapter.Name;

        var firstInlineAdapter = InlineSearchAdapterRegistry.GetAllAdapters().FirstOrDefault(p => p.GetType().Assembly == assembly);
        if (firstInlineAdapter != null && !string.IsNullOrWhiteSpace(firstInlineAdapter.Name)) return firstInlineAdapter.Name;

        return defaultName;
    }

    /// <summary>This assembly's declared config schema fields, or an empty list when it declares none.
    /// Public because the startup trigger-keyword migration walks every loaded plugin's schema looking for
    /// candidate fields (see PluginTriggerKeywordMigration). Group fields stay nested here: the caller that
    /// only wants the declarations, rather than the defaults map, does its own walk.</summary>
    public static List<PluginConfigField> ResolveConfigFields(Assembly assembly)
    {
        try
        {
            // Cached per assembly because GetConfigSchema() builds a brand-new field tree on every call and
            // the plugin's own live instance is not usable here (it is absent while plugins are still
            // loading), so the cached instance also keeps the field objects stable across calls. Its only
            // caller runs once at startup, so this is about not rebuilding a tree per plugin per pass, not
            // about a per-keystroke path.
            return SchemaFieldsCache.GetOrAdd(assembly, static a => GetSchemaFields(a));
        }
        catch (Exception ex)
        {
            // A plugin whose schema throws would otherwise vanish from the migration's candidate list with
            // no trace at all, which is indistinguishable from "this plugin declares no fields".
            Logger.Log($"[PluginLoaderHelper] GetConfigSchema failed for {assembly.GetName().Name}: {ex.Message}", LogLevel.Warn);
            return new List<PluginConfigField>();
        }
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Assembly, List<PluginConfigField>> SchemaFieldsCache = new();

    private static List<PluginConfigField> GetSchemaFields(Assembly assembly)
    {
        var configurableInstance = ResolveConfigurable(assembly, null);
        var fields = configurableInstance?.GetConfigSchema()?.Fields;
        // Stored eagerly (never as a lazy/empty placeholder) so the cache never has to be re-checked under
        // a lock to decide whether an entry is a real result.
        return fields is { Count: > 0 } ? fields : new List<PluginConfigField>();
    }

    private static PluginConfigSchema? TryLoadConfigFields(Assembly assembly, string dllName, IPlugin? pluginInstance, UserSettings userSettings, List<PluginConfigFieldViewModel> configFields)
    {
        try
        {
            var configurableInstance = ResolveConfigurable(assembly, pluginInstance);
            if (configurableInstance != null)
            {
                var schema = configurableInstance.GetConfigSchema();
                if (schema != null && schema.Fields != null)
                {
                    var pluginId = Path.GetFileNameWithoutExtension(dllName);
                    foreach (var field in schema.Fields)
                    {
                        configFields.Add(new PluginConfigFieldViewModel(pluginId, field, userSettings,
                            pluginVersion: assembly.GetName().Version?.ToString(3) ?? ""));
                    }
                    return schema;
                }
            }
        }
        catch { }
        return null;
    }

    /// <summary>Finds this assembly's IConfigurable component (at most one is currently supported per
    /// assembly), reusing the plugin instance if it implements IConfigurable itself, else creating a
    /// throwaway instance just to call GetConfigSchema().</summary>
    private static IConfigurable? ResolveConfigurable(Assembly assembly, IPlugin? pluginInstance)
    {
        var configurableType = GetCachedTypes(assembly)
            .FirstOrDefault(t => typeof(IConfigurable).IsAssignableFrom(t) && !t.IsInterface && !t.IsAbstract);
        if (configurableType == null)
            return null;

        if (pluginInstance != null && configurableType.IsAssignableFrom(pluginInstance.GetType()))
            return (IConfigurable)pluginInstance;

        return Activator.CreateInstance(configurableType) as IConfigurable;
    }

    /// <summary>Builds a pluginId -> (field Key -> schema DefaultValue) map from every loaded plugin's
    /// IConfigurable.GetConfigSchema(), so PluginSettingsService.GetSetting can fall back to a plugin's
    /// own declared default when nothing has been persisted yet, instead of every call site needing to
    /// duplicate that default in code. Group fields' SubFields are flattened in (they persist as
    /// independent top-level keys -- see PluginConfigFieldViewModel.Commit); Array/Object fields' own
    /// SubFields describe their single stored value's shape and are left nested under that field's Key.</summary>
    public static Dictionary<string, Dictionary<string, object?>> BuildSchemaDefaultsMap(PluginManager manager)
    {
        var result = new Dictionary<string, Dictionary<string, object?>>(StringComparer.OrdinalIgnoreCase);

        var pluginsDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Plugins");
        if (!Directory.Exists(pluginsDir))
            return result;

        // Only actual plugin entry assemblies (Lertaro.Plugins.*.dll) are processed.
        var loadedAssemblies = AppDomain.CurrentDomain.GetAssemblies()
            .Where(a => !a.IsDynamic && a.Location.StartsWith(pluginsDir, StringComparison.OrdinalIgnoreCase)
                && Path.GetFileNameWithoutExtension(a.Location).StartsWith("Lertaro.Plugins.", StringComparison.OrdinalIgnoreCase));

        foreach (var assembly in loadedAssemblies)
        {
            try
            {
                var dllName = Path.GetFileName(assembly.Location);
                if (dllName.Equals("Lertaro.PluginSdk.dll", StringComparison.OrdinalIgnoreCase))
                    continue;

                var pluginType = GetCachedTypes(assembly).FirstOrDefault(t => typeof(IPlugin).IsAssignableFrom(t) && !t.IsInterface && !t.IsAbstract);
                var pluginInstance = pluginType != null ? manager.Plugins.FirstOrDefault(p => p.GetType() == pluginType) : null;

                var configurableInstance = ResolveConfigurable(assembly, pluginInstance);
                var schema = configurableInstance?.GetConfigSchema();
                if (schema?.Fields == null)
                    continue;

                var pluginId = Path.GetFileNameWithoutExtension(dllName);
                var fieldDefaults = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                FlattenFieldDefaults(schema.Fields, fieldDefaults);
                result[pluginId] = fieldDefaults;
            }
            catch { }
        }

        return result;
    }

    private static void FlattenFieldDefaults(IEnumerable<PluginConfigField> fields, Dictionary<string, object?> target)
    {
        foreach (var field in fields)
        {
            if (field.FieldType == ConfigFieldType.Group && field.SubFields != null)
            {
                FlattenFieldDefaults(field.SubFields, target);
            }
            else if (!string.IsNullOrEmpty(field.Key))
            {
                target[field.Key] = field.DefaultValue;
            }
        }
    }

    // internal (not private): reused by PluginManager.QuickNavigationProviders to build the same id
    // shape for its own ordering-by-persisted-list lookup, so the two never drift into different formats.
    internal static string MakeId(string dllName, PluginComponentType type, string name) => $"{dllName}::{type}::{name}";
}
