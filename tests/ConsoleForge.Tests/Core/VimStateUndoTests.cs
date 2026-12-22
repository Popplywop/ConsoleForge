using ConsoleForge.Core;
using static ConsoleForge.Tests.Core.VimKit;

namespace ConsoleForge.Tests.Core;

/// <summary>One Normal-mode command is one undo step, and so is one stay in insert mode.</summary>
public class VimStateUndoTests
{
    [Fact]
    public void EachNormalCommand_IsOneStep()
    {
        var s = From("|one two three").Run("dwdw");
        Assert.Equal("three", s.Text.Text());
        Assert.Equal(2, s.Text.UndoDepth);

        s = s.Run("u");
        Assert.Equal("two three", s.Text.Text());
        s = s.Run("u");
        Assert.Equal("one two three", s.Text.Text());
        Assert.Equal("|one two three", Show(s));
        Assert.Equal("Already at oldest change", s.Run("u").Message);
    }

    [Theory]
    [InlineData("|a\nb\nc\nd", "3J")]
    [InlineData("|a\nb\nc\nd", ">G")]
    [InlineData("|a\nb\nc\nd", "yy3p")]
    [InlineData("|a\nb\nc\nd", "VGd")]
    [InlineData("|a\nb\nc\nd", "VG>")]
    [InlineData("|a\nb\nc\nd", "VGJ")]
    [InlineData("|abcdef", "3rx")]
    [InlineData("|foo bar", "yw3P")]
    [InlineData("|foo bar", "dw")]
    [InlineData("|foo bar", "d$")]
    [InlineData("|a\nb\nc\nd", "d2j")]
    [InlineData("|a\nb\nc\nd", "dG")]
    [InlineData("|a\nb\nc\nd", "ddp")]
    public void ACommandWithManyEdits_UndoesInOneStep(string before, string keys)
    {
        var start = From(before);
        // ddp is two commands; every other row is one.
        int commands = keys == "ddp" ? 2 : 1;
        var done = start.Run(keys);
        Assert.NotEqual(start.Text.Text(), done.Text.Text());
        Assert.Equal(commands, done.Text.UndoDepth);

        var undone = done;
        for (int i = 0; i < commands; i++) undone = undone.Run("u");
        Assert.Equal(start.Text.Text(), undone.Text.Text());
        if (!keys.StartsWith('V')) Assert.Equal(Show(start), Show(undone));

        var redone = undone;
        for (int i = 0; i < commands; i++) redone = redone.Run("<C-r>");
        Assert.Equal(done.Text.Text(), redone.Text.Text());
    }

    [Fact]
    public void AnInsertSession_IsOneStep_FromTheKeyThatOpenedItToEsc()
    {
        var s = From("|").Run("ihello<CR>world<Esc>");
        Assert.Equal("hello\nworld", s.Text.Text());
        Assert.Equal(1, s.Text.UndoDepth);
        Assert.Equal("", s.Run("u").Text.Text());
        Assert.Equal("hello\nworld", s.Run("u<C-r>").Text.Text());
    }

    [Fact]
    public void AChange_UndoesTheDeletionAndTheTypedTextTogether()
    {
        var s = From("|abc def").Run("cwxyz<Esc>");
        Assert.Equal("xyz def", s.Text.Text());
        Assert.Equal(1, s.Text.UndoDepth);
        Assert.Equal("|abc def", Show(s.Run("u")));
    }

    [Theory]
    [InlineData("|a\nb", "ox<Esc>")]
    [InlineData("|a\nb", "Ox<Esc>")]
    [InlineData("|a\nb", "Sx<Esc>")]
    [InlineData("|a\nb", "ccx<Esc>")]
    [InlineData("|a\nb", "Cxy<Esc>")]
    [InlineData("|a\nb", "Ax<BS>x<CR>y<Esc>")]
    [InlineData("|a\nb", "Vjcq<Esc>")]
    public void InsertSessionsOpenedByOtherCommands_AreOneStepToo(string before, string keys)
    {
        var start = From(before);
        var done = start.Run(keys);
        Assert.Equal(1, done.Text.UndoDepth);
        Assert.Equal(start.Text.Text(), done.Run("u").Text.Text());
    }

    [Fact]
    public void TwoInsertSessions_AreTwoSteps()
    {
        var s = From("|").Run("ia<Esc>ib<Esc>");
        Assert.Equal(2, s.Text.UndoDepth);
        Assert.Equal("a", s.Run("u").Text.Text().Trim());
    }

    [Fact]
    public void AnInsertSession_DoesNotJoinThePreviousOne()
    {
        var s = From("|").Run("aab<Esc>ac<Esc>");
        Assert.Equal(2, s.Text.UndoDepth);
        Assert.Equal("ab", s.Run("u").Text.Text());
    }

    [Fact]
    public void MotionsAndYanks_AreNotSteps()
    {
        var s = From("|a b c\nd e f").Run("wwjbyyyw0$Gggfe;vly<Esc>/b<CR>n");
        Assert.Equal(0, s.Text.UndoDepth);
        Assert.False(s.Text.CanUndo);
    }

    [Fact]
    public void Count_UndoesAndRedoesThatManySteps()
    {
        var s = From("|one two three four").Run("dwdwdw");
        Assert.Equal("four", s.Text.Text());
        Assert.Equal("two three four", s.Run("2u").Text.Text());
        Assert.Equal("three four", s.Run("3u2<C-r>").Text.Text());
        Assert.Equal("one two three four", s.Run("9u").Text.Text());
        Assert.Equal("four", s.Run("9u9<C-r>").Text.Text());
    }

    [Fact]
    public void NewEdit_DiscardsWhatCouldHaveBeenRedone()
    {
        var s = From("|ab").Run("xu").Run("x");
        Assert.False(s.Text.CanRedo);
        Assert.Equal("Already at newest change", s.Run("<C-r>").Message);
    }

    [Fact]
    public void Undo_PutsTheCursorOnACharacter()
    {
        // A step's cursor can sit past the last character (where insert left it); Normal mode must not.
        var s = From("ab|").Run("ax<Esc>u");
        Assert.Equal("a|b", Show(s));
    }

    [Fact]
    public void EarlierHistory_SurvivesAGroupedCommand()
    {
        var s = From("|a b c d").Run("x").Run("wdw").Run("3x");
        Assert.Equal(3, s.Text.UndoDepth);
        Assert.Equal(" b c d", s.Run("uu").Text.Text());
        Assert.Equal("a b c d", s.Run("uuu").Text.Text());
    }

    [Fact]
    public void WhenHistoryIsOff_CommandsStillWork()
    {
        var s = new VimState(new TextAreaState(["abc def"]) { MaxUndo = 0 }).Run("dwu");
        Assert.Equal("def", s.Text.Text());
        Assert.Equal("Already at oldest change", s.Message);
    }

    [Fact]
    public void AGroupLongerThanTheHistoryLimit_IsStillOneStep()
    {
        var text = new TextAreaState(Enumerable.Range(0, 20).Select(i => $"line{i}").ToArray()) { MaxUndo = 3 };
        var s = new VimState(text).Run("VG>");
        Assert.Equal(1, s.Text.UndoDepth);
        Assert.StartsWith("    ", s.Text.Lines[19]);
        Assert.Equal(text.Text(), s.Run("u").Text.Text());
    }

    [Fact]
    public void UndoOfAVisualCommand_PutsTheCursorAtTheStartOfTheSelection()
    {
        var s = From("|a\nb\nc\nd").Run("VGd");
        Assert.Equal("", s.Text.Text());
        Assert.Equal("|a\nb\nc\nd", Show(s.Run("u")));

        var back = From("a\nb\n|c").Run("Vkkd");
        Assert.Equal("|a\nb\nc", Show(back.Run("u")));
    }
}
