using ConsoleForge.Core;
using static ConsoleForge.Tests.Core.VimKit;

namespace ConsoleForge.Tests.Core;

/// <summary>Counts on inserts and on <c>/</c> <c>?</c> <c>n</c> <c>N</c>, and <c>p</c> over a Visual selection.</summary>
public class VimStateCountAndPutTests
{
    [Theory]
    [InlineData("|a", "3ix<Esc>", "xx|xa")]
    [InlineData("|a", "3ax<Esc>", "axx|x")]
    [InlineData("|a", "2Ab<Esc>", "ab|b")]
    [InlineData("  |a", "2I-<Esc>", "  -|-a")]
    [InlineData("|a", "2ofoo<Esc>", "a\nfoo\nfo|o")]
    [InlineData("|a", "3Ox<Esc>", "x\nx\n|x\na")]
    [InlineData("|z", "2ia<CR>b<Esc>", "a\nba\n|bz")]
    [InlineData("|a", "1ix<Esc>", "|xa")]
    [InlineData("|a", "ix<Esc>", "|xa")]
    public void ACountOnAnInsert_TypesItThatManyTimes(string before, string keys, string after) => Check(before, keys, after);

    [Fact]
    public void ACountedInsert_IsOneUndoStep()
    {
        var s = From("|a").Run("3ix<Esc>");
        Assert.Equal("xxxa", s.Text.Text());
        Assert.Equal("a", s.Run("u").Text.Text());
        Assert.Equal(1, s.Text.UndoDepth);
    }

    [Fact]
    public void ACountedInsert_WithBackspacesRepeatsTheKeysNotTheResult()
    {
        // The keys are what repeat: "ab", Backspace, "c" three times is "ac" three times.
        Assert.Equal("acacacz", From("|z").Run("3iab<BS>c<Esc>").Text.Text());
    }

    [Fact]
    public void AChangeWithACount_IsNotRepeated()
    {
        // 2cw is a count on the change, not on the typing.
        Assert.Equal("X", From("|foo bar").Run("2cwX<Esc>").Text.Text());
    }

    [Fact]
    public void ACountedOpenLine_WithAutoIndent_IndentsEachLine()
    {
        var s = From("  |a") with { AutoIndent = true };
        Assert.Equal("  a\n  x\n  x", s.Run("2ox<Esc>").Text.Text());
    }

    // ── Search counts ─────────────────────────────────────────────────────────

    [Fact]
    public void ACountBeforeSlash_LandsOnThatMatch()
    {
        const string doc = "|a x\nb x\nc x\nd x";
        Assert.Equal("a x\nb |x\nc x\nd x", Show(From(doc).Run("2/x<CR>")));
        Assert.Equal("a x\nb x\nc x\nd |x", Show(From(doc).Run("4/x<CR>")));
    }

    [Fact]
    public void ACountBeforeQuestionMark_SearchesThatFarBack() =>
        Assert.Equal("a x\nb |x\nc x\nd x", Show(From("a x\nb x\nc x\nd |x").Run("2?x<CR>")));

    [Fact]
    public void ACountOnSlash_WrapsAndSaysSo()
    {
        var s = From("a x\nb |x\nc x").Run("3/x<CR>");
        Assert.Equal("a x\nb |x\nc x", Show(s));
        Assert.Contains("BOTTOM", s.Message);
    }

    [Fact]
    public void TheCountIsForgotten_SoTheNextSearchTakesTheFirstMatch()
    {
        var s = From("|a x\nb x\nc x\nd x").Run("3/x<CR>");
        Assert.Equal("a x\nb x\nc |x\nd x", Show(s));
        Assert.Equal("a |x\nb x\nc x\nd x", Show(s.Run("gg0/x<CR>")));
    }

    [Theory]
    [InlineData("|x x x x x", "/x<CR>3n", "x x x x |x")]
    [InlineData("x x x x |x", "?x<CR>2n", "x |x x x x")]
    [InlineData("|x x x x x", "/x<CR>2N", "x x x x |x")]
    public void ACountOnNAndN_StepsThatManyMatches(string before, string keys, string after) => Check(before, keys, after);

    // ── p over a Visual selection ─────────────────────────────────────────────

    [Fact]
    public void P_ReplacesTheSelectionWithTheRegister()
    {
        var s = From("|foo bar").Run("yiwwviwp");
        Assert.Equal("foo foo", s.Text.Text());
        Assert.Equal(VimMode.Normal, s.Mode);
        Assert.Equal("foo fo|o", Show(s));
    }

    [Fact]
    public void P_PutsTheReplacedTextInTheUnnamedRegister_AndLeavesTheYankAlone()
    {
        var s = From("|foo bar").Run("yiwwviwp");
        Assert.Equal("bar", s.Register.Text);
        Assert.False(s.Register.Linewise);
        Assert.Equal("foo", s.YankRegister.Text);
    }

    [Fact]
    public void P_TwiceInARow_PastesWhatTheFirstReplaced() =>
        Assert.Equal("foo bar", From("|foo bar").Run("yiwwviwpbviwp").Text.Text());

    [Fact]
    public void ZeroRegister_KeepsThePastingGoing() =>
        Assert.Equal("foo foo foo", From("|foo bar baz").Run("yiwwviw\"0pwviw\"0p").Text.Text());

    [Fact]
    public void CapitalP_DoesNotChangeTheRegister()
    {
        var s = From("|foo bar").Run("yiwwviwP");
        Assert.Equal("foo foo", s.Text.Text());
        Assert.Equal("foo", s.Register.Text);
    }

    [Fact]
    public void P_WithACount_RepeatsTheText() =>
        Assert.Equal("foo foofoo", From("|foo bar").Run("yiwwviw2p").Text.Text());

    [Fact]
    public void P_LinewiseRegisterOverACharacterSelection_SplitsTheLine()
    {
        var s = From("|a\nb x c").Run("yyjwviwp");
        Assert.Equal("a\nb \na\n c", s.Text.Text());
        Assert.Equal("a\nb \n|a\n c", Show(s));
        Assert.Equal("x", s.Register.Text);
        Assert.False(s.Register.Linewise);
    }

    [Fact]
    public void P_CharacterRegisterOverLines_TakesALineOfItsOwn()
    {
        var s = From("|foo\nbar\nbaz").Run("yiwjVp");
        Assert.Equal("foo\nfoo\nbaz", s.Text.Text());
        Assert.Equal("bar", s.Register.Text);
        Assert.True(s.Register.Linewise);
    }

    [Fact]
    public void P_LinewiseRegisterOverLines_ReplacesThem()
    {
        var s = From("|a\nb\nc").Run("yyjVp");
        Assert.Equal("a\na\nc", s.Text.Text());
        Assert.Equal("a\n|a\nc", Show(s));
        Assert.Equal("b", s.Register.Text);
        Assert.True(s.Register.Linewise);
    }

    [Fact]
    public void P_LinewiseRegisterOverSeveralLines_ReplacesThemAll() =>
        Assert.Equal("a\na", From("|a\nb\nc\nd").Run("yyGVkkp").Text.Text());

    [Fact]
    public void P_IsOneUndoStep()
    {
        var s = From("|foo bar").Run("yiwwviwp");
        Assert.Equal("foo bar", s.Run("u").Text.Text());
    }

    [Fact]
    public void P_WithAnEmptyRegister_DoesNothing()
    {
        var s = From("|foo bar").Run("wviwp");
        Assert.Equal("foo bar", s.Text.Text());
        Assert.Equal(VimMode.Normal, s.Mode);
        Assert.StartsWith("E353", s.Message);
    }

    [Fact]
    public void P_ReplacedText_GoesToTheClipboardWhenSynced()
    {
        var (s, cmds, _) = (From("|foo bar") with { SyncClipboard = true }).RunAll("yiwwviwp");
        Assert.Equal(2, cmds.Count);               // the yank, then the replaced text
        Assert.Equal("foo foo", s.Text.Text());
    }

    [Fact]
    public void P_CanBeRepeatedWithDot()
    {
        // The register holds what the first p replaced, so the repeat puts "bar" over "baz".
        var s = From("|foo bar baz").Run("yiwwviwpw.");
        Assert.Equal("foo foo bar", s.Text.Text());
    }

    // ── Putting over a selection when MaxLines cuts the paste off ─────────────

    [Theory]
    // Whole lines over characters: the line is split and the register goes between the halves.
    [InlineData("a|bc", 1, "yyvp", "|a")]
    [InlineData("a|bc", 1, "yyvP", "|a")]
    [InlineData("a|bc", 2, "yyvp", "a\n|abc")]
    [InlineData("a|bc", 3, "yy2vp", "a\n|abc\nc")]
    [InlineData("a|bc", 3, "yyv3p", "a\n|abc\nabc")]
    [InlineData("one\n  t|wo", 2, "yyvp", "one\n  |t")]
    [InlineData("one\n  t|wo", 2, "yyv2P", "one\n  |t")]
    // Whole lines over whole lines.
    [InlineData("o|ne\ntwo", 2, "yyjV3p", "one\n|one")]
    public void PutOverASelection_AtMaxLines_KeepsWhatFits(string before, int maxLines, string keys, string after)
    {
        var start = VimKit.From(before);
        start = start with { Text = start.Text with { MaxLines = maxLines } };

        var s = start.Run(keys);

        Assert.Equal(after, VimKit.Show(s));
        Assert.Equal(VimMode.Normal, s.Mode);
        Assert.Equal(1, s.Text.UndoDepth);
        Assert.Equal(start.Text.Lines, s.Run("u").Text.Lines);
        Assert.Equal(s.Text.Lines, s.Run("u<C-r>").Text.Lines);
    }

    [Theory]
    [InlineData("Vp")]
    [InlineData("VP")]
    [InlineData("vp")]
    public void PutOverASelection_InADocumentAlreadyOverMaxLines_LeavesTheCursorOnARow(string keys)
    {
        // The limit is not applied to lines a caller loads, so a paste can cut above the selection.
        var s = new VimState(new TextAreaState(["a", "b", "c", "d"], 3, 0, maxLines: 2)) { Register = new VimRegister("x\ny", true) };

        s = s.Run(keys);

        Assert.Equal("a\n|b", VimKit.Show(s));
        Assert.Equal(["a", "b", "c", "d"], s.Run("u").Text.Lines);
    }
}
