using Lertaro.Core;
using Lertaro.Core.SearchIndex;

namespace Lertaro.Plugins.PinyinAlias.Tests;

// What RankKeyComparer.TypeBeforeStart (the quick window's comparer when a type other than Folders sits above
// Files) does to pinyin hits, with the real provider matching. Every alias hit is a word start (MatchRank), but
// the comparer lifts only literal hits of a type above Files, so a pinyin hit competes on the start exactly as
// with Instance: the order main gives. Each row is keyed as the quick window keys it under Applications, Files: the app
// (or shortcut) on rank 0, the file on rank 1 with its exact name capped (#546).
[TestClass]
public sealed class TypeAboveFilesPinyinRankingTests
{
    private const int AppRank = 0;
    private const int FilesRank = 1;

    [ClassInitialize]
    public static void RegisterRealProvider(TestContext context)
        => AliasProviderRegistry.Register(new PinyinAliasProvider());

    private static (string[] Instance, string[] TypeBeforeStart) Rank(string query, params (string Name, int Type)[] rows)
    {
        var q = FuzzyQuery.Parse(query);
        var keys = rows.Select(row =>
        {
            var isFile = row.Type == FilesRank;
            var m = q.RankWithEvidence(row.Name, isFile ? MatchEvidenceField.FileName : MatchEvidenceField.DisplayTitle, isDirectory: false);
            Assert.IsTrue(m.Rank.IsMatch, $"precondition: '{query}' matches {row.Name}");
            var path = isFile ? $@"D:\{row.Name}" : $@"C:\Start Menu\{row.Name}.lnk";
            var signals = new RankSignals(m.Rank, false, false, IndexRuleEffect.Normal, false, 0, row.Type, false,
                row.Name, path, RankPolicy.DriveRank(path), DemoteFileIdentity: isFile);
            return (row.Name, Key: RankPolicy.BuildKey(signals, HistoryTier.None, m.Evidence));
        }).ToArray();
        return (
            keys.OrderBy(k => k.Key, RankKeyComparer.Instance).Select(k => k.Name).ToArray(),
            keys.OrderBy(k => k.Key, RankKeyComparer.TypeBeforeStart(FilesRank)).Select(k => k.Name).ToArray());
    }

    // #437: "a program matched by only two pinyin letters must not jump to first". "pm" matches 微软屏幕键盘 by
    // the initials of 屏幕, a word start at 2; pmtools.zip (a literal word start at 0) stays ahead of it, as on
    // main. The literal app "Desktop PM" (whole word at 8) is lifted over the whole-word files that start at 0,
    // as Desktop Telly is: the lift is for literal hits only.
    [TestMethod]
    public void TwoLetterPinyinInitialsApp_StaysBehindAnEarlierWordStartFile_WhileALiteralAppIsLifted()
    {
        var (instance, typeBeforeStart) = Rank("pm",
            ("pmtools.zip", FilesRank), ("pm notes.txt", FilesRank), ("pm.txt", FilesRank),
            ("微软屏幕键盘", AppRank), ("my pmtools.zip", FilesRank), ("Desktop PM", AppRank));

        CollectionAssert.AreEqual(
            new[] { "pm.txt", "pm notes.txt", "Desktop PM", "pmtools.zip", "微软屏幕键盘", "my pmtools.zip" }, instance, string.Join(", ", instance));
        CollectionAssert.AreEqual(
            new[] { "Desktop PM", "pm.txt", "pm notes.txt", "pmtools.zip", "微软屏幕键盘", "my pmtools.zip" }, typeBeforeStart, string.Join(", ", typeBeforeStart));
    }

    // #456's "pm jt" example. A shortcut whose j and t are not adjacent words after 屏幕 (屏幕键盘提示, or literal
    // letters) is no candidate at all, so nothing ranks it. Every other row here is a pinyin hit, so the order is
    // main's: 全屏幕截图 (hit at 1) stays behind 屏幕截图.jpg (hit at 0), and 屏幕录制截图 (hit at 0) leads it on
    // the type order at an equal start, after the #546 cap, as it already did.
    [TestMethod]
    public void PmJt_ScatteredShortcutIsNoCandidate_AndNoPinyinShortcutPassesAnEarlierScreenshot()
    {
        var q = FuzzyQuery.Parse("pm jt");
        Assert.IsFalse(q.RankWithEvidence("屏幕键盘提示", MatchEvidenceField.DisplayTitle, isDirectory: false).Rank.IsMatch);
        Assert.IsFalse(q.RankWithEvidence("屏幕abcjabct", MatchEvidenceField.DisplayTitle, isDirectory: false).Rank.IsMatch);

        var (instance, typeBeforeStart) = Rank("pm jt",
            ("屏幕截图.jpg", FilesRank), ("全屏幕截图", AppRank), ("屏幕录制截图", AppRank));

        CollectionAssert.AreEqual(new[] { "屏幕录制截图", "屏幕截图.jpg", "全屏幕截图" }, instance, string.Join(", ", instance));
        CollectionAssert.AreEqual(new[] { "屏幕录制截图", "屏幕截图.jpg", "全屏幕截图" }, typeBeforeStart, string.Join(", ", typeBeforeStart));
    }
}
