namespace Lertaro.Core.Hook.InlineSearch;

// Track modifiers and mouse buttons for chord rejection. Ordinary key events cancel a gesture in
// GlobalHotkeyDetector, but their historical held state must not permanently disable double taps.
internal sealed class ModifierKeyState
{
    private static readonly int[] TrackedChordKeys =
    [
        0x01, 0x02, 0x04, 0x05, 0x06, // Mouse buttons (0x03 is VK_CANCEL, not a button).
        0x10, 0xA0, 0xA1,
        0x11, 0xA2, 0xA3,
        0x12, 0xA4, 0xA5,
        KeyboardNativeMethods.VK_LWIN, KeyboardNativeMethods.VK_RWIN
    ];

    private readonly HashSet<int> _pressedKeys = new();

    public bool IsControlDown => _pressedKeys.Any(IsControlKey);
    public bool IsAltDown => _pressedKeys.Any(IsAltKey);
    public bool IsShiftDown => _pressedKeys.Any(IsShiftKey);
    public bool IsWindowsDown => _pressedKeys.Contains(KeyboardNativeMethods.VK_LWIN)
        || _pressedKeys.Contains(KeyboardNativeMethods.VK_RWIN);

    public bool HasControlAltOrWindowsDown => IsControlDown || IsAltDown || IsWindowsDown;

    public void OnKeyDown(int vkCode)
    {
        if (TrackedChordKeys.Contains(vkCode)) _pressedKeys.Add(vkCode);
    }

    public void OnKeyUp(int vkCode)
    {
        _pressedKeys.Remove(vkCode);
        // Async snapshots include both a side-specific key and its generic modifier alias.
        if (IsControlKey(vkCode) && !_pressedKeys.Contains(0xA2) && !_pressedKeys.Contains(0xA3)) _pressedKeys.Remove(0x11);
        if (IsAltKey(vkCode) && !_pressedKeys.Contains(0xA4) && !_pressedKeys.Contains(0xA5)) _pressedKeys.Remove(0x12);
        if (IsShiftKey(vkCode) && !_pressedKeys.Contains(0xA0) && !_pressedKeys.Contains(0xA1)) _pressedKeys.Remove(0x10);
    }

    // Mask-key events must not cancel a tap (#576, #582). Explicit shortcuts still receive F13-F24.
    internal static bool IsIgnoredForDoubleTap(int vkCode) => vkCode is 0x07 or (>= 0x7C and <= 0x87); // F13-F24

    internal bool HasOtherKeyDown(int vkCode) => _pressedKeys.Any(key => key != vkCode
        && !(key == 0x11 && IsControlKey(vkCode))
        && !(key == 0x12 && IsAltKey(vkCode))
        && !(key == 0x10 && IsShiftKey(vkCode)));

    internal void Synchronize(Func<int, bool> isKeyDown)
    {
        // ponytail: only chord keys veto a new gesture. A key held before it began is otherwise
        // ignored; use event provenance if stricter pre-held-key detection becomes necessary.
        foreach (var vkCode in TrackedChordKeys)
            SetKey(vkCode, isKeyDown(vkCode));
    }

    private void SetKey(int vkCode, bool isDown)
    {
        if (isDown) _pressedKeys.Add(vkCode);
        else _pressedKeys.Remove(vkCode);
    }

    private static bool IsControlKey(int vkCode) => vkCode is 0x11 or 0xA2 or 0xA3;

    private static bool IsAltKey(int vkCode) => vkCode is 0x12 or 0xA4 or 0xA5;

    private static bool IsShiftKey(int vkCode) => vkCode is 0x10 or 0xA0 or 0xA1;
}
