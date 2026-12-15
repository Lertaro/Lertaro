namespace Lertaro.Core.Hook;

internal static class ExplorerWindowRelationshipHelper
{
    internal static bool IsDescendantOrOwned(IntPtr parent, IntPtr child)
    {
        if (parent == IntPtr.Zero || child == IntPtr.Zero) return false;
        return SelfAndAncestors(child).Contains(parent)
            || ExplorerNativeHooks.GetAncestor(child, ExplorerNativeHooks.GA_ROOTOWNER) == parent;
    }

    internal static IEnumerable<IntPtr> SelfAndAncestors(IntPtr current)
    {
        // Walk both links: GetParent covers child and WS_POPUP ownership, while GW_OWNER covers a
        // top-level window whose owner was set through GWL_HWNDPARENT (the inline card's HostOnto)
        // but which GetParent does not report.
        for (var depth = 0; depth < 32 && current != IntPtr.Zero; depth++)
        {
            yield return current;
            var next = ExplorerNativeHooks.GetParent(current);
            if (next == IntPtr.Zero || next == current)
                next = ExplorerNativeHooks.GetWindow(current, ExplorerNativeHooks.GW_OWNER);
            if (next == IntPtr.Zero || next == current) break;
            current = next;
        }
    }
}
