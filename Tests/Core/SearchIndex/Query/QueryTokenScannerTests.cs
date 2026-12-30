using Lertaro.Core.SearchIndex.Fzf;
using Lertaro.Core.SearchIndex.Query;

namespace Lertaro.Core.Tests.SearchIndex.Query;

[TestClass]
public sealed class QueryTokenScannerTests
{
    [TestMethod]
    [DataRow(@"C:\Project  Files\report.txt", 0)]
    [DataRow(@"C:\Project  Files\report.txt >s", 1)]
    public void Scan_PreservesInternalPathWhitespace(string input, int tokenCount)
    {
        var result = QueryTokenScanner.Scan(input);
        Assert.AreEqual(@"C:\Project  Files\report.txt", result.Text);
        Assert.HasCount(tokenCount, result.Tokens);
    }

    [TestMethod]
    [DataRow(@"D:\abc\ /xxx/")]
    [DataRow(@"D:/abc/ /xxx/")]
    [DataRow(@"D:\abc /xxx/")]
    public void Scan_DirectoryBeforeRegex_PreservesPathAndClause(string query)
    {
        var scan = QueryTokenScanner.Scan(query + @" \audio");
        var parsed = SearchQueryParser.Parse(scan.Text);
        Assert.AreEqual(query, scan.Text);
        Assert.IsTrue(parsed.IsPathMode);
        CollectionAssert.AreEqual(new[] { "xxx" }, parsed.Regexes);
        CollectionAssert.AreEqual(new[] { @"\audio" }, scan.Tokens.ToArray());
    }

    [TestMethod]
    public void Scan_PlainQuery_ReturnsItUnchangedWithNoTokens()
    {
        var result = QueryTokenScanner.Scan("readme");

        Assert.AreEqual("readme", result.Text);
        Assert.IsEmpty(result.Tokens);
    }

    [TestMethod]
    public void Scan_PluginTokenBeforeKeyword_LiftsTokenAndKeepsKeyword()
    {
        var result = QueryTokenScanner.Scan(@"\audio 报告");

        Assert.AreEqual("报告", result.Text);
        CollectionAssert.AreEqual(new[] { @"\audio" }, result.Tokens.ToArray());
    }

    [TestMethod]
    public void Scan_PluginTokenAfterKeyword_LiftsTokenAndKeepsKeyword()
    {
        var result = QueryTokenScanner.Scan(@"报告 \audio");

        Assert.AreEqual("报告", result.Text);
        CollectionAssert.AreEqual(new[] { @"\audio" }, result.Tokens.ToArray());
    }

    [TestMethod]
    public void Scan_TokenInTheMiddleOfKeyword_IsLifted()
    {
        var result = QueryTokenScanner.Scan(@"报告 \img 2024");

        Assert.AreEqual("报告 2024", result.Text);
        CollectionAssert.AreEqual(new[] { @"\img" }, result.Tokens.ToArray());
    }

    [TestMethod]
    public void Scan_MultipleTokensOfBothFamilies_AreLiftedInOrder()
    {
        var result = QueryTokenScanner.Scan(@"报告 <s>20m \audio");

        Assert.AreEqual("报告", result.Text);
        CollectionAssert.AreEqual(new[] { "<s>20m", @"\audio" }, result.Tokens.ToArray());
    }

    [TestMethod]
    public void Scan_SortTokenOnly_LeavesEmptyText()
    {
        var result = QueryTokenScanner.Scan(">c>2008.8.3");

        Assert.AreEqual(string.Empty, result.Text);
        CollectionAssert.AreEqual(new[] { ">c>2008.8.3" }, result.Tokens.ToArray());
    }

    [TestMethod]
    public void Scan_UncPath_IsSearchTextNotAToken()
    {
        // The prefix character doubled is a UNC path, not "\" + keyword -- no keyword can start with '\'.
        var result = QueryTokenScanner.Scan(@"\\server\share\report");

        Assert.AreEqual(@"\\server\share\report", result.Text);
        Assert.IsEmpty(result.Tokens);
    }

    [TestMethod]
    public void Scan_DoubledCustomPrefix_IsSearchTextNotAToken()
    {
        // The exemption reads off the configured prefix, so it is not a hard-coded backslash rule.
        var result = QueryTokenScanner.Scan("//server/share", '/');

        Assert.AreEqual("//server/share", result.Text);
        Assert.IsEmpty(result.Tokens);
    }

    [TestMethod]
    public void Scan_TriggerInsideWord_IsNotAToken()
    {
        // "abc\def" -- the '\' is not the first character, so this is ordinary text.
        var result = QueryTokenScanner.Scan(@"abc\def");

        Assert.AreEqual(@"abc\def", result.Text);
        Assert.IsEmpty(result.Tokens);
    }

    [TestMethod]
    public void Scan_SingleTriggerCharacterAlone_IsNotAToken()
    {
        var result = QueryTokenScanner.Scan(@"report \");

        Assert.AreEqual(@"report \", result.Text);
        Assert.IsEmpty(result.Tokens);
    }

    [TestMethod]
    public void Scan_EscapedSpaceInsideToken_KeepsTokenWhole()
    {
        var result = QueryTokenScanner.Scan(@"report \hello\ world");

        Assert.AreEqual("report", result.Text);
        CollectionAssert.AreEqual(new[] { @"\hello world" }, result.Tokens.ToArray());
    }

    [TestMethod]
    public void Scan_UnbalancedQuote_NoLongerShieldsAToken()
    {
        // Quoting is gone with the rest of the old grammar, so '"' is an ordinary character and cannot
        // make the rest of the query disappear: "\audio" is still read as the token it looks like.
        var result = QueryTokenScanner.Scan(@"report ""x \audio");

        Assert.AreEqual(@"report ""x", result.Text);
        CollectionAssert.AreEqual(new[] { @"\audio" }, result.Tokens.ToArray());
    }

    [TestMethod]
    public void Scan_CustomPluginPrefix_IsHonoured()
    {
        var result = QueryTokenScanner.Scan(@"report #audio", '#');

        Assert.AreEqual("report", result.Text);
        CollectionAssert.AreEqual(new[] { "#audio" }, result.Tokens.ToArray());
    }

    [TestMethod]
    public void Scan_EmptyQuery_ReturnsEmpty()
    {
        var result = QueryTokenScanner.Scan(string.Empty);

        Assert.AreEqual(string.Empty, result.Text);
        Assert.IsEmpty(result.Tokens);
    }

    [TestMethod]
    public void Scan_ColonIsNotATokenTrigger()
    {
        // ':' is the exclusion operator, not a token prefix -- it must survive scanning untouched.
        var result = QueryTokenScanner.Scan(@"报告 :temp");

        Assert.AreEqual(@"报告 :temp", result.Text);
        Assert.IsEmpty(result.Tokens);
    }

    [TestMethod]
    public void Scan_SlashPrefix_EatsTheRegexClause()
    {
        // Why '/' is listed as a reserved leading character (SearchSyntaxReserved): the scanner compares
        // the prefix against the first character and nothing else, so a '/' prefix claims every word that
        // starts with a slash -- including a regex clause, which is lifted out as a token and never
        // reaches RegexQueryParser. The user-visible result is that "/\.md$/" silently stops filtering.
        var result = QueryTokenScanner.Scan(@"/^report.*\.md$/ report", '/');

        Assert.AreEqual("report", result.Text);
        CollectionAssert.AreEqual(new[] { @"/^report.*\.md$/" }, result.Tokens.ToArray());
    }

    [TestMethod]
    public void StripExclusionBypass_LeadingAsterisk_IsStrippedAndFlagged()
    {
        var result = QueryTokenScanner.StripExclusionBypass("*readme", out var bypass);

        Assert.AreEqual("readme", result);
        Assert.IsTrue(bypass);
    }

    [TestMethod]
    public void StripExclusionBypass_NoAsterisk_IsUnchanged()
    {
        var result = QueryTokenScanner.StripExclusionBypass("readme", out var bypass);

        Assert.AreEqual("readme", result);
        Assert.IsFalse(bypass);
    }

    [TestMethod]
    public void StripExclusionBypass_EmptyQuery_DoesNotThrow()
    {
        var result = QueryTokenScanner.StripExclusionBypass("", out var bypass);

        Assert.AreEqual("", result);
        Assert.IsFalse(bypass);
    }

    [TestMethod]
    [DataRow(@"\hidden desktop.ini", "desktop.ini")]
    [DataRow(@"desktop.ini \hidden", "desktop.ini")]
    [DataRow(@"report \hidden final", "report final")]
    [DataRow(@"report \HIDDEN final", "report final")]
    [DataRow(@"report \hidden \hidden final", "report final")]
    public void StripHidden_RemovesModifierAnywhereAndFlagsIt(string query, string expected)
    {
        var result = QueryTokenScanner.StripHidden(query, out var includeHidden);

        Assert.AreEqual(expected, result);
        Assert.IsTrue(includeHidden);
    }

    [TestMethod]
    [DataRow(@"\\hidden")]
    [DataRow(@"C:\hidden")]
    [DataRow(@"abc\hidden")]
    [DataRow(@"/\hidden/")]
    public void StripHidden_EmbeddedOrDoubledPrefix_IsNotTheModifier(string query)
    {
        var result = QueryTokenScanner.StripHidden(query, out var includeHidden);

        Assert.AreEqual(query, result);
        Assert.IsFalse(includeHidden);
    }

    [TestMethod]
    public void StripHidden_WithoutModifier_ReturnsQueryUntouched()
    {
        var query = @"  C:\Project  Files\report.txt  ";

        var result = QueryTokenScanner.StripHidden(query, out var includeHidden);

        Assert.AreEqual(query, result);
        Assert.IsFalse(includeHidden);
    }

    [TestMethod]
    public void StripHidden_OnlyModifier_LeavesOtherTokensScannable()
    {
        var stripped = QueryTokenScanner.StripHidden(@"\hidden \audio", out var includeHidden);
        var scan = QueryTokenScanner.Scan(stripped);

        Assert.IsTrue(includeHidden);
        Assert.AreEqual(string.Empty, scan.Text);
        CollectionAssert.AreEqual(new[] { @"\audio" }, scan.Tokens.ToArray());
    }

    [TestMethod]
    public void StripHidden_RunsAfterExclusionBypass_SoStarHiddenCombinesBoth()
    {
        var withoutBypass = QueryTokenScanner.StripExclusionBypass(@"*\hidden report", out var bypass);
        var result = QueryTokenScanner.StripHidden(withoutBypass, out var includeHidden);

        Assert.IsTrue(bypass);
        Assert.IsTrue(includeHidden);
        Assert.AreEqual("report", result);
    }

    [TestMethod]
    public void StripHidden_EmptyQuery_DoesNotThrow()
    {
        var result = QueryTokenScanner.StripHidden("", out var includeHidden);

        Assert.AreEqual("", result);
        Assert.IsFalse(includeHidden);
    }

    // The composed path the documentation describes: scan, then parse what the scanner left.
    [TestMethod]
    public void Scan_EscapedSpaceInOrdinaryText_LeavesTwoAndedTerms()
    {
        // A backslash in ordinary text is preserved, including directly before a separator.
        var scan = QueryTokenScanner.Scan(@"final\ report");
        var pattern = FzfPattern.Parse(scan.Text);

        Assert.AreEqual(@"final\ report", scan.Text);
        Assert.HasCount(2, pattern.TermSets);
    }

    [TestMethod]
    public void Scan_PhraseRecipeNeedsTheSpaceWrittenAsACharacterClass()
    {
        // A space -- typed or escaped -- is a word boundary before the clause parser runs, so an escaped
        // space inside a clause leaves no clause at all. "/final\sreport/" types no space and works.
        var escaped = FzfPattern.Parse(QueryTokenScanner.Scan(@"/final\ report/").Text);
        var written = FzfPattern.Parse(QueryTokenScanner.Scan(@"/final\sreport/").Text);

        Assert.IsFalse(escaped.TryMatch("final report.txt", out _, FzfScoringScheme.Default));
        Assert.IsTrue(written.TryMatch("final report.txt", out _, FzfScoringScheme.Default));
        Assert.IsFalse(written.TryMatch("final-x report.txt", out _, FzfScoringScheme.Default));
    }
}
