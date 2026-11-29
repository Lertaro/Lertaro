using Lertaro.Core.Hook.InlineSearch;

namespace Lertaro.Core.Tests.Hook.InlineSearch;

[TestClass]
public sealed class ModifierKeyStateTests
{
    [TestMethod]
    public void ModifierKeyDownAndUp_TracksEachModifier()
    {
        var state = new ModifierKeyState();

        state.OnKeyDown(0xA2);
        state.OnKeyDown(0xA4);
        state.OnKeyDown(0xA0);
        state.OnKeyDown(0x5B);

        Assert.IsTrue(state.IsControlDown);
        Assert.IsTrue(state.IsAltDown);
        Assert.IsTrue(state.IsShiftDown);
        Assert.IsTrue(state.IsWindowsDown);
        Assert.IsTrue(state.HasControlAltOrWindowsDown);

        state.OnKeyUp(0xA2);
        state.OnKeyUp(0xA4);
        state.OnKeyUp(0xA0);
        state.OnKeyUp(0x5B);

        Assert.IsFalse(state.IsControlDown);
        Assert.IsFalse(state.IsAltDown);
        Assert.IsFalse(state.IsShiftDown);
        Assert.IsFalse(state.IsWindowsDown);
        Assert.IsFalse(state.HasControlAltOrWindowsDown);
    }

    [TestMethod]
    public void ReleasingOneSideOfModifier_LeavesOtherSideDown()
    {
        var state = new ModifierKeyState();

        state.OnKeyDown(0xA2);
        state.OnKeyDown(0xA3);
        state.OnKeyUp(0xA2);

        Assert.IsTrue(state.IsControlDown);

        state.OnKeyUp(0xA3);

        Assert.IsFalse(state.IsControlDown);
    }

    [TestMethod]
    public void UnrelatedKey_DoesNotChangeModifierState()
    {
        var state = new ModifierKeyState();

        state.OnKeyDown(0x41);
        state.OnKeyUp(0x41);

        Assert.IsFalse(state.IsControlDown);
        Assert.IsFalse(state.IsAltDown);
        Assert.IsFalse(state.IsShiftDown);
        Assert.IsFalse(state.IsWindowsDown);
    }

    [TestMethod]
    public void Synchronize_RemovesModifierStateLostAcrossDesktopTransition()
    {
        var state = new ModifierKeyState();
        state.OnKeyDown(0x5B);
        state.OnKeyDown(0xA4);

        var physicallyDown = new HashSet<int> { 0xA4 };
        state.Synchronize(physicallyDown.Contains);

        Assert.IsFalse(state.IsWindowsDown);
        Assert.IsTrue(state.IsAltDown);
    }

    [TestMethod]
    [DataRow(0x41)]
    [DataRow(0xA3)]
    [DataRow(0xA4)]
    [DataRow(0x01)]
    [DataRow(0x7B)] // F12 is not part of the high-function-key exclusion.
    [DataRow(0x90)] // Num Lock, the first assigned key past the reserved 0x88-0x8F.
    public void Synchronize_AllKeys_DetectsAnAlreadyHeldKeyOrMouseButton(int heldKey)
    {
        var state = new ModifierKeyState();
        state.Synchronize(key => key == heldKey, includeAllKeys: true);
        state.OnKeyDown(0xA2);
        Assert.IsTrue(state.FirstOtherKeyDown(0xA2) >= 0);

        state.Synchronize(_ => false, includeAllKeys: true);
        state.OnKeyDown(0xA2);
        Assert.AreEqual(-1, state.FirstOtherKeyDown(0xA2));
        Assert.IsTrue(state.IsControlDown, "Apply the current event after the async snapshot.");
    }

    [TestMethod]
    public void Synchronize_GenericControlAlias_DoesNotCancelPureLeftControl()
    {
        var state = new ModifierKeyState();
        state.Synchronize(key => key is 0x11 or 0xA2, includeAllKeys: true);
        Assert.AreEqual(-1, state.FirstOtherKeyDown(0xA2));

        state.OnKeyUp(0xA2);
        Assert.IsFalse(state.IsControlDown);
    }

    public static IEnumerable<int> HighFunctionKeys => Enumerable.Range(0x7C, 12);

    [TestMethod]
    [DynamicData(nameof(HighFunctionKeys))]
    public void FirstOtherKeyDown_HighFunctionKeyFromEventOrSnapshot_DoesNotBlockTap(int heldKey)
    {
        var state = new ModifierKeyState();
        state.OnKeyDown(heldKey);
        state.OnKeyDown(0xA2);
        Assert.AreEqual(-1, state.FirstOtherKeyDown(0xA2));

        state.Synchronize(key => key == heldKey, includeAllKeys: true);
        state.OnKeyDown(0xA2);
        Assert.AreEqual(-1, state.FirstOtherKeyDown(0xA2));
        Assert.IsTrue(state.IsControlDown);

        state.OnKeyDown(0x56);
        Assert.IsTrue(state.FirstOtherKeyDown(0xA2) >= 0, "Ignoring a function key must not hide Ctrl+V.");
    }

    // Both ends of every reserved, unassigned or undefined range, of the gamepad range, and 0xFF, which
    // the 1-254 snapshot never clears once an event put it down.
    public static IEnumerable<int> UnassignedKeys =>
        [0x07, 0x0A, 0x0B, 0x0E, 0x0F, 0x3A, 0x40, 0x5E, 0x88, 0x8F, 0x97, 0x9F, 0xB8, 0xB9, 0xC3, 0xDA, 0xE0, 0xE8, 0xFF];

    [TestMethod]
    [DynamicData(nameof(UnassignedKeys))]
    public void FirstOtherKeyDown_UnassignedKeyFromEventOrSnapshot_DoesNotBlockTap(int heldKey)
    {
        var state = new ModifierKeyState();
        state.OnKeyDown(heldKey);
        state.OnKeyDown(0xA2);
        Assert.AreEqual(-1, state.FirstOtherKeyDown(0xA2));

        state.Synchronize(key => key == heldKey, includeAllKeys: true);
        state.OnKeyDown(0xA2);
        Assert.AreEqual(-1, state.FirstOtherKeyDown(0xA2));
        Assert.IsTrue(state.IsControlDown);

        state.OnKeyDown(0xA0);
        Assert.IsTrue(state.FirstOtherKeyDown(0xA2) >= 0, "Ignoring a stuck code must not hide Ctrl+Shift.");
    }

    [TestMethod]
    public void FirstOtherKeyDown_EveryHeldCode_BlocksTapUnlessIgnored()
    {
        // F13-F24, then Microsoft's reserved/unassigned/undefined codes, gamepad and 0xFF. Everything else --
        // mouse buttons, OEM-specific codes, 0xC1-0xC2 and every assigned key -- still makes a chord.
        (int First, int Last)[] ignoredRanges = [(0x7C, 0x87), (0x07, 0x07), (0x0A, 0x0B), (0x0E, 0x0F),
            (0x3A, 0x40), (0x5E, 0x5E), (0x88, 0x8F), (0x97, 0x9F), (0xB8, 0xB9), (0xE0, 0xE0), (0xE8, 0xE8), (0xC3, 0xDA), (0xFF, 0xFF)];
        var ignored = ignoredRanges.SelectMany(r => Enumerable.Range(r.First, r.Last - r.First + 1)).ToHashSet();
        foreach (var heldKey in Enumerable.Range(1, 255).Where(key => key is not (0x11 or 0xA2)))
        {
            var state = new ModifierKeyState();
            state.OnKeyDown(heldKey);
            state.OnKeyDown(0xA2);
            Assert.AreEqual(!ignored.Contains(heldKey), state.FirstOtherKeyDown(0xA2) >= 0, $"0x{heldKey:X2}");
        }
    }
}
