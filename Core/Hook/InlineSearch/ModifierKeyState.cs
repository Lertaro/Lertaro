namespace Lertaro.Core.Hook.InlineSearch;

// Tracks hook transitions for chords and for keys held before a bare-modifier tap begins.
internal sealed class ModifierKeyState
{
    private static readonly int[] TrackedModifierKeys =
    [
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

    public void OnKeyDown(int vkCode) => _pressedKeys.Add(vkCode);

    public void OnKeyUp(int vkCode)
    {
        _pressedKeys.Remove(vkCode);
        // Async snapshots include both a side-specific key and its generic modifier alias.
        if (IsControlKey(vkCode) && !_pressedKeys.Contains(0xA2) && !_pressedKeys.Contains(0xA3)) _pressedKeys.Remove(0x11);
        if (IsAltKey(vkCode) && !_pressedKeys.Contains(0xA4) && !_pressedKeys.Contains(0xA5)) _pressedKeys.Remove(0x12);
        if (IsShiftKey(vkCode) && !_pressedKeys.Contains(0xA0) && !_pressedKeys.Contains(0xA1)) _pressedKeys.Remove(0x10);
    }

    // Software can leave a key held with no key-up, and every later modifier press then looks like a
    // chord. Some applications do it with F13-F24 (#576), and something left the reserved 0x07 held,
    // silently disabling double-tap Ctrl. So ignore, for tap purity only, the unnamed codes that
    // Microsoft's virtual-key table lists as reserved, unassigned or undefined, 0xFF (what a keyboard
    // layout reports for a scan code it has no key for), and the gamepad codes (0xC3-0xDA), which only
    // controller input or remapping software produces. Not ignored: 0xC1-0xC2 (Brazilian ABNT keys) and
    // the OEM-specific codes, which real keyboards send. Explicit shortcuts still receive all of these
    // keys, whether physical or injected; of them, only F13-F24 can be configured as one.
    internal static bool IsIgnoredForDoubleTap(int vkCode) => vkCode is 0x07 or 0x0A or 0x0B or 0x0E or 0x0F
        or (>= 0x3A and <= 0x40) or 0x5E
        or (>= 0x7C and <= 0x8F) // F13-F24, then 0x88-0x8F reserved (winuser.h: UI navigation)
        or (>= 0x97 and <= 0x9F) or 0xB8 or 0xB9
        or (>= 0xC3 and <= 0xDA) // Gamepad
        or 0xE0 or 0xE8 or 0xFF;

    /// <summary>A held key that makes a press of <paramref name="vkCode"/> a chord, or -1. Allocation-free.</summary>
    internal int FirstOtherKeyDown(int vkCode)
    {
        foreach (var key in _pressedKeys)
            if (IsOtherKey(key, vkCode)) return key;
        return -1;
    }

    /// <summary>Every such key, as sorted hex. Allocates: only for Debug logging.</summary>
    internal string DescribeOtherKeysDown(int vkCode) =>
        string.Join(", ", _pressedKeys.Where(key => IsOtherKey(key, vkCode)).Order().Select(key => $"0x{key:X2}"));

    private static bool IsOtherKey(int key, int vkCode) => !IsIgnoredForDoubleTap(key) && key != vkCode
        && !(key == 0x11 && IsControlKey(vkCode))
        && !(key == 0x12 && IsAltKey(vkCode))
        && !(key == 0x10 && IsShiftKey(vkCode));

    internal void Synchronize(Func<int, bool> isKeyDown, bool includeAllKeys = false)
    {
        if (includeAllKeys)
        {
            // Only a potential modifier tap needs a complete snapshot, including mouse buttons.
            for (var vkCode = 1; vkCode < 255; vkCode++)
                SetKey(vkCode, isKeyDown(vkCode));
        }
        else
        {
            foreach (var vkCode in TrackedModifierKeys)
                SetKey(vkCode, isKeyDown(vkCode));
        }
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
