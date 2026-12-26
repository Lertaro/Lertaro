using System.IO;
using System.Windows;
using System.Windows.Controls;
using static Lertaro.PluginSdk.Services.TranslationService;

namespace Lertaro.Plugins.Everything;

// A read-only panel inside the host's Configure tab. No INI contents are bound
// directly, and no data from this panel is saved in plugin-settings.json.
internal sealed class EverythingSummary : Grid
{
    private readonly TextBlock roots;
    private readonly TextBlock path;
    private readonly TextBlock casing;
    private readonly TextBlock exclusions;
    private readonly TextBlock metadata;
    private readonly TextBlock saved;
    private int generation;

    public EverythingSummary()
    {
        ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        roots = Row(Get("Everything_Drives"));
        path = Row(Get("Everything_MatchPaths"));
        casing = Row(Get("Everything_MatchCase"));
        exclusions = Row(Get("Everything_Excluded"));
        metadata = Row(Get("Everything_Metadata"));
        saved = Row(Get("Everything_Saved"));
        saved.FontSize = 12;
        saved.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
        Loaded += async (_, _) => await RefreshAsync();
    }

    private TextBlock Row(string label)
    {
        var row = RowDefinitions.Count;
        RowDefinitions.Add(new() { Height = GridLength.Auto });
        var caption = new TextBlock { Text = label, Margin = new Thickness(0, 8, 20, 8), FontWeight = FontWeights.SemiBold };
        var value = new TextBlock { Text = "…", Margin = new Thickness(0, 8, 0, 8), TextWrapping = TextWrapping.Wrap };
        SetRow(caption, row);
        SetRow(value, row);
        SetColumn(value, 1);
        Children.Add(caption);
        Children.Add(value);
        return value;
    }

    internal async Task RefreshAsync()
    {
        var current = ++generation;
        if (!SearchOptions.Enabled)
        {
            roots.Text = Get("Everything_Disabled");
            path.Text = casing.Text = exclusions.Text = metadata.Text = saved.Text = "—";
            return;
        }
        var instance = SearchOptions.SelectedInstance;
        try
        {
            var (drives, profile) = await Task.Run(() =>
            {
                var list = EverythingSearch.Find("folder: root:", 128, instance: instance)
                    .Select(r => r.ActionArgument).Where(p => p.Length == 3 && p[1] == ':')
                    .Select(p => p[..2]).Distinct().Order().ToArray();
                return (list, EverythingProfile.Read(instance, refresh: true));
            });
            if (current != generation) return;
            roots.Text = drives.Length == 0 ? Get("Everything_NoDrives") : string.Join("   ", drives);
            string Flag(string name) => profile?.Flag(name) switch
            {
                true => Get("Everything_On"),
                false => Get("Everything_Off"),
                _ => Get("Everything_Unknown")
            };
            path.Text = Flag("match_path");
            casing.Text = Flag("match_case");
            exclusions.Text = Format("Everything_ExclusionFlags", Flag("exclude_hidden_files_and_folders"),
                Flag("exclude_system_files_and_folders"), Flag("exclude_list_enabled"));
            metadata.Text = Format("Everything_PropertyFlags", Flag("index_size"), Flag("index_folder_size"),
                Flag("index_date_modified"), Flag("index_attributes"));
            saved.Text = profile is null
                ? Get("Everything_NoProfile")
                : Format("Everything_SavedAt", profile.Saved.ToLocalTime());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or EntryPointNotFoundException)
        {
            if (current != generation) return;
            foreach (var field in new[] { roots, path, casing, exclusions, metadata, saved })
                field.Text = Get("Everything_Unknown");
        }
    }
}
