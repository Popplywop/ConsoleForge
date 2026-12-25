using ConsoleForge.Core;
using static ConsoleForge.Tests.Core.VimKit;

namespace ConsoleForge.Tests.Core;

/// <summary><see cref="VimState.AutoIndent"/>, <see cref="VimState.ExpandTab"/> and the Tab key in Insert mode.</summary>
public class VimStateInsertOptionsTests
{
    private static VimState Indenting(string marked) => From(marked) with { AutoIndent = true };

    [Theory]
    [InlineData("  foo|", "A<CR>x<Esc>", "  foo\n  |x")]
    [InlineData("  foo|", "ox<Esc>", "  foo\n  |x")]
    [InlineData("  |foo", "Ox<Esc>", "  |x\n  foo")]
    [InlineData("\tfoo|", "ox<Esc>", "\tfoo\n\t|x")]
    [InlineData("foo|", "ox<Esc>", "foo\n|x")]
    [InlineData("  foo|", "ibar<CR>x<Esc>", "  fobar\n  |xo")]
    public void NewLines_KeepTheIndentOfTheLineTheyCameFrom(string before, string keys, string after) =>
        Assert.Equal(after, Show(Indenting(before).Run(keys)));

    [Fact]
    public void Off_ByDefault_NewLinesStartAtColumnZero() =>
        Assert.Equal("  foo\n|x", Show(From("  foo|").Run("ox<Esc>")));

    [Fact]
    public void AnIndentOnAnEmptyLine_GoesWhenYouPressEsc()
    {
        var s = Indenting("  foo|").Run("o<Esc>");
        Assert.Equal("  foo\n|", Show(s));
    }

    [Fact]
    public void AnIndentOnAnEmptyLine_GoesWhenYouPressEnter()
    {
        var s = Indenting("  foo|").Run("o<CR>x<Esc>");
        Assert.Equal("  foo\n\n  |x", Show(s));
    }

    [Fact]
    public void AnIndentYouTypedOn_IsKept()
    {
        var s = Indenting("  foo|").Run("oa<BS><Esc>");
        Assert.Equal("  foo\n | ", Show(s));
    }

    [Fact]
    public void AutoIndentedO_IsOneUndoStep()
    {
        var s = Indenting("  foo|").Run("ox<Esc>u");
        Assert.Equal("  fo|o", Show(s));
    }

    [Fact]
    public void Tab_InsertsTheIndentUnit_ByDefault() =>
        Assert.Equal("    |x", Show(From("|x").Run("i<Tab>")));

    [Fact]
    public void Tab_InsertsTheConfiguredUnit()
    {
        var s = From("|") with { IndentUnit = "  " };
        Assert.Equal("  |", Show(s.Run("a<Tab>")));
        Assert.Equal("  ", s.Run("a<Tab><Esc>").Text.Text());
    }

    [Fact]
    public void Tab_WithExpandTabOff_InsertsATab()
    {
        var s = From("|") with { ExpandTab = false };
        Assert.Equal("\t", s.Run("a<Tab><Esc>").Text.Text());
    }

    [Fact]
    public void Tab_WithATabIndentUnit_InsertsATab()
    {
        var s = From("|") with { IndentUnit = "\t" };
        Assert.Equal("\t", s.Run("a<Tab><Esc>").Text.Text());
    }

    [Fact]
    public void Tab_IsOneUndoStepWithTheRestOfTheSession()
    {
        var s = From("|x").Run("i<Tab>a<Esc>u");
        Assert.Equal("x", s.Text.Text());
    }

    [Theory]
    [InlineData("|x", "i<Tab><BS>", "|x")]
    [InlineData("a|", "a<Tab><BS>", "a|")]
    [InlineData("|x", "i<Tab><Tab><BS>", "    |x")]
    [InlineData("      |x", "i<BS>", "    |x")]
    [InlineData("  |x", "i<BS>", "|x")]
    [InlineData("ab|", "a<Tab>", "ab  |")]
    [InlineData("a\n|b", "i<BS>", "a|b")]
    public void TabAndBackspace_MoveByTabStops(string before, string keys, string after) =>
        Assert.Equal(after, Show(From(before).Run(keys)));

    [Fact]
    public void Backspace_WithExpandTabOff_TakesOneCharacter() =>
        Assert.Equal("   |x", Show((From("    |x") with { ExpandTab = false }).Run("i<BS>")));

    [Fact]
    public void Backspace_OverAnIndent_IsRepeatedByDot() =>
        Assert.Equal("a\n|b", Show(From("    |a\n    b").Run("i<BS><Esc>jllll.")));

    [Fact]
    public void AutoIndent_EnterOverASelection_BeforeACombiningMark_SplitsWhereTheSelectionWas()
    {
        var s = new VimState(new TextAreaState(["  a\t\u0301b"], 0, 4, 0, (0, 3))) { Mode = VimMode.Insert, AutoIndent = true };
        Assert.Equal("  a\n  \u0301|b", VimKit.Show(s.Run("<CR>")));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EnterOverASelection_RefusedByMaxLines_ChangesNothing(bool autoIndent)
    {
        var text = new TextAreaState(["  one two", "three"], 0, 9, 2, (0, 6));
        var s = new VimState(text) { Mode = VimMode.Insert, AutoIndent = autoIndent }.Run("<CR>");
        Assert.Equal(text, s.Text);
        Assert.False(s.Text.CanUndo);
        Assert.Equal(VimMode.Insert, s.Mode);
    }

    [Fact]
    public void AutoIndent_EnterOverASelectionOfLines_StillSplits_WhenThatLeavesRoom()
    {
        var s = new VimState(new TextAreaState(["  one", "two"], 1, 1, 2, (0, 4))) { Mode = VimMode.Insert, AutoIndent = true };
        Assert.Equal("  on\n  |wo", VimKit.Show(s.Run("<CR>")));
    }

    [Fact]
    public void AutoIndent_RefusedEnterOnAFreshIndent_ChangesNothing_AndEscStillTakesTheIndentAway()
    {
        var s = new VimState(new TextAreaState(["  one"], 0, 5, 2)) { Mode = VimMode.Insert, AutoIndent = true }.Run("<CR>");
        var refused = s.Run("<CR>");
        Assert.Equal(s.Text, refused.Text);
        Assert.Equal(["  one", ""], refused.Run("<Esc>").Text.Lines);
    }

    [Fact]
    public void AutoIndent_RefusedEnterOverASelectionInAFreshIndent_ChangesNothing()
    {
        var s = new VimState(new TextAreaState(["  one"], 0, 5, 2)) { Mode = VimMode.Insert, AutoIndent = true }.Run("<CR>");
        s = s with { Text = s.Text.HandleKey(new KeyMsg(ConsoleKey.LeftArrow, null, Shift: true)) };
        Assert.Equal(s.Text, s.Run("<CR>").Text);
    }

    [Theory]
    [InlineData("o", 5)]
    [InlineData("O", 0)]
    public void OpenLine_RefusedByMaxLines_AddsNoIndentToTheLineThatIsThere(string key, int col)
    {
        var s = new VimState(new TextAreaState(["  one"], 0, 3, 1)) { AutoIndent = true }.Run(key);
        Assert.Equal(["  one"], s.Text.Lines);
        Assert.Equal(col, s.Text.CursorCol);
        Assert.Equal(VimMode.Insert, s.Mode);
        Assert.Equal(["  one"], s.Run("<Esc>").Text.Lines);
    }

    [Theory]
    [InlineData("3ox<Esc>", false, "  one\n|x")]
    [InlineData("3ox<Esc>", true, "  one\n  |x")]
    [InlineData("3Ox<Esc>", false, "|x\n  one")]
    [InlineData("3Ox<Esc>", true, "  |x\n  one")]
    public void CountedOpenLine_StopsWhenMaxLinesIsReached(string keys, bool autoIndent, string after)
    {
        var s = new VimState(new TextAreaState(["  one"], 0, 3, 2)) { AutoIndent = autoIndent };
        Assert.Equal(after, VimKit.Show(s.Run(keys)));
    }
}
