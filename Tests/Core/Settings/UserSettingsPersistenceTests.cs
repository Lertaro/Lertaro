namespace Lertaro.Core.Tests.Settings;

// TryPersist takes its destination as a parameter, so unlike Save() (which is welded to the real
// per-user settings path) it can be pointed at an isolated temp directory.
[TestClass]
public sealed class UserSettingsPersistenceTests
{
    private string _dir = string.Empty;
    private string _path = string.Empty;

    [TestInitialize]
    public void SetUp()
    {
        _dir = Path.Combine(Path.GetTempPath(), "LertaroUserSettingsPersistTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        _path = Path.Combine(_dir, "user-settings.json");
    }

    [TestCleanup]
    public void TearDown()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void LoadFromPath_SizeOnDiskStartsEnabledAndRespectsLaterOptOut(bool upgrade)
    {
        const string column = "Lertaro.Plugins.CoreExtensions.dll::ColumnProvider::SizeOnDisk";
        if (upgrade)
            File.WriteAllText(_path, """{"DisabledPluginComponents":["Other.dll::Action::One"]}""");

        var settings = UserSettingsPersistence.LoadFromPath(_path, out _);
        Assert.DoesNotContain(column, settings.DisabledPluginComponents);
        settings.DisabledPluginComponents.Add(column);
        File.WriteAllText(_path, System.Text.Json.JsonSerializer.Serialize(settings));

        var reloaded = UserSettingsPersistence.LoadFromPath(_path, out _);
        Assert.Contains(column, reloaded.DisabledPluginComponents);
        Assert.AreEqual(upgrade, reloaded.DisabledPluginComponents.Contains("Other.dll::Action::One"));
    }

    [TestMethod]
    public void TryPersist_WritesNewContent_AndKeepsPreviousAsBackup()
    {
        File.WriteAllText(_path, "old");

        Assert.IsTrue(UserSettingsPersistence.TryPersist("new", _path));
        Assert.AreEqual("new", File.ReadAllText(_path));
        Assert.AreEqual("old", File.ReadAllText($"{_path}.bak.1"));
    }

    [TestMethod]
    public void TryPersist_WhenWriteFails_ReportsFailureAndLeavesFileUntouched()
    {
        File.WriteAllText(_path, "old");

        // Destination locked for replacement, so every retry of the atomic swap fails.
        using (new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.IsFalse(UserSettingsPersistence.TryPersist("new", _path));
        }

        Assert.AreEqual("old", File.ReadAllText(_path));
        Assert.IsEmpty(Directory.GetFiles(_dir, "*.tmp"), "a failed write leaves no temp file");
    }

    [TestMethod]
    public void ProtectStoredUpdateTokens_EncryptsPrimaryAndExistingBackups()
    {
        const string legacy = """{"GitHubUpdateToken":"github-test-token","GitLabUpdateToken":"gitlab-test-token"}""";
        File.WriteAllText(_path, legacy);
        File.WriteAllText(_path + ".bak.1", legacy);
        File.WriteAllText(_path + ".bak.5", legacy);

        UserSettingsPersistence.ProtectStoredUpdateTokens(_path);

        foreach (var path in new[] { _path, _path + ".bak.1", _path + ".bak.5" })
        {
            var json = File.ReadAllText(path);
            Assert.DoesNotContain("github-test-token", json);
            Assert.DoesNotContain("gitlab-test-token", json);
            var restored = UserSettings.TryParse(json);
            Assert.IsNotNull(restored);
            Assert.AreEqual("github-test-token", restored.GitHubUpdateToken);
            Assert.AreEqual("gitlab-test-token", restored.GitLabUpdateToken);
        }
    }

    [TestMethod]
    public void LoadFromPath_BrandNewDirectory_LeavesOnboardingVersionZero()
    {
        var loaded = UserSettingsPersistence.LoadFromPath(_path, out var persistedJson);

        Assert.IsNull(persistedJson);
        Assert.AreEqual(0, loaded.OnboardingVersion);
    }

    [TestMethod]
    public void LoadFromPath_ExistingSettingsFile_SilentlyMarksOnboarded()
    {
        File.WriteAllText(_path, """{"DisabledPluginAssemblies":[]}""");

        var loaded = UserSettingsPersistence.LoadFromPath(_path, out var persistedJson);

        Assert.IsNotNull(persistedJson);
        Assert.AreEqual(UserSettings.CurrentOnboardingVersion, loaded.OnboardingVersion);
    }

    [TestMethod]
    public void LoadFromPath_BackupOnlyProfile_SilentlyMarksOnboarded()
    {
        File.WriteAllText(_path + ".bak.1", """{"DisabledPluginAssemblies":[]}""");

        var loaded = UserSettingsPersistence.LoadFromPath(_path, out var persistedJson);

        Assert.IsNull(persistedJson);
        Assert.AreEqual(UserSettings.CurrentOnboardingVersion, loaded.OnboardingVersion);
    }
}
