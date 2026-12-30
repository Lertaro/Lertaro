using System.IO;
using System.Text.Json;

namespace Lertaro.Plugins.Arke;

// Arke keeps its favorites in %APPDATA%\Arke\settings.json: "favorites" holds absolute paths and
// "favorite_names" maps a path to the name the user gave it.
internal static class ArkeFavorites
{
    internal sealed record Favorite(string Path, string Name);

    internal static string SettingsPath => System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Arke", "settings.json");

    internal static IReadOnlyList<Favorite> Load()
    {
        try
        {
            return File.Exists(SettingsPath) ? Parse(File.ReadAllText(SettingsPath)) : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return [];
        }
    }

    internal static IReadOnlyList<Favorite> Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Object ||
            !document.RootElement.TryGetProperty("favorites", out var paths) ||
            paths.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (document.RootElement.TryGetProperty("favorite_names", out var nameMap) &&
            nameMap.ValueKind == JsonValueKind.Object)
        {
            foreach (var entry in nameMap.EnumerateObject())
            {
                if (entry.Value.ValueKind != JsonValueKind.String) continue;
                // Favorites are stored trimmed; a name key saved with a trailing separator still belongs to it.
                if (entry.Value.GetString() is { Length: > 0 } name)
                    names[System.IO.Path.TrimEndingDirectorySeparator(entry.Name.Trim())] = name;
            }
        }

        var favorites = new List<Favorite>();
        foreach (var element in paths.EnumerateArray())
        {
            if (element.ValueKind != JsonValueKind.String) continue;
            if (element.GetString() is not { } raw) continue;

            var path = System.IO.Path.TrimEndingDirectorySeparator(raw.Trim());
            if (path.Length == 0 || !System.IO.Path.IsPathFullyQualified(path)) continue;

            var name = names.TryGetValue(path, out var custom) ? custom : System.IO.Path.GetFileName(path);
            favorites.Add(new Favorite(path, string.IsNullOrEmpty(name) ? path : name));
        }

        return favorites;
    }
}
