using Lertaro.App.Services;
using Lertaro.Core.IndexV2.Space;
using CheckBox = System.Windows.Controls.CheckBox;

namespace Lertaro.App.Views.SpaceAnalyzer;

// Drives the Space Analyzer's "Size on disk" checkbox for the location on screen: enabled with the
// normal hint on NTFS, disabled with an explicit "not NTFS" hint everywhere else, so a click never
// produces a listing made of dashes without an explanation.
internal sealed class SpaceAnalyzerSizeOnDiskToggle(CheckBox toggle)
{
    private bool _supported = true;

    // Applies a concrete location (or null for home, which is decided from the listed entries later).
    public void ApplyLocation(string? location) => _supported = SpaceAnalyzerSizeOnDiskSupport.IsSupported(location);

    // Applies the home listing: size on disk is offered only when at least one listed source can
    // provide it. Returns true when an active size-on-disk view had to be turned off, so the caller
    // reloads with logical sizes.
    public bool ApplyHomeEntries(IReadOnlyList<SpaceIndexEntry> entries)
    {
        _supported = entries.Any(entry => SpaceAnalyzerSizeOnDiskSupport.IsSupported(entry.Path));
        return DisableIfUnsupported();
    }

    public void Update(bool loading)
    {
        toggle.IsEnabled = _supported && !loading;
        toggle.ToolTip = TranslationManager.Instance[_supported ? "Space_AllocationHint" : "Space_AllocationUnsupported"];
    }

    public bool DisableIfUnsupported()
    {
        if (_supported || toggle.IsChecked != true) return false;
        toggle.IsChecked = false;
        return true;
    }
}
