using ConsoleForge.Core;
using static ConsoleForge.Tests.Core.VimKit;

namespace ConsoleForge.Tests.Core;

/// <summary>Text objects (<c>iw</c>, <c>a(</c>, <c>i"</c>, <c>ip</c>…) after an operator and in Visual mode.</summary>
public class VimStateTextObjectTests
{
    // ── Words ─────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("foo |bar baz", "diw", "foo | baz")]
    [InlineData("foo b|ar baz", "diw", "foo | baz")]
    [InlineData("foo ba|r baz", "diw", "foo | baz")]
    [InlineData("foo bar| baz", "diw", "foo bar|baz")]
    [InlineData("foo |bar baz", "daw", "foo |baz")]
    [InlineData("foo bar |baz", "daw", "foo ba|r")]
    [InlineData("|foo bar", "daw", "|bar")]
    [InlineData("foo|.bar", "diw", "foo|bar")]
    [InlineData("foo|.bar", "daw", "foo|bar")]
    [InlineData("foo.ba|r", "diw", "foo|.")]
    [InlineData("foo(ba|r)", "diW", "|")]
    [InlineData("foo(ba|r) x", "daW", "|x")]
    [InlineData("  | foo", "diw", "|foo")]
    [InlineData("foo   |bar", "daw", "fo|o")]
    [InlineData("|a b c d", "d2iw", "|b c d")]
    [InlineData("|a b c d", "d3iw", "| c d")]
    [InlineData("|a b c d", "d2aw", "|c d")]
    [InlineData("|a b c d", "2daw", "|c d")]
    [InlineData("a b |c", "d2aw", "a |b")]
    [InlineData("|", "diw", "|")]
    [InlineData("|a\nb", "diw", "|\nb")]
    public void WordObjects_WithAnOperator(string before, string keys, string after) => Check(before, keys, after);

    [Fact]
    public void ChangeInnerWord_StartsTypingInPlace() => Check("foo |bar baz", "ciwX<Esc>", "foo |X baz");

    [Fact]
    public void ChangeAWord_KeepsNothingOfTheTrailingBlank() => Check("foo |bar baz", "cawX<Esc>", "foo |Xbaz");

    [Fact]
    public void YankInnerWord_FillsTheRegisterAndMovesToItsStart()
    {
        var s = From("foo ba|r baz").Run("yiw");
        Assert.Equal("bar", s.Register.Text);
        Assert.Equal("foo |bar baz", Show(s));
        Assert.Equal("bar", s.YankRegister.Text);
    }

    [Fact]
    public void AWordObject_IsOneUndoStep()
    {
        var s = From("foo |bar baz").Run("ciwX<Esc>");
        Assert.Equal("foo X baz", s.Text.Text());
        Assert.Equal("foo bar baz", s.Run("u").Text.Text());
    }

    // ── Brackets ──────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("f(a, |b)", "di(", "f(|)")]
    [InlineData("f(a, |b)", "di)", "f(|)")]
    [InlineData("f(a, |b)", "dib", "f(|)")]
    [InlineData("f(a, |b)", "da(", "|f")]
    [InlineData("f(a, |b) + g(c)", "dab", "f| + g(c)")]
    [InlineData("f|(a)", "di(", "f(|)")]
    [InlineData("f(a|)", "ci(x<Esc>", "f(|x)")]
    [InlineData("f(|)", "ci(x<Esc>", "f(|x)")]
    [InlineData("f(|)", "di(", "f(|)")]
    [InlineData("f(a, (b|, c), d)", "di(", "f(a, (|), d)")]
    [InlineData("f(a, (b|, c), d)", "2di(", "f(|)")]
    [InlineData("f(a, (b|, c), d)", "d2i(", "f(|)")]
    [InlineData("f(a, (b|, c), d)", "d2a(", "|f")]
    [InlineData("f(a, (b|, c), d)", "da(", "f(a, |, d)")]
    [InlineData("x [1, |2] y", "di]", "x [|] y")]
    [InlineData("x [1, |2] y", "da[", "x | y")]
    [InlineData("a {b, |c} d", "ciBx<Esc>", "a {|x} d")]
    [InlineData("a {b, |c} d", "diB", "a {|} d")]
    [InlineData("a <b, |c> d", "di<", "a <|> d")]
    [InlineData("a <b, |c> d", "da>", "a | d")]
    [InlineData("f(a, |b", "di(", "f(a, |b")]
    [InlineData("a, |b)", "di(", "a, |b)")]
    [InlineData("|abc", "di(", "|abc")]
    public void BracketObjects_OnOneLine(string before, string keys, string after) => Check(before, keys, after);

    [Theory]
    [InlineData("begin {\n    a\n    b|\n}", "di{", "begin {\n|}")]
    [InlineData("begin {\n    a\n    b|\n}", "diB", "begin {\n|}")]
    [InlineData("begin {\n    a|\n    b\n}", "ci{x<Esc>", "begin {\n|x\n}")]
    [InlineData("begin {\n    a|\n    b\n}", "da{", "begin| ")]
    [InlineData("begin {\n    a|\n    b\n}\nafter", "dap", "|")]
    [InlineData("f(a,\n  |b)", "di(", "f(|)")]
    [InlineData("f(a,\n  b|) x", "da(", "f| x")]
    [InlineData("x(\n  a,\n  |b) + 1", "di(", "x(\n|) + 1")]
    [InlineData("x(a, b\n|)", "di(", "x|(\n)")]
    [InlineData("{\n|}", "di{", "{\n|}")]
    public void BracketObjects_AcrossLines(string before, string keys, string after) => Check(before, keys, after);

    [Fact]
    public void InnerBraceBlock_IsTakenWholeLinesAndYankedLinewise()
    {
        var s = From("{\n    a\n    b|\n}").Run("yi{");
        Assert.True(s.Register.Linewise);
        Assert.Equal("    a\n    b", s.Register.Text);
    }

    [Fact]
    public void ASqlInList_ChangesAcrossLinesAndNestedParens()
    {
        const string sql = "SELECT * FROM t WHERE id IN (\n    1,\n    2|,\n    3\n)";
        Assert.Equal("SELECT * FROM t WHERE id IN (\n|)", Show(From(sql).Run("di(")));
        Assert.Equal("SELECT * FROM t WHERE id IN (\n|)", Show(From(sql).Run("vi(d")));
        Assert.Equal("    1,\n    2,\n    3", From(sql).Run("yi(").Register.Text);
        Assert.Equal("SELECT * FROM t WHERE id IN| ", Show(From(sql).Run("da(")));

        const string nested = "SELECT f(a, (b + |c), d) FROM t";
        Assert.Equal("SELECT f(a, |(), d) FROM t", Show(From(nested).Run("ci(<Esc>")));
        Assert.Equal("SELECT f(|) FROM t", Show(From(nested).Run("d2i(")));
    }

    // ── Quotes ────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("x = 'a|bc' + 'd'", "di'", "x = '|' + 'd'")]
    [InlineData("|x = 'abc'", "di'", "x = '|'")]
    [InlineData("x = |'abc'", "di'", "x = '|'")]
    [InlineData("x = 'abc|'", "di'", "x = '|'")]
    [InlineData("x = 'a|bc' + 'd'", "da'", "x = |+ 'd'")]
    [InlineData("say \"he|llo\" now", "da\"", "say |now")]
    [InlineData("say \"he|llo\"", "da\"", "sa|y")]
    [InlineData("say \"he|llo\" now", "yi\"P", "say \"hell|ohello\" now")]
    [InlineData("a `b|c` d", "ci`x<Esc>", "a `|x` d")]
    [InlineData("a \"b\\\"|c\" d", "di\"", "a \"|\" d")]
    [InlineData("a \"b|c\" d", "d2i\"", "a | d")]
    [InlineData("ab|c", "di\"", "ab|c")]
    [InlineData("a \"b|c d", "di\"", "a \"b|c d")]
    [InlineData("a '|' b", "ci'x<Esc>", "a '|x' b")]
    // Vim's own rule: the quote before the cursor opens, whether or not it closed a string.
    [InlineData("'a' x| 'b'", "di'", "'a'|'b'")]
    public void QuoteObjects(string before, string keys, string after) => Check(before, keys, after);

    [Fact]
    public void Quotes_DoNotLookAtOtherLines()
    {
        var s = From("'a\n|b'").Run("di'");
        Assert.Equal("'a\n|b'", Show(s));
    }

    // ── Paragraphs ────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("a\nb|\n\nc", "dip", "|\nc")]
    [InlineData("a\nb|\n\nc", "dap", "|c")]
    [InlineData("a\n|\nb", "dip", "a\n|b")]
    [InlineData("a\n|\nb", "dap", "|a")]
    [InlineData("a\n\nb|", "dap", "|a")]
    [InlineData("a\n\nb|", "dip", "a\n|")]
    [InlineData("a|\n\nb\n\nc", "d2ip", "|b\n\nc")]
    [InlineData("a|\n\nb\n\nc", "d2ap", "|c")]
    [InlineData("a|\nb\n\nc", ">ip", "    |a\n    b\n\nc")]
    [InlineData("a|\nb\n   \nc", "dip", "  | \nc")]
    public void ParagraphObjects(string before, string keys, string after) => Check(before, keys, after);

    [Fact]
    public void YankAParagraph_IsLinewise()
    {
        var s = From("a|\nb\n\nc").Run("yap");
        Assert.True(s.Register.Linewise);
        Assert.Equal("a\nb\n", s.Register.Text);
    }

    // ── Visual mode ───────────────────────────────────────────────────────────

    [Theory]
    [InlineData("foo |bar baz", "viwd", "foo | baz")]
    [InlineData("foo |bar baz", "vawd", "foo |baz")]
    [InlineData("foo |bar baz", "viwiwd", "foo |baz")]
    [InlineData("foo |bar baz", "viwiwiwd", "foo| ")]
    [InlineData("f(a, (b|, c), d)", "vi(d", "f(a, (|), d)")]
    [InlineData("f(a, (b|, c), d)", "vi(i(d", "f(|)")]
    [InlineData("f(a, (b|, c), d)", "va(a(d", "|f")]
    [InlineData("f(a, (b|, c), d)", "v2i(d", "f(|)")]
    [InlineData("x = 'a|bc'", "vi'd", "x = '|'")]
    [InlineData("x = 'a|bc'", "va'd", "x |=")]
    [InlineData("a|\nb\n\nc", "vipd", "|\nc")]
    [InlineData("a|\nb\n\nc", "vapd", "|c")]
    [InlineData("a|\nb\n\nc", "Vipd", "|\nc")]
    [InlineData("a|\nb\n\nc", "vipipd", "|c")]
    public void VisualObjects(string before, string keys, string after) => Check(before, keys, after);

    [Fact]
    public void Visual_IwOnASingleCharacterSelection_SelectsTheWord()
    {
        var s = From("foo |bar baz").Run("viw");
        Assert.Equal(VimMode.Visual, s.Mode);
        Assert.Equal("bar", VimStateModeTests.Highlighted(s));
    }

    [Fact]
    public void Visual_IBlockOfLines_SwitchesToVisualLine()
    {
        var s = From("{\n  a|\n  b\n}").Run("vi{");
        Assert.Equal(VimMode.VisualLine, s.Mode);
        Assert.Equal("  a\n  b", VimStateModeTests.Highlighted(s));
    }

    // ── Invalid ───────────────────────────────────────────────────────────────

    [Fact]
    public void AnUnknownObject_IsSwallowedAndLeavesTheTextAlone()
    {
        var s = From("foo |bar").Run("dix");
        Assert.Equal("", s.PendingKeys);
        Assert.Equal("foo |bar", Show(s));
        var v = From("foo |bar").Run("vix");
        Assert.Equal("", v.PendingKeys);
        Assert.Equal(VimMode.Visual, v.Mode);
    }

    [Fact]
    public void ThePendingKeys_ShowAHalfTypedObject()
    {
        Assert.Equal("di", From("|a").Run("di").PendingKeys);
        Assert.Equal("2ci", From("|a").Run("2ci").PendingKeys);
    }

    [Fact]
    public void ANormalModeI_StillStartsInsert() => Check("|a", "ix<Esc>", "|xa");
}
