namespace Lertaro.Core;

/// <summary>
/// The two UI text-size tiers the Appearance page offers. Normal is the design scale; Large raises every
/// typography token. Stored as a string so a hand-edited settings file that names an unknown tier falls back
/// to the default instead of breaking the UI.
/// </summary>
public static class UiFontSizeModes
{
    public const string Normal = "Normal";
    public const string Large = "Large";

    public static string Normalize(string? value) =>
        string.Equals(value?.Trim(), Large, StringComparison.OrdinalIgnoreCase)
            ? Large
            : Normal;
}
