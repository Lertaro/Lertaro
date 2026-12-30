using Lertaro.Core;

namespace Lertaro.App.Helpers;

// The app-wide plugin query token prefix is a fixed constant: the settings UI that used to choose it was
// removed and the value is now hardcoded to '\'. The persisted UserSettings.GlobalTokenPrefix field is
// kept only so legacy notices/migrations can still read what an older release wrote.
//
// One place, because five callers need the identical answer: the two dispatch controllers, the pipe service,
// the quick panel's source loader, and the delegate the SDK hands to plugins (PluginSdkBridge). See
// SearchSyntaxReserved for which characters it may be, and QueryTokenScanner for what it decides.
public static class GlobalTokenPrefix
{
    /// <summary>The fixed plugin query token prefix.</summary>
    public const char Default = '\\';

    /// <summary>The fixed prefix character.</summary>
    public static char Current => Default;

    /// <summary>
    /// The prefix a search actually uses. The saved setting is no longer consulted; the parameter is kept
    /// so existing callers and legacy tests keep compiling.
    /// </summary>
    public static char For(UserSettings settings) => Default;
}
