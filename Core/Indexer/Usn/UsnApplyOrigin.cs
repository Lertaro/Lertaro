namespace Lertaro.Core.Indexer.Usn;

// Replay coalesces notifications and skips redundant creates, but data changes
// still require one metadata refresh per surviving file identity.
public enum UsnApplyOrigin
{
    Live,
    Replay,
}
