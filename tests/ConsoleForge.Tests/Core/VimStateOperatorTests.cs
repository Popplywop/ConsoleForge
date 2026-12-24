using ConsoleForge.Core;
using static ConsoleForge.Tests.Core.VimKit;

namespace ConsoleForge.Tests.Core;

public class VimStateOperatorTests
{
    [Theory]
    [InlineData("|foo bar baz", "dw", "|bar baz")]
    [InlineData("|foo bar baz", "d2w", "|baz")]
    [InlineData("|foo bar baz", "2dw", "|baz")]
    [InlineData("|foo bar baz", "2d2w", "|")]
    [InlineData("foo |bar baz", "dw", "foo |baz")]
    [InlineData("foo bar |baz", "dw", "foo bar| ")]         // last word: stops at the end of the line
    [InlineData("foo |bar\nbaz", "dw", "foo| \nbaz")]       // ... and does not eat the line break
    [InlineData("foo |bar baz", "db", "|bar baz")]
    [InlineData("foo bar |baz", "d2b", "|baz")]
    [InlineData("|foo bar", "de", "| bar")]
    [InlineData("|foo bar", "d2e", "|")]
    [InlineData("foo b|ar baz", "d$", "foo |b")]
    [InlineData("foo b|ar baz", "D", "foo |b")]
    [InlineData("foo b|ar baz", "d0", "|ar baz")]
    [InlineData("  foo b|ar", "d^", "  |ar")]
    [InlineData("|a,b,c", "df,", "|b,c")]
    [InlineData("|a,b,c", "dt,", "|,b,c")]
    [InlineData("a,b,|c", "dF,", "a,b|c")]
    [InlineData("a,b,|c", "dT,", "a,b,|c")]                  // already beside it: nothing to delete
    [InlineData("|a,b,c,d", "d2f,", "|c,d")]
    [InlineData("abc|d", "dh", "ab|d")]
    [InlineData("a|bcd", "dl", "a|cd")]
    [InlineData("ab|c", "dl", "a|b")]                         // the last character: dl works where l would not
    [InlineData("a|bcd", "d2l", "a|d")]
    [InlineData("abc|d", "d5l", "ab|c")]
    [InlineData("|abc", "dh", "|abc")]
    [InlineData("|abc", "dq", "|abc")]                        // not a motion: cancels
    public void DeleteWithMotion(string before, string keys, string after) => Check(before, keys, after);

    [Theory]
    [InlineData("a\n|b\nc", "dd", "a\n|c")]
    [InlineData("|a\nb\nc", "dd", "|b\nc")]
    [InlineData("a\nb\n|c", "dd", "a\n|b")]                   // the last line: cursor to the new last one
    [InlineData("|only", "dd", "|")]
    [InlineData("|a\nb\nc\nd", "2dd", "|c\nd")]
    [InlineData("|a\nb\nc\nd", "d2d", "|c\nd")]
    [InlineData("|a\nb\nc", "9dd", "|")]                      // fewer lines than the count: all that remain
    [InlineData("a\n|b\nc\nd", "dj", "a\n|d")]
    [InlineData("a\nb\n|c\nd", "dk", "a\n|d")]
    [InlineData("a\n|b\nc\nd", "dG", "|a")]
    [InlineData("a\nb\n|c\nd", "dgg", "|d")]
    [InlineData("a\nb\n|c\nd", "d2G", "a\n|d")]
    [InlineData("a\n  |b\nc", "dd", "a\n|c")]
    [InlineData("a\n|b\n  c", "dd", "a\n  |c")]               // the cursor lands on the first non-blank
    public void DeleteLines(string before, string keys, string after) => Check(before, keys, after);

    [Theory]
    [InlineData("foo |bar baz", "x", "foo |ar baz")]
    [InlineData("foo |bar baz", "3x", "foo | baz")]
    [InlineData("foo ba|r", "x", "foo b|a")]
    [InlineData("foo ba|r", "9x", "foo b|a")]
    [InlineData("|", "x", "|")]
    [InlineData("foo b|ar", "X", "foo |ar")]
    [InlineData("|foo", "X", "|foo")]
    [InlineData("a|bc", "<Del>", "a|c")]
    public void XAndBigX(string before, string keys, string after) => Check(before, keys, after);

    [Theory]
    [InlineData("|foo bar", "cwxy<Esc>", "x|y bar")]
    [InlineData("|foo bar", "c2wxy<Esc>", "x|y")]
    [InlineData("foo| bar", "cwxy<Esc>", "foox|ybar")]        // on white space cw acts as dw
    [InlineData("fo|o bar", "cwxy<Esc>", "fox|y bar")]
    [InlineData("foo |bar", "ccnew<Esc>", "ne|w")]
    [InlineData("a\n|b\nc", "ccnew<Esc>", "a\nne|w\nc")]
    [InlineData("a\n|b\nc\nd", "2ccx<Esc>", "a\n|x\nd")]
    [InlineData("foo b|ar baz", "C!<Esc>", "foo b|!")]
    [InlineData("|foo", "sx<Esc>", "|xoo")]
    [InlineData("f|oo", "2sx<Esc>", "f|x")]
    [InlineData("|foo", "Sx<Esc>", "|x")]
    [InlineData("|", "sx<Esc>", "|x")]
    [InlineData("|foo bar", "cex<Esc>", "|x bar")]
    [InlineData("foo|.bar", "cbx<Esc>", "|x.bar")]
    public void Change(string before, string keys, string after) => Check(before, keys, after);

    [Fact]
    public void Change_LeavesYouInInsertModeUntilEsc()
    {
        var s = From("|foo bar").Run("cw");
        Assert.Equal(VimMode.Insert, s.Mode);
        Assert.Equal(" bar", s.Text.Lines[0]);
        Assert.Equal(ConsoleForge.Layout.CursorShape.Bar, s.CursorShape);
    }

    [Theory]
    [InlineData("|foo bar", "ywP", "foo| foo bar")]
    [InlineData("|foo bar", "yw$p", "foo barfoo| ")]
    [InlineData("|foo bar", "ywwp", "foo bfoo| ar")]
    [InlineData("|foo bar", "y$$p", "foo barfoo ba|r")]
    [InlineData("|foo bar", "yl3p", "fff|foo bar")]
    [InlineData("foo b|ar", "yb$p", "foo bar|b")]
    [InlineData("|abc", "dlp", "b|ac")]
    [InlineData("|abc", "xP", "|abc")]
    [InlineData("|a", "xp", "|a")]
    [InlineData("|abc", "p", "|abc")]                         // empty register
    public void PutCharwise(string before, string keys, string after) => Check(before, keys, after);

    [Theory]
    [InlineData("|a\nb", "yyp", "a\n|a\nb")]
    [InlineData("|a\nb", "yyP", "|a\na\nb")]
    [InlineData("a\n|b", "yyp", "a\nb\n|b")]
    [InlineData("|a\nb", "ddp", "b\n|a")]
    [InlineData("|a\nb", "yy3p", "a\n|a\na\na\nb")]
    [InlineData("|a\nb\nc", "2yyjp", "a\nb\n|a\nb\nc")]
    [InlineData("|a\nb\nc", "yjGp", "a\nb\nc\n|a\nb")]
    [InlineData("  |a\nb", "yyp", "  a\n  |a\nb")]
    [InlineData("|a\nb", "Yp", "a\n|a\nb")]
    [InlineData("a\n|b", "ddP", "|b\na")]
    public void PutLinewise(string before, string keys, string after) => Check(before, keys, after);

    [Fact]
    public void PutCharwise_MultiLineTextLeavesTheCursorAtItsStart()
    {
        var s = From("|ab\ncd").Run("vjy$p");
        Assert.Equal("ab|ab\nc\ncd", Show(s));
    }

    [Fact]
    public void Registers_DeleteReplacesTheUnnamedOneButNotTheYankRegister()
    {
        var s = From("|one\ntwo\nthree").Run("yyjdd");
        Assert.Equal(new VimRegister("two", true), s.Register);
        Assert.Equal(new VimRegister("one", true), s.YankRegister);
        Assert.Equal("one\nthree", s.Text.Text());

        Assert.Equal("one\nthree\n|one", Show(s.Run("\"0p")));
        Assert.Equal("one\nthree\n|two", Show(s.Run("p")));
        Assert.Equal("one\nthree\n|two", Show(s.Run("\"\"p")));
    }

    [Fact]
    public void Registers_CharwiseAndLinewiseAreKeptApart()
    {
        var chars = From("|foo bar").Run("yw");
        Assert.Equal(new VimRegister("foo ", false), chars.Register);
        var lines = From("|foo bar").Run("yy");
        Assert.Equal(new VimRegister("foo bar", true), lines.Register);
        Assert.Equal("foo bar\n", lines.Register.ClipboardText);
        Assert.Equal("foo ", chars.Register.ClipboardText);
    }

    [Fact]
    public void BadRegisterPrefix_Cancels()
    {
        var s = From("|ab").Run("\"z");
        Assert.Equal("", s.PendingKeys);
        Assert.Equal("|ab", Show(s));
    }

    [Theory]
    [InlineData("|a\nb", "J", "a| b")]
    [InlineData("|a\n   b", "J", "a| b")]
    [InlineData("|a \nb", "J", "a |b")]
    [InlineData("|a\n\nb", "J", "|a\nb")]
    [InlineData("|\nb", "J", "|b")]
    [InlineData("|a\n)b", "J", "a|)b")]
    [InlineData("|a\nb\nc\nd", "3J", "a b| c\nd")]
    [InlineData("a\n|b", "J", "a\n|b")]                        // the last line: nothing to join
    public void Join(string before, string keys, string after) => Check(before, keys, after);

    [Theory]
    [InlineData("|a\nb", ">>", "    |a\nb")]
    [InlineData("|a\nb\nc", "2>>", "    |a\n    b\nc")]
    [InlineData("|a\nb\nc", ">j", "    |a\n    b\nc")]
    [InlineData("|a\nb\nc", ">G", "    |a\n    b\n    c")]
    [InlineData("a\n|b", ">>", "a\n    |b")]
    [InlineData("|a\n\nb", ">2j", "    |a\n\n    b")]    // blank lines stay blank
    [InlineData("    |a", "<<", "|a")]
    [InlineData("  |a", "<<", "|a")]
    [InlineData("      |a", "<<", "  |a")]
    [InlineData("\t|a", "<<", "|a")]
    [InlineData("|a", "<<", "|a")]
    [InlineData("        |a\n    b", "<j", "    |a\nb")]
    public void Indent(string before, string keys, string after) => Check(before, keys, after);

    [Fact]
    public void Indent_UsesTheConfiguredUnit()
    {
        var s = From("|a") with { IndentUnit = "\t" };
        Assert.Equal("\t|a", Show(s.Run(">>")));
        Assert.Equal("|a", Show(s.Run(">><<")));
        var two = From("|a") with { IndentUnit = "  " };
        Assert.Equal("  |a", Show(two.Run(">>")));
    }

    [Theory]
    [InlineData("|abc", "rx", "|xbc")]
    [InlineData("a|bc", "3rx", "a|bc")]                       // fewer than three left: nothing
    [InlineData("|abc", "3rx", "xx|x")]
    [InlineData("|abc", "2rx", "x|xc")]
    [InlineData("|abc", "r<Esc>", "|abc")]
    [InlineData("|", "rx", "|")]
    public void Replace(string before, string keys, string after) => Check(before, keys, after);

    // ── Changing text that is followed by a combining mark ────────────────────

    // Without the text changed, "\u0301" joins the "a" before it, and the place that text had is
    // no longer one the cursor may stand on. What replaces it goes there all the same.

    [Theory]
    [InlineData("a|\t\u0301b", "sx<Esc>", "a|x\u0301b")]
    [InlineData("a|\t\u0301b", "clx<Esc>", "a|x\u0301b")]
    [InlineData("a|\t\u0301b", "vcx<Esc>", "a|x\u0301b")]
    [InlineData("a|\t\u0301b", "vsxy<Esc>", "ax\u0301|yb")]
    [InlineData("a|\t\u0301b", "s<CR>x<Esc>", "a\n|x\u0301b")]
    [InlineData("a|\t\u0301b", "s<Tab><Esc>", "a  | \u0301b")]
    [InlineData("a|\t\u0301b", "s<Esc>", "|a\u0301b")]
    [InlineData("a|\t\u0301b", "s<BS><Esc>", "|a\u0301b")]
    [InlineData("a|\t\t\u0301b", "2sx<Esc>", "a|x\u0301b")]
    [InlineData("a|mid\n\t\u0301b", "vj0cx<Esc>", "a|x\u0301b")]
    [InlineData("a|\t\u0301b", "rx", "a|x\u0301b")]
    [InlineData("a|\t\t\u0301b", "2rx", "ax|x\u0301b")]
    [InlineData("xy a|\t\u0301b", "0y2lfavlp", "xy x|y\u0301b")]
    [InlineData("xy a|\t\u0301b", "0y2lfalvp", "xy ax|y\u0301b")]
    [InlineData("xy a|\t\u0301b", "0y2lfalvP", "xy ax|y\u0301b")]
    [InlineData("xy a|\t\u0301b", "0y2lfalv2p", "xy axyx|y\u0301b")]
    public void Replacing_BeforeACombiningMark_GoesWhereTheTextWas(string before, string keys, string after)
    {
        var start = VimKit.From(before) with { IndentUnit = "    " };
        var s = start.Run(keys);

        Assert.Equal(after, VimKit.Show(s));
        Assert.Equal(start.Text.Lines, s.Run("u").Text.Lines);
        Assert.Equal(s.Text.Lines, s.Run("u<C-r>").Text.Lines);
    }

    [Fact]
    public void PastingWhileChanging_BeforeACombiningMark_GoesWhereTheTextWas()
    {
        var s = VimKit.From("a|\t\u0301b").Run("s").Paste("xyz");
        Assert.Equal("axyz\u0301|b", VimKit.Show(s));
        Assert.Equal("a\t\u0301b", s.Run("<Esc>u").Text.Text());
    }

    [Fact]
    public void RepeatingAChange_BeforeACombiningMark_GoesWhereTheTextWas()
        => VimKit.Check("a|\t\u0301b\t\u0301c", "sx<Esc>fbl.", "ax\u0301b|x\u0301c");

    [Fact]
    public void Change_BeforeACombiningMark_AtMaxLines_EnterOnlyDeletes()
    {
        var s = VimKit.From("a|\t\u0301b");
        s = (s with { Text = s.Text with { MaxLines = 1 } }).Run("s<CR>");
        Assert.Equal("a\u0301b", s.Text.Text());
    }
}
