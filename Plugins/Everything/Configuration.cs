using System.Windows;
using Lertaro.PluginSdk.Abstractions;

namespace Lertaro.Plugins.Everything;

internal static class Configuration
{
    internal static PluginConfigSchema Create()
    {
        // Lertaro also asks for schema defaults outside the Settings window.
        // Never create a WPF object on a background loader thread.
        var summary = new PluginConfigField
        {
            FieldType = ConfigFieldType.CustomControl,
            Key = "EverythingSummary",
            CustomControl = Application.Current?.Dispatcher.Invoke(() => new EverythingSummary())
        };
        return new()
        {
            Fields =
            [
                Group("SearchTab",
                    Field("EnableSearch", ConfigFieldType.Boolean, false),
                    Choice("Instance", "Default", ("Default", "Unnamed"), ("Alpha", "Alpha")),
                    Choice("MatchPath", "Off", ("Everything", "Follow"), ("Off", "Names"), ("On", "Paths")),
                    Choice("MatchCase", "Everything", ("Everything", "Follow"), ("Off", "Off"), ("On", "On")),
                    Field("Fuzzy", ConfigFieldType.Boolean, true),
                    Field("Prioritize", ConfigFieldType.Boolean, true),
                    Field("ByUsage", ConfigFieldType.Boolean, true)),
                Group("ScopeTab",
                    Choice("Kind", "Both", ("Both", "Both"), ("File", "Files"), ("Directory", "Folders")),
                    Field("Roots", ConfigFieldType.StringList, new List<string>()),
                    Field("QuickLimit", ConfigFieldType.Integer, EverythingPlugin.QuickLimit),
                    Field("FullLimit", ConfigFieldType.Integer, EverythingPlugin.FullLimit)),
                Group("StatusTab", summary)
            ]
        };
    }

    private static PluginConfigField Group(string key, params PluginConfigField[] children) =>
        new() { Key = key, LabelKey = "Everything_" + key, FieldType = ConfigFieldType.Group, SubFields = [.. children] };

    private static PluginConfigField Field(string key, ConfigFieldType type, object value) =>
        new()
        {
            Key = key, LabelKey = "Everything_" + key, DescriptionKey = "Everything_" + key + "Desc",
            FieldType = type, DefaultValue = value
        };

    private static PluginConfigField Choice(string key, string value, params (string Value, string Label)[] choices)
    {
        var field = Field(key, ConfigFieldType.Choice, value);
        field.ChoiceOptions = choices.Select(c =>
            new PluginConfigChoice { Value = c.Value, LabelKey = "Everything_" + c.Label }).ToList();
        return field;
    }
}
