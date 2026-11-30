namespace Lertaro.Core.SearchIndex;

// Shared monotonic ranking kernel (V3). The quick/inline windows sort RankKey arrays via RankKeyComparer;
// the full window decorates SearchResult rows once via SearchResultRanking and sorts via
// RankedSearchResultComparer. Both windows share the section, grade, band, tie-break and tail rules;
// only the quick/inline window carries the configured result-type order:
//
//   Section 0 Pinned       explicit High+AlwaysTop pins first, then strong user Favorites
//   Section 1 Boosted      ordinary High/Normal textual matches (Grade 0..3: ExactIdentity .. SecondaryField)
//   Section 2 Low          explicit Low-priority textual matches (Grade 0..3)
//   Section 3 HistoryTail  pure learned query->path history associations (Grade 4, never jumps ahead of text)

public enum RankSection
{
    Pinned = 0,
    Boosted = 1,
    Low = 2,
    HistoryTail = 3,
}

public enum HistoryTier
{
    None = 0,
    Tail = 1,
    H3 = 2,
    H5 = 3,
}

public readonly record struct RankSignals(
    MatchRank Match,
    bool IsHistoryOnly,
    bool IsFavorite,
    IndexRuleEffect Priority,
    bool AlwaysTop,
    int HistoryScoreX100,
    int TypeRank,
    bool IsDir,
    string Name,
    string NormalizedPath,
    int Drive,
    ulong EngineTie = 0,
    bool TypeRankApplies = true,
    // False when the caller knows nothing outranks the file bucket in the user's result-type order: an
    // exact-named directory then keeps its ExactIdentity (see RankPolicy.GradeForRanking).
    bool DemoteDirectoryIdentity = true,
    // True for a file row (not a directory) that sits in the file bucket while a type other than Folders
    // outranks Files: its exact name is then capped like a directory's (see RankPolicy.GradeForRanking). Off
    // by default, so only the quick window, which owns a type order, ever sets it.
    bool DemoteFileIdentity = false);

public readonly record struct RankKey(
    byte AlwaysTop,
    byte Section,
    int Score,
    int HistoryTie,
    int TypeRank,
    MatchRank Match,
    bool IsDir,
    string Name,
    string NormalizedPath,
    int Drive,
    ulong EngineTie,
    byte FavoritePin = 0,
    MatchEvidenceGrade Grade = MatchEvidenceGrade.DirectStrong,
    bool IsFavorite = false,
    IndexRuleEffect Priority = IndexRuleEffect.Normal,
    HistoryTier Tier = HistoryTier.None,
    bool TypeRankApplies = true)
{
    public RankTail Tail => new(IsDir, Name, NormalizedPath, Drive, EngineTie);
    // The configured result-type order is a late tie-break, not a group: section, grade, priority,
    // history band and the match placement (contiguity, shape, start) all run first; only coverage and
    // match tier come after it. When a type other than Folders sits above Files,
    // RankKeyComparer.TypeBeforeStart moves it ahead of the left edge and start between two whole-word or two
    // word-start hits. It only compares the four built-in buckets
    // (Applications, System settings, Files, Folders); every other row shares one rank behind them.
    public int EffectiveTypeRank => TypeRank;
}

public static class RankPolicy
{
    /// <summary>Monotonic evidence-first ranking model version.</summary>
    public const int Version = 3;

    public const int HistoryFiveThresholdX100 = 500;
    public const int HistoryThreeThresholdX100 = 300;
    public const int HistoryFiveMax = 3;
    public const int HistoryThreeMax = 10;

    public static bool IsPreferenceEligible(MatchEvidenceGrade grade) =>
        grade is MatchEvidenceGrade.ExactIdentity or MatchEvidenceGrade.DirectStrong;

    public static int PriorityOrder(IndexRuleEffect priority) => priority switch
    {
        IndexRuleEffect.High => 0,
        IndexRuleEffect.Normal => 1,
        _ => 2,
    };

    public static RankSection Section(
        IndexRuleEffect priority,
        bool explicitAlwaysTop,
        bool favoritePin,
        bool isHistoryOnly,
        MatchEvidenceGrade grade)
    {
        if (explicitAlwaysTop || favoritePin)
            return RankSection.Pinned;
        if (isHistoryOnly || grade == MatchEvidenceGrade.LearnedAlias)
            return RankSection.HistoryTail;
        if (priority == IndexRuleEffect.Low)
            return RankSection.Low;
        return RankSection.Boosted;
    }

    public static RankSection Section(in RankSignals s, HistoryTier tier, in MatchEvidence evidence = default)
    {
        var grade = GradeForRanking(s, evidence);
        var explicitAlwaysTop = s.AlwaysTop && s.Priority == IndexRuleEffect.High;
        var favoritePin = !explicitAlwaysTop && s.IsFavorite && !s.IsHistoryOnly && IsPreferenceEligible(grade);
        return Section(s.Priority, explicitAlwaysTop, favoritePin, s.IsHistoryOnly, grade);
    }

    /// <summary>
    /// Diagnostic ordinal score for trace schema compatibility. Ordering compares structured fields
    /// directly via <see cref="RankKeyComparer"/> rather than cardinal score exchange rates.
    /// </summary>
    public static int DiagnosticScore(
        RankSection section,
        bool explicitAlwaysTop,
        bool favoritePin,
        MatchEvidenceGrade grade,
        IndexRuleEffect priority,
        HistoryTier tier) => section switch
    {
        RankSection.Pinned when explicitAlwaysTop => 500 - (int)grade * 10,
        RankSection.Pinned when favoritePin => 400 - (int)grade * 10,
        RankSection.Boosted => 300 - (int)grade * 20 + (priority == IndexRuleEffect.High ? 2 : 0) + (int)tier,
        RankSection.Low => 100 - (int)grade * 10 + (int)tier,
        _ => 10 + (int)tier,
    };

    public static HistoryTier EffectiveHistoryTier(
        HistoryTier tier,
        MatchEvidenceGrade grade,
        bool isHistoryOnly)
    {
        if (isHistoryOnly || grade == MatchEvidenceGrade.LearnedAlias)
            return tier;
        return IsPreferenceEligible(grade) && tier is HistoryTier.H5 or HistoryTier.H3
            ? tier
            : HistoryTier.None;
    }

    public static int HistoryTie(
        bool isHistoryOnly,
        HistoryTier tier,
        int historyScoreX100,
        MatchEvidenceGrade grade = MatchEvidenceGrade.DirectStrong)
    {
        if (isHistoryOnly || grade == MatchEvidenceGrade.LearnedAlias)
            return tier is HistoryTier.H5 or HistoryTier.H3 or HistoryTier.Tail ? historyScoreX100 : 0;
        return IsPreferenceEligible(grade) && tier is HistoryTier.H5 or HistoryTier.H3
            ? historyScoreX100
            : 0;
    }

    public static RankKey BuildKey(in RankSignals s, HistoryTier tier, in MatchEvidence evidence = default)
    {
        var grade = GradeForRanking(s, evidence);
        var explicitAlwaysTop = s.AlwaysTop && s.Priority == IndexRuleEffect.High;
        var favoritePin = !explicitAlwaysTop && s.IsFavorite && !s.IsHistoryOnly && IsPreferenceEligible(grade);
        var section = Section(s.Priority, explicitAlwaysTop, favoritePin, s.IsHistoryOnly, grade);
        var effectiveTier = EffectiveHistoryTier(tier, grade, s.IsHistoryOnly);
        var historyTie = HistoryTie(s.IsHistoryOnly, effectiveTier, s.HistoryScoreX100, grade);
        var diagScore = DiagnosticScore(section, explicitAlwaysTop, favoritePin, grade, s.Priority, effectiveTier);

        return new RankKey(
            explicitAlwaysTop ? (byte)1 : (byte)0,
            (byte)section,
            diagScore,
            historyTie,
            s.TypeRank,
            s.IsHistoryOnly ? MatchRank.NoMatch : s.Match,
            s.IsDir,
            s.Name,
            s.NormalizedPath,
            s.Drive,
            s.EngineTie,
            favoritePin ? (byte)1 : (byte)0,
            grade,
            s.IsFavorite,
            s.Priority,
            effectiveTier,
            s.TypeRankApplies);
    }

    // Quick Search caps exact file/folder names at DirectStrong when another non-file type leads
    // that bucket. This lets the configured type order resolve equal placements (NVIDIA app versus
    // nvidia.ico). A later match still loses on placement unless priority or history decides first, or
    // a type other than Folders sits above Files and both hits are whole words or both word starts
    // (RankKeyComparer.TypeBeforeStart).
    // Callers control the two caps independently; shortcuts using the application rank keep identity.
    private static MatchEvidenceGrade GradeForRanking(in RankSignals s, in MatchEvidence evidence)
    {
        var strong = !s.IsHistoryOnly && s.Match.IsStrong;
        var grade = MatchEvidence.ResolveGrade(evidence, s.Match, s.IsHistoryOnly, strong);
        var capped = s.IsDir ? s.DemoteDirectoryIdentity : s.DemoteFileIdentity;
        return capped && grade == MatchEvidenceGrade.ExactIdentity
            ? MatchEvidenceGrade.DirectStrong
            : grade;
    }

    /// <summary>
    /// Assigns capped H5/H3 tiers by decayed score. Only history-only or strong filename matches qualify;
    /// remaining history-only rows become Tail. Candidate enumeration order does not affect the result.
    /// </summary>
    public static IReadOnlyDictionary<string, HistoryTier> BuildHistoryBudget(
        IEnumerable<RankSignals> candidates,
        int fiveMax = HistoryFiveMax,
        int threeMax = HistoryThreeMax) =>
        BuildHistoryBudget(candidates, tierEligiblePaths: null, fiveMax, threeMax);

    /// <summary>
    /// Same budget, but only rows on <paramref name="tierEligiblePaths"/> may spend an H5/H3 slot.
    /// A Grade 2/3 row cannot read a lifted tier (<see cref="EffectiveHistoryTier"/> drops it), so it
    /// must not spend a slot whose lift it will never use. History-only rows always qualify.
    /// </summary>
    public static IReadOnlyDictionary<string, HistoryTier> BuildHistoryBudget(
        IEnumerable<RankSignals> candidates,
        IReadOnlySet<string>? tierEligiblePaths,
        int fiveMax = HistoryFiveMax,
        int threeMax = HistoryThreeMax)
    {
        fiveMax = Math.Max(0, fiveMax);
        threeMax = Math.Max(0, threeMax);
        var tiers = new Dictionary<string, HistoryTier>(StringComparer.OrdinalIgnoreCase);
        var qualified = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var historyOnlyPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var s in candidates)
        {
            var path = s.NormalizedPath;
            if (s.IsHistoryOnly)
            {
                historyOnlyPaths.Add(path);
            }
            else if (tierEligiblePaths != null && !tierEligiblePaths.Contains(path))
            {
                // The row stays in the candidate set, but it cannot spend a history slot: its grade
                // never reads the tier, so letting it qualify would only mislabel the trace and badge
                // (or, on a tied score, take a band from a row that can use it).
                continue;
            }

            if (s.HistoryScoreX100 < HistoryThreeThresholdX100)
                continue;
            if (!s.IsHistoryOnly && !s.Match.IsStrong)
                continue;

            if (!qualified.TryGetValue(path, out var best) || s.HistoryScoreX100 > best)
                qualified[path] = s.HistoryScoreX100;
        }

        var ordered = new List<(string Path, int Score)>(qualified.Count);
        foreach (var (path, score) in qualified)
            ordered.Add((path, score));
        ordered.Sort(static (a, b) =>
        {
            var byScore = b.Score.CompareTo(a.Score);
            return byScore != 0 ? byScore : string.CompareOrdinal(a.Path, b.Path);
        });

        var fiveTaken = 0;
        var threeTaken = 0;
        foreach (var (path, score) in ordered)
        {
            if (score >= HistoryFiveThresholdX100 && fiveTaken < fiveMax)
            {
                fiveTaken++;
                Assign(tiers, path, HistoryTier.H5);
            }
            else if (threeTaken < threeMax)
            {
                threeTaken++;
                Assign(tiers, path, HistoryTier.H3);
            }
        }

        foreach (var path in historyOnlyPaths)
            Assign(tiers, path, HistoryTier.Tail);

        return tiers;
    }

    private static void Assign(Dictionary<string, HistoryTier> tiers, string path, HistoryTier tier)
    {
        if (!tiers.TryGetValue(path, out var existing) || tier > existing)
            tiers[path] = tier;
    }

    public static int CompareCommonTail(in RankTail x, in RankTail y)
    {
        var compare = x.IsDir.CompareTo(y.IsDir);
        if (compare != 0)
            return compare;

        compare = SearchNameOrderComparer.Instance.Compare(x.Name, y.Name);
        if (compare != 0)
            return compare;

        compare = x.Name.Length.CompareTo(y.Name.Length);
        if (compare != 0)
            return compare;

        compare = x.NormalizedPath.Length.CompareTo(y.NormalizedPath.Length);
        if (compare != 0)
            return compare;

        compare = x.Drive.CompareTo(y.Drive);
        if (compare != 0)
            return compare;

        compare = string.Compare(x.NormalizedPath, y.NormalizedPath, StringComparison.OrdinalIgnoreCase);
        if (compare != 0)
            return compare;

        compare = string.CompareOrdinal(x.NormalizedPath, y.NormalizedPath);
        if (compare != 0)
            return compare;

        return x.EngineTie.CompareTo(y.EngineTie);
    }

    public static int DriveRank(string? drive) => string.IsNullOrEmpty(drive) ? 0 : char.ToUpperInvariant(drive[0]);

    // The full-window ordering up to (and including) the packed quality key, as one integer: section,
    // then the fields THAT SECTION compares, then the quality key -- exactly the sequence
    // RankedSearchResultComparer's slow path runs before the history tie. Because two rows in different
    // sections never compare past the section bits, the section-specific slots may differ per section;
    // a slot a section does not compare is left zero for all of its rows and therefore has no effect.
    //
    // History tie is deliberately absent: it is an unbounded score, and the slow path still handles every
    // pair where it is non-zero.
    //
    //   bits 45-44  section
    //   bit  43     not alwaysTop        (Pinned)
    //   bit  42     not favoritePin      (Pinned)
    //   bits 41-39  grade
    //   bit  38     not favorite         (Boosted/HistoryTail)
    //   bits 37-36  priority order
    //   bits 35-34  not history tier
    //   bits 33-2   packed quality key
    public static ulong OrderKey(
        RankSection section,
        bool alwaysTop,
        bool favoritePin,
        MatchEvidenceGrade grade,
        bool isFavorite,
        IndexRuleEffect priority,
        HistoryTier tier,
        ulong rankSortKey)
    {
        var quality = rankSortKey == 0 ? uint.MaxValue : (uint)(rankSortKey >> 32);
        var key = (ulong)(byte)section << 44;
        switch (section)
        {
            case RankSection.Pinned:
                key |= (alwaysTop ? 0UL : 1UL) << 43;
                key |= (favoritePin ? 0UL : 1UL) << 42;
                key |= (ulong)PriorityOrder(priority) << 36;
                break;
            case RankSection.Low:
                break;
            default:
                key |= (isFavorite ? 0UL : 1UL) << 38;
                key |= (ulong)PriorityOrder(priority) << 36;
                break;
        }

        key |= (ulong)(int)grade << 39;
        key |= (ulong)(3 - ((int)tier & 3)) << 34;
        return key | ((ulong)quality << 2);
    }
}

public readonly record struct RankTail(bool IsDir, string Name, string NormalizedPath, int Drive, ulong EngineTie);

public sealed class RankKeyComparer : IComparer<RankKey>
{
    public static readonly RankKeyComparer Instance = new(filesTypeRank: null);

    // The quick window's comparer when a type other than Folders sits above Files in the user's order, i.e.
    // when RankContext.DemotedFilesTypeRank is set (pass that rank): a literal hit of a type above Files then
    // also comes before the left edge and start between two whole-word or two word-start hits (see
    // CompareQualityThenType). One small object per sort.
    public static RankKeyComparer TypeBeforeStart(int filesTypeRank) => new(filesTypeRank);

    private readonly int? _filesTypeRank;

    private RankKeyComparer(int? filesTypeRank) => _filesTypeRank = filesTypeRank;

    // True for a comparer from TypeBeforeStart; the ranking export reports it.
    public bool ComparesTypeBeforeStart => _filesTypeRank is not null;

    public int Compare(RankKey x, RankKey y)
    {
        var c = x.Section.CompareTo(y.Section);
        if (c != 0)
            return c;

        switch ((RankSection)x.Section)
        {
            case RankSection.Pinned:
                c = y.AlwaysTop.CompareTo(x.AlwaysTop);
                if (c != 0)
                    return c;
                c = y.FavoritePin.CompareTo(x.FavoritePin);
                if (c != 0)
                    return c;
                c = x.Grade.CompareTo(y.Grade);
                if (c != 0)
                    return c;
                c = RankPolicy.PriorityOrder(x.Priority).CompareTo(RankPolicy.PriorityOrder(y.Priority));
                if (c != 0)
                    return c;
                c = y.Tier.CompareTo(x.Tier);
                if (c != 0)
                    return c;
                c = y.HistoryTie.CompareTo(x.HistoryTie);
                if (c != 0)
                    return c;
                c = CompareQualityThenType(x, y);
                return c != 0 ? c : RankPolicy.CompareCommonTail(x.Tail, y.Tail);

            case RankSection.Low:
                c = x.Grade.CompareTo(y.Grade);
                if (c != 0)
                    return c;
                c = y.Tier.CompareTo(x.Tier);
                if (c != 0)
                    return c;
                c = y.HistoryTie.CompareTo(x.HistoryTie);
                if (c != 0)
                    return c;
                c = CompareQualityThenType(x, y);
                return c != 0 ? c : RankPolicy.CompareCommonTail(x.Tail, y.Tail);

            case RankSection.HistoryTail:
                c = y.Tier.CompareTo(x.Tier);
                if (c != 0)
                    return c;
                c = y.HistoryTie.CompareTo(x.HistoryTie);
                if (c != 0)
                    return c;
                c = CompareTypeRank(x, y);
                return c != 0 ? c : RankPolicy.CompareCommonTail(x.Tail, y.Tail);

            default:
                c = x.Grade.CompareTo(y.Grade);
                if (c != 0)
                    return c;
                if (x.IsFavorite != y.IsFavorite)
                    return x.IsFavorite ? -1 : 1;
                c = RankPolicy.PriorityOrder(x.Priority).CompareTo(RankPolicy.PriorityOrder(y.Priority));
                if (c != 0)
                    return c;
                c = y.Tier.CompareTo(x.Tier);
                if (c != 0)
                    return c;
                c = y.HistoryTie.CompareTo(x.HistoryTie);
                if (c != 0)
                    return c;
                c = CompareQualityThenType(x, y);
                return c != 0 ? c : RankPolicy.CompareCommonTail(x.Tail, y.Tail);
        }
    }

    // The type order sits inside the quality ladder: after where the query sits in the name, before how much
    // of the name it covers (see MatchRank.CompareQualityPlacement). A shorter file name must not outvote the
    // user's "Applications first" just because the same prefix explains more of it.
    //
    // TypeBeforeStart also lifts a literal hit of a type above Files ahead of the left edge and start, but only
    // between two whole-word or two word-start hits: under Applications, Files, "Desktop Telly" (app, "telly"
    // at 8) leads telly.zip and cv_telly.png (files, at 0 and 3). Contiguity and shape still run first, so an
    // inside-word or scattered hit is never lifted over a whole-word or word-start one, nor a word-start hit
    // over a whole-word one, and between two inside-word hits the earlier start still wins. With Files first
    // (the never-reordered default) or no order at all, Instance keeps the left edge and start ahead of the
    // type, as before. An indexed shortcut borrows the better of the Files and Applications ranks (not in a
    // file-only list: the Files trigger, a file-filter scope, a file-only tab or a query token), so #437's shortcut 截图截屏标注ocr屏幕批注录屏 ("ocr" a whole word at 6) leads a
    // file named "ocr" here.
    //
    // Only literal hits are lifted (LiftRank). #437: a program matched by two pinyin letters must not jump
    // ahead, and every alias (pinyin) hit is a word start wherever it lands (see MatchRank). "Only when both
    // hits are literal" cannot be a pairwise condition: a literal app at 8 < a literal file at 0 (type), the
    // file < a pinyin app at 4 (start), and that app < the literal app (start) would cycle. So the step
    // compares one value per key instead: its own rank for a literal hit of a type above Files, the Files rank
    // for everything else. A pinyin hit and a hit of Files or of a type below it therefore compete on the
    // start exactly as in Instance; a literal hit of a type above Files leads all of them.
    // The rule is one comparer per sort, never per key, so every pair of a sort is compared the same way.
    private int CompareQualityThenType(in RankKey x, in RankKey y)
    {
        var c = MatchRank.CompareQualityShape(x.Match, y.Match);
        if (c == 0 && _filesTypeRank is int filesTypeRank && x.Match.Shape <= MatchRank.ShapeWordStart)
            c = LiftRank(x, filesTypeRank).CompareTo(LiftRank(y, filesTypeRank));
        if (c == 0)
            c = MatchRank.CompareQualityPosition(x.Match, y.Match);
        if (c == 0)
            c = CompareTypeRank(x, y);
        return c != 0 ? c : MatchRank.CompareQualityDetail(x.Match, y.Match);
    }

    // Only the four built-in buckets (Applications / System settings / Files / Folders) are ordered against each other;
    // every other row shares one rank behind them. That shared rank cannot be "skip the comparison": with
    // coverage after the type step, a pairwise skip makes the sort cyclic (app < file by type, file <
    // plugin row by coverage, plugin row < app by coverage).
    private static int CompareTypeRank(in RankKey x, in RankKey y) =>
        CoreTypeRank(x).CompareTo(CoreTypeRank(y));

    private static int CoreTypeRank(in RankKey key) => key.TypeRankApplies ? key.TypeRank : int.MaxValue;

    // Literal is TierName: the typed text itself occurs in the matched text -- the name, or another of the
    // item's own fields (aliases, shortcut target, product metadata), or a provider's query form found as text
    // -- rather than a pinyin or initials reading. Tier is the strongest term's (HighlightMask.Mark takes the
    // minimum over terms), so a query mixing a literal term and a pinyin term counts as literal.
    private static int LiftRank(in RankKey key, int filesTypeRank)
    {
        var rank = CoreTypeRank(key);
        return key.Match.Tier == MatchRank.TierName && rank < filesTypeRank ? rank : filesTypeRank;
    }
}
