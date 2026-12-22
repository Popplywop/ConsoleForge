using ConsoleForge.Core;
using static ConsoleForge.Tests.Core.VimKit;

namespace ConsoleForge.Tests.Core;

/// <summary>The <c>.</c> repeat, and what <see cref="VimState.LastChange"/> holds.</summary>
public class VimStateRepeatTests
{
    [Theory]
    // operator + motion, with counts
    [InlineData("|a b c d", "dw.", "|c d")]
    [InlineData("|a b c d", "dwjk.", "|c d")]
    [InlineData("|a b c d e", "dw2.", "|d e")]
    [InlineData("|a b c d e f g h", "dw3..", "|h")]
    [InlineData("|a b c d e", "2dw.", "|e")]
    [InlineData("|abcdefg", "x.", "|cdefg")]
    [InlineData("|abcdefg", "3x.", "|g")]
    [InlineData("a\nb\nc\nd", "dd.", "|c\nd")]
    [InlineData("a\nb\nc\nd\ne", "2dd.", "|e")]
    [InlineData("|a\nb", "yyp.", "a\na\n|a\nb")]
    [InlineData("|a\nb", "yyP.", "|a\na\na\nb")]
    [InlineData("|x", "yl3p.", "xxxxxx|x")]
    [InlineData("|a\nb\nc\nd", "J.", "a b| c\nd")]
    [InlineData("|abc", "rxl.", "x|xc")]
    [InlineData("|abc", "2rxl.", "xx|c")]
    [InlineData("|a", ">>.", "        |a")]
    [InlineData("a\nb\nc", ">j.", "        |a\n        b\nc")]
    // insert sessions repeat with what was typed
    [InlineData("|a", "ix<Esc>.", "|xxa")]
    [InlineData("|foo bar baz", "cwX<Esc>w.", "X |X baz")]
    [InlineData("|a", "ox<Esc>.", "a\nx\n|x")]
    [InlineData("|a", "Ox<Esc>.", "|x\nx\na")]
    [InlineData("|a\nb", "A;<Esc>j.", "a;\nb|;")]
    [InlineData("|z", "ia<CR>b<Esc>.", "a\na\n|bbz")]
    [InlineData("|foo\nbar", "ccX<Esc>j.", "X\n|X")]
    [InlineData("|foo bar", "sX<Esc>.", "|Xoo bar")]
    // the count on an insert is part of the change, and "." can replace it
    [InlineData("|a", "3ix<Esc>.", "xxxx|xxa")]
    [InlineData("|a", "3ix<Esc>2.", "xxx|xxa")]
    // text objects
    [InlineData("|(a) (b)", "ci(x<Esc>f(l.", "(x) (|x)")]
    [InlineData("|a b c d", "daw.", "|c d")]
    // visual selections repeat over the same amount of text
    [InlineData("|abcdef ghi", "vld.", "|ef ghi")]
    [InlineData("a\nb\nc\nd\ne", "Vjd.", "|e")]
    [InlineData("|abc\ndef\nghi", "vjd.", "|hi")]
    [InlineData("|ab\ncd\nef", "Vj>.", "        |ab\n        cd\nef")]
    [InlineData("|a b c d", "vec!<Esc>w.", "! |!")]
    public void RepeatsTheLastChange(string before, string keys, string after) => Check(before, keys, after);

    [Fact]
    public void Dot_AfterAYank_RepeatsTheChangeNotTheYank() => Check("|a b c d", "dwyy.", "|c d");

    [Fact]
    public void Dot_WithNothingToRepeat_DoesNothing()
    {
        var s = From("|abc").Run(".");
        Assert.Equal("|abc", Show(s));
        Assert.Null(s.LastChange);
    }

    [Fact]
    public void Dot_IsOneUndoStep()
    {
        var s = From("|a b c d").Run("dw.");
        Assert.Equal("c d", s.Text.Text());
        Assert.Equal("b c d", s.Run("u").Text.Text());
        Assert.Equal("a b c d", s.Run("uu").Text.Text());
    }

    [Fact]
    public void Dot_OfAnInsert_IsOneUndoStepIncludingTheTypedText()
    {
        var s = From("|foo bar").Run("cwX<Esc>w.");
        Assert.Equal("X X", s.Text.Text());
        Assert.Equal("X bar", s.Run("u").Text.Text());
    }

    [Fact]
    public void Dot_AfterUndo_RepeatsTheUndoneChange() =>
        Assert.Equal("b c", From("|a b c").Run("dwu.").Text.Text());

    [Fact]
    public void ACountOnDot_ReplacesTheOriginal_AndSticks()
    {
        var s = From("|a b c d e f g h i").Run("d2w");
        Assert.Equal(2, s.LastChange!.Count);
        s = s.Run("3.");
        Assert.Equal(3, s.LastChange!.Count);
        Assert.Equal("|i", Show(s.Run(".")));
    }

    [Fact]
    public void LastChange_IsPlainData_WithTheKeysAndWhatWasTyped()
    {
        var c = From("|foo bar").Run("2cwab<Esc>").LastChange!;
        Assert.Equal("cw", c.Keys);
        Assert.Equal(2, c.Count);
        Assert.True(c.HasCount);
        Assert.Equal(2, c.Typed.Count);
        Assert.Equal('a', c.Typed[0].Character);
        Assert.Null(c.Region);

        var v = From("|abcdef").Run("vld").LastChange!;
        Assert.Equal("d", v.Keys);
        Assert.Equal(new VimRegion(1, 2, false), v.Region);

        var lines = From("a\nb\nc").Run("Vjd").LastChange!;
        Assert.Equal(new VimRegion(2, 1, true), lines.Region);
    }

    [Fact]
    public void LastChange_CanBeCarriedToAnotherState()
    {
        var change = From("|foo bar").Run("dw").LastChange!;
        var other = From("|x y z") with { LastChange = change };
        Assert.Equal("|y z", Show(other.Run(".")));
    }

    [Fact]
    public void AnInsertStillOpen_HasNotReplacedTheLastChange()
    {
        var s = From("|a b c").Run("dwcwx");
        Assert.Equal("dw", s.LastChange!.Keys);
        Assert.Equal("cw", s.Run("<Esc>").LastChange!.Keys);
    }

    [Fact]
    public void ACommandThatChangedNothing_IsNotRemembered()
    {
        Assert.Null(From("|").Run("x").LastChange);
        Assert.Null(From("|abc").Run("p").LastChange);          // empty register
        Assert.Equal("p", From("|abc").Run("dwp").LastChange!.Keys);
    }

    [Fact]
    public void VisualDot_FromElsewhere_TakesTheSameSizeOfRegion()
    {
        var s = From("|abc def\nxyz xyz").Run("vlld").Run("j0.");
        Assert.Equal(" def\n xyz", s.Text.Text());
    }

    [Fact]
    public void RepeatingAVisualChange_NearTheEnd_TakesWhatThereIs()
    {
        var s = From("|abcdef\nxy").Run("vlld").Run("j.");
        Assert.Equal("def\n", s.Text.Text());
    }

    [Fact]
    public void ARepeatedPut_UsesTheRegisterAsItIsNow()
    {
        var s = From("|a\nb").Run("yyp").Run("jyyk.");
        Assert.Equal("a\na\nb\nb", s.Text.Text());
    }

    [Fact]
    public void ARegisterPrefix_IsKept()
    {
        // "0p after a delete has replaced the unnamed register; so does the repeat.
        var s = From("|foo bar").Run("yiwwdiw\"0p.");
        Assert.Equal("foo foofoo", s.Text.Text());
    }

    [Fact]
    public void Dot_RepeatsAnAutoIndentedOpen()
    {
        var s = From("  |a") with { AutoIndent = true };
        Assert.Equal("  a\n  x\n  x", s.Run("ox<Esc>.").Text.Text());
    }
}
