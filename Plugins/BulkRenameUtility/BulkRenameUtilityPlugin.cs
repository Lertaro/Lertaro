using Lertaro.PluginSdk.Abstractions;
using Lertaro.PluginSdk.Abstractions.Plugins;
using Lertaro.PluginSdk.Services;

namespace Lertaro.Plugins.BulkRenameUtility;

public class BulkRenameUtilityPlugin : IPlugin, IConfigurable, ITranslationProvider
{
    public string Name => "Bulk Rename Utility";
    public string Description => TranslationService.Get("BulkRenameUtility_PluginDesc");

    public IReadOnlyList<string> SupportedCultures => TranslationService.GetSupportedCultures(System.Reflection.Assembly.GetExecutingAssembly());

    public IReadOnlyDictionary<string, string> GetTranslations(string cultureName) =>
        TranslationService.LoadEmbeddedTranslations(typeof(BulkRenameUtilityPlugin).Assembly, cultureName, "Plugin");

    public PluginConfigSchema GetConfigSchema() => new PluginConfigSchema
    {
        Fields = new List<PluginConfigField>
        {
            new PluginConfigField
            {
                Key = "EnableInlineSearch",
                LabelKey = "Plugins_BulkRenameUtility_EnableInlineSearch",
                DescriptionKey = "Plugins_BulkRenameUtility_EnableInlineSearchDesc",
                FieldType = ConfigFieldType.Boolean,
                DefaultValue = true
            },
            new PluginConfigField
            {
                Key = "EnableQuickNav",
                LabelKey = "Plugins_BulkRenameUtility_EnableQuickNav",
                DescriptionKey = "Plugins_BulkRenameUtility_EnableQuickNavDesc",
                FieldType = ConfigFieldType.Boolean,
                DefaultValue = true
            }
        }
    };
}
