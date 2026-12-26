using System.IO;

namespace Lertaro.Plugins.Everything;

// Read only known flags from the standard alpha profile. Never apply a
// different instance's saved preferences to the selected IPC connection.
internal sealed record EverythingProfile(string? Instance, DateTime Saved, Dictionary<string, bool> Flags)
{
    private static readonly string FileName = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Everything", "Everything-1.5a.ini");

    private static readonly object Gate = new();
    private static EverythingProfile? cached;
    private static long nextCheck;

    internal bool? Flag(string key) => Flags.TryGetValue(key, out var value) ? value : null;

    internal static EverythingProfile? Read(string? instance, bool refresh = false)
    {
        var profile = Load(refresh);
        return profile?.Instance == instance ? profile : null;
    }

    private static EverythingProfile? Load(bool refresh)
    {
        lock (Gate)
        {
            if (!refresh && Environment.TickCount64 < nextCheck) return cached;
            nextCheck = Environment.TickCount64 + 3000;
            try
            {
                var stamp = File.GetLastWriteTimeUtc(FileName);
                if (!refresh && cached?.Saved == stamp) return cached;
                using var file = new FileStream(FileName, FileMode.Open, FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(file);
                return cached = Parse(reader, stamp);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return cached = null;
            }
        }
    }

    internal static EverythingProfile? Parse(TextReader reader, DateTime stamp)
    {
        Dictionary<string, bool> flags = new();
        var instance = "1.5a";
        while (reader.ReadLine() is { } line)
        {
            var equals = line.IndexOf('=');
            if (equals <= 0) continue;
            var key = line[..equals];
            if (key == "instance_name" && line.Length > equals + 1) return null;
            if (key == "alpha_instance")
            {
                if (line is not ("alpha_instance=0" or "alpha_instance=1")) return null;
                instance = line == "alpha_instance=0" ? null : "1.5a";
            }
            if (key is "match_case" or "match_path" or "exclude_list_enabled"
                or "exclude_hidden_files_and_folders" or "exclude_system_files_and_folders"
                or "index_size" or "index_date_modified" or "index_folder_size" or "index_attributes")
            {
                var value = line[(equals + 1)..];
                if (value is "1" or "0") flags[key] = value == "1";
            }
        }
        return flags.Count > 0 ? new(instance, stamp, flags) : null;
    }
}
