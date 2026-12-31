using System.Text.Json;
using Lertaro.Core.Settings.Migration;

namespace Lertaro.Core;

// Manages persistence for the supplied UserSettings instance.
internal static class UserSettingsPersistence
{
    private static readonly Lazy<string> UserDataDirectory = new(() =>
    {
        SettingsDataDirectoryMigrator.Migrate(Logger.UserDataDir, updateUserSettings: true);
        return Logger.UserDataDir;
    });

    public static string SettingsPath => Path.Combine(UserDataDirectory.Value, "user-settings.json");
    private const int BackupCount = 5;

    /// <summary>
    /// One shared instance: a freshly constructed <see cref="JsonSerializerOptions"/> carries no cached
    /// contract metadata, so every save would re-derive the serializer for the whole settings graph.
    /// </summary>
    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

    private static UserSettings? _cachedSettings;
    private static readonly object CacheLock = new();

    public static UserSettings Load()
    {
        lock (CacheLock)
        {
            return _cachedSettings ??= LoadFromDisk();
        }
    }

    public static UserSettings ForceReload()
    {
        lock (CacheLock)
        {
            return _cachedSettings = LoadFromDisk();
        }
    }

    private static UserSettings LoadFromDisk()
    {
        var settings = LoadFromPath(SettingsPath, out _);
        ProtectStoredUpdateTokens(SettingsPath);
        IndexRuleMigration.Ensure(settings);
        LegacyPluginSettingsMigration.Upgrade(SettingsPath, settings);
        if (settings.PluginSettingsStorageVersion != 1) throw new InvalidDataException("Unsupported plugin settings storage version.");
        settings.PluginSettings = PluginSettingsStore.Load(SettingsPath);
        return settings;
    }

    internal static UserSettings LoadFromPath(string path, out string? persistedJson)
    {
        var settings = ReadProfile(path, out persistedJson);
        // Seed new components once, so enabling the column survives subsequent loads.
        if (settings.PluginComponentDefaultsVersion < 1)
        {
            const string column = "Lertaro.Plugins.CoreExtensions.dll::ColumnProvider::SizeOnDisk";
            if (!settings.DisabledPluginComponents.Contains(column, StringComparer.OrdinalIgnoreCase))
                settings.DisabledPluginComponents.Add(column);
            settings.PluginComponentDefaultsVersion = 1;
        }
        return settings;
    }

    private static UserSettings ReadProfile(string path, out string? persistedJson)
    {
        var json = SettingsFileReader.ReadIfPresent(path);
        var settings = json == null ? null : TryParse(json);
        var hasPersistedData = json != null;
        persistedJson = json;
        if (settings != null)
        {
            MarkExistingProfileOnboarded(settings);
            return settings;
        }
        for (var index = 1; index <= BackupCount; index++)
        {
            var backup = SettingsFileReader.ReadIfPresent($"{path}.bak.{index}");
            if (backup == null) continue;
            hasPersistedData = true;
            settings = TryParse(backup);
            if (settings == null) continue;
            // The primary still needs restoring, even when the next save changes no preferences.
            persistedJson = null;
            MarkExistingProfileOnboarded(settings);
            return settings;
        }
        return !hasPersistedData ? new UserSettings()
            : throw new InvalidDataException($"No valid user settings remain at '{path}'. Restore a backup before saving.");
    }

    private static void MarkExistingProfileOnboarded(UserSettings settings)
    {
        if (settings.OnboardingVersion < UserSettings.CurrentOnboardingVersion)
            settings.OnboardingVersion = UserSettings.CurrentOnboardingVersion;
    }

    internal static void ProtectStoredUpdateTokens(string settingsPath)
    {
        // Migrate old settings and their existing backups without rotating plaintext into a new backup.
        for (var index = 0; index <= BackupCount; index++)
        {
            var path = index == 0 ? settingsPath : $"{settingsPath}.bak.{index}";
            var json = SettingsFileReader.ReadIfPresent(path);
            if (json == null) continue;
            var protectedJson = UpdateTokenJsonConverter.ProtectLegacyTokens(json);
            if (protectedJson != json) AtomicFileStore.Write(path, protectedJson);
        }
    }

    /// <summary>Parses settings JSON with hotkey normalization; null when it cannot be parsed.</summary>
    public static UserSettings? TryParse(string json)
    {
        try
        {
            var settings = JsonSerializer.Deserialize<UserSettings>(json);
            if (settings?.DisabledPluginAssemblies is null) return null;
            settings.DisabledPluginComponents ??= [];
            var legacyDisplay = string.Empty;
            if (settings.AdditionalSettings is { } additional && additional.Remove("DefaultSearchDisplay", out var display))
                legacyDisplay = display.GetString() ?? string.Empty;
            // Explicit per-window values, including following the cursor, take precedence over the old shared preference.
            settings.SearchWindow.DefaultDisplay ??= legacyDisplay;
            settings.MainWindow.DefaultDisplay ??= legacyDisplay;
            LegacyPluginSettingsMigration.ReadLegacy(json, settings);
            NormalizeHotkeys(settings);
            settings.UiFontFamilies = UiFontSettings.Normalize(settings.UiFontFamilies);
            settings.GitHubUpdateMirrors = UpdateMirrorSettings.Normalize(settings.GitHubUpdateMirrors);
            settings.GitHubUpdateToken = UpdateMirrorSettings.NormalizeToken(settings.GitHubUpdateToken);
            settings.GitLabUpdateToken = UpdateMirrorSettings.NormalizeToken(settings.GitLabUpdateToken);
            IndexRuleMigration.Ensure(settings);
            return settings;
        }
        catch (Exception ex)
        {
            Logger.Log($"[UserSettings] Settings file is corrupt: {ex.Message}", LogLevel.Warn);
            return null;
        }
    }

    public static void NormalizeHotkeys(UserSettings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.Hotkeys.ToggleWindowHotkey))
            settings.Hotkeys.ToggleWindowHotkey = new HotkeyPageSettings().ToggleWindowHotkey;
    }

    /// <summary>
    /// Writes <paramref name="settings"/> to <see cref="SettingsPath"/>. Returns false when the write
    /// failed: the reason is logged and the cache is left pointing at what is actually on disk, so
    /// <see cref="Load"/> never reports a change nothing persisted, and the caller's next change retries.
    /// </summary>
    public static bool Save(UserSettings settings)
    {
        NormalizeHotkeys(settings);
        settings.UiFontFamilies = UiFontSettings.Normalize(settings.UiFontFamilies);
        settings.GitHubUpdateMirrors = UpdateMirrorSettings.Normalize(settings.GitHubUpdateMirrors);
        settings.GitHubUpdateToken = UpdateMirrorSettings.NormalizeToken(settings.GitHubUpdateToken);
        settings.GitLabUpdateToken = UpdateMirrorSettings.NormalizeToken(settings.GitLabUpdateToken);
        lock (CacheLock)
        {
            if (!SavePluginSettings(settings)) return false;
            settings.PluginSettingsStorageVersion = 1;
            IndexRuleMigration.MirrorLegacy(settings);
            var json = JsonSerializer.Serialize(settings, WriteOptions);
            // Persist even an unchanged object: another process may have removed/replaced the file.
            if (!TryPersist(json, SettingsPath))
            {
                _cachedSettings = null;
                return false;
            }
            _cachedSettings = settings;
        }
        ExclusionRuleSet.InvalidateCache();
        return true;
    }

    internal static bool SavePluginSettings(UserSettings settings)
    {
        lock (CacheLock)
        {
            try { PluginSettingsStore.Save(SettingsPath, settings.PluginSettings); return true; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _cachedSettings = null;
                Logger.Log($"[PluginSettings] Save failed: {ex.Message}", LogLevel.Error);
                return false;
            }
        }
    }

    internal static bool TryPersist(string json, string settingsPath)
    {
        try
        {
            RotateBackups(settingsPath);
            AtomicFileStore.Write(settingsPath, json);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Logger.Log($"[UserSettings] Save failed, settings on disk left unchanged: {ex.Message}", LogLevel.Error);
            return false;
        }
    }

    public static void RotateBackups(string filePath, int maxBackups = 5) => UserSettingsBackupStore.Rotate(filePath, maxBackups);

    public static void RestoreFrom(string sourcePath)
    {
        lock (CacheLock)
        {
            var restored = WriteRestored(sourcePath, SettingsPath, BackupCount, out var json);
            _cachedSettings = restored;
        }
        ExclusionRuleSet.InvalidateCache();
    }

    public static UserSettings WriteRestored(string sourcePath, string settingsPath, int backupCount, out string json)
    {
        json = File.ReadAllText(sourcePath);
        var restored = TryParse(json)
            ?? throw new InvalidDataException($"The file is not a valid user settings file: {sourcePath}");
        json = LegacyPluginSettingsMigration.Prepare(settingsPath, restored, json) ?? json;
        json = UpdateTokenJsonConverter.ProtectLegacyTokens(json);
        restored.PluginSettings = PluginSettingsStore.Load(settingsPath);
        RotateBackups(settingsPath, backupCount);
        AtomicFileStore.Write(settingsPath, json);
        return restored;
    }
}
