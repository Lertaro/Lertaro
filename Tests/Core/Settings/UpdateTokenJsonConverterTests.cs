using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Lertaro.Core.Tests.Settings;

[TestClass]
public sealed class UpdateTokenJsonConverterTests
{
    [TestMethod]
    public void Serialize_EncryptsBothTokensWithLertaro_AndRoundTrips()
    {
        var settings = new UserSettings { GitHubUpdateToken = " github-test-token ", GitLabUpdateToken = "gitlab-test-token" };
        var json = JsonSerializer.Serialize(settings);
        Assert.DoesNotContain("github-test-token", json);
        Assert.DoesNotContain("gitlab-test-token", json);
        using var document = JsonDocument.Parse(json);
        foreach (var name in new[] { "GitHubUpdateToken", "GitLabUpdateToken" })
        {
            var encrypted = document.RootElement.GetProperty(name).GetString()!;
            Assert.StartsWith("aes:v1:", encrypted);
            var bytes = Convert.FromBase64String(encrypted[7..]);
            var plaintext = new byte[bytes.Length - 28];
            using var aes = new AesGcm(SHA256.HashData(Encoding.UTF8.GetBytes("Lertaro")), 16);
            aes.Decrypt(bytes.AsSpan(0, 12), bytes.AsSpan(28), bytes.AsSpan(12, 16), plaintext);
            Assert.AreEqual(name == "GitHubUpdateToken" ? "github-test-token" : "gitlab-test-token", Encoding.UTF8.GetString(plaintext));
        }
        var restored = UserSettings.TryParse(json);
        Assert.IsNotNull(restored);
        Assert.AreEqual("github-test-token", restored.GitHubUpdateToken);
        Assert.AreEqual("gitlab-test-token", restored.GitLabUpdateToken);
        Assert.AreEqual(" github-test-token ", settings.GitHubUpdateToken);
    }

    [TestMethod]
    public void Serialize_UsesFreshNonceForEachWrite()
    {
        var settings = new UserSettings { GitHubUpdateToken = "test-token" };
        Assert.AreNotEqual(JsonSerializer.Serialize(settings), JsonSerializer.Serialize(settings));
    }

    [TestMethod]
    public void Deserialize_AcceptsLegacyPlaintextAndNull()
    {
        var settings = UserSettings.TryParse("""{"GitHubUpdateToken":null,"GitLabUpdateToken":" legacy-token "}""");
        Assert.IsNotNull(settings);
        Assert.AreEqual(string.Empty, settings.GitHubUpdateToken);
        Assert.AreEqual("legacy-token", settings.GitLabUpdateToken);
    }

    [TestMethod]
    [DataRow("aes:v1:not-base64")]
    [DataRow("aes:v1:AQID")]
    [DataRow("aes:v1:AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA==")]
    public void Deserialize_CorruptCiphertext_RejectsSettingsForBackupRecovery(string value) => Assert.IsNull(UserSettings.TryParse(JsonSerializer.Serialize(new { GitHubUpdateToken = value })));

    [TestMethod]
    public void ProtectLegacyTokens_PreservesUnknownDataAndExistingCiphertext()
    {
        const string json = """{"GitLabUpdateToken":"legacy-token","FutureSetting":{"keep":42}}""";
        var encrypted = UpdateTokenJsonConverter.ProtectLegacyTokens(json);
        Assert.DoesNotContain("legacy-token", encrypted);
        using var document = JsonDocument.Parse(encrypted);
        Assert.AreEqual(42, document.RootElement.GetProperty("FutureSetting").GetProperty("keep").GetInt32());
        Assert.AreEqual(encrypted, UpdateTokenJsonConverter.ProtectLegacyTokens(encrypted));
        Assert.AreEqual("legacy-token", UserSettings.TryParse(encrypted)?.GitLabUpdateToken);
    }
}
