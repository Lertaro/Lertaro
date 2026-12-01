using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Lertaro.Core;

// The requested passphrase and AES format are intentionally readable and excluded from obfuscation.
[Obfuscation(Exclude = true, ApplyToMembers = true)]
public sealed class UpdateTokenJsonConverter : JsonConverter<string>
{
    private const string Prefix = "aes:v1:";
    private static readonly byte[] Key = SHA256.HashData(Encoding.UTF8.GetBytes("Lertaro"));
    private const int NonceSize = 12;
    private const int TagSize = 16;

    public override bool HandleNull => true;

    public override string Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var value = reader.GetString() ?? string.Empty;
        if (!value.StartsWith(Prefix, StringComparison.Ordinal)) return UpdateMirrorSettings.NormalizeToken(value);
        try
        {
            var payload = Convert.FromBase64String(value[Prefix.Length..]);
            if (payload.Length < NonceSize + TagSize) throw new JsonException("Invalid encrypted update token.");
            var plaintext = new byte[payload.Length - NonceSize - TagSize];
            using var aes = new AesGcm(Key, TagSize);
            aes.Decrypt(payload.AsSpan(0, NonceSize), payload.AsSpan(NonceSize + TagSize),
                payload.AsSpan(NonceSize, TagSize), plaintext);
            return Encoding.UTF8.GetString(plaintext);
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException)
        {
            // Do not include the stored value in logs when settings recovery reports this error.
            throw new JsonException("Invalid encrypted update token.");
        }
    }

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) =>
        writer.WriteStringValue(Encrypt(value));

    private static string Encrypt(string? value)
    {
        var token = UpdateMirrorSettings.NormalizeToken(value);
        if (token.Length == 0) return string.Empty;
        var plaintext = Encoding.UTF8.GetBytes(token);
        var payload = new byte[NonceSize + TagSize + plaintext.Length];
        RandomNumberGenerator.Fill(payload.AsSpan(0, NonceSize));
        using var aes = new AesGcm(Key, TagSize);
        aes.Encrypt(payload.AsSpan(0, NonceSize), plaintext, payload.AsSpan(NonceSize + TagSize),
            payload.AsSpan(NonceSize, TagSize));
        return Prefix + Convert.ToBase64String(payload);
    }

    // Preserve unknown settings and damaged backups; only replace legacy plaintext token fields.
    internal static string ProtectLegacyTokens(string json)
    {
        JsonObject? root;
        try { root = JsonNode.Parse(json) as JsonObject; }
        catch (JsonException) { return json; }
        if (root == null) return json;
        var changed = false;
        foreach (var name in new[] { nameof(UserSettings.GitHubUpdateToken), nameof(UserSettings.GitLabUpdateToken) })
        {
            if (root[name] is not JsonValue node || !node.TryGetValue<string>(out var value) ||
                value.Length == 0 || value.StartsWith(Prefix, StringComparison.Ordinal)) continue;
            root[name] = Encrypt(value);
            changed = true;
        }
        return changed ? root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) : json;
    }
}
