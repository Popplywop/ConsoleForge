using ConsoleForge.Core;
using ConsoleForge.Layout;
using static ConsoleForge.Tests.Core.VimKit;

namespace ConsoleForge.Tests.Core;

public class VimStateModeTests
{
    // ── Insert ────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("|abc", "ihi<Esc>", "h|iabc")]
    [InlineData("|abc", "ax<Esc>", "a|xbc")]
    [InlineData("abc|", "ax<Esc>", "abc|x")]
    [InlineData("|abc", "Ad<Esc>", "abc|d")]
    [InlineData("  a|bc", "Ix<Esc>", "  |xabc")]
    [InlineData("a|bc", "I<Esc>", "|abc")]
    [InlineData("|a\nb", "ox<Esc>", "a\n|x\nb")]
    [InlineData("a\n|b", "Ox<Esc>", "a\n|x\nb")]
    [InlineData("|a", "Ox<Esc>", "|x\na")]
    [InlineData("a|", "ox<Esc>", "a\n|x")]
    [InlineData("|ab", "a<CR>x<Esc>", "a\n|xb")]
    [InlineData("|abc", "i<Right>x<Esc>", "a|xbc")]
    [InlineData("|abc", "A<BS><Esc>", "a|b")]
    [InlineData("|abc", "i<Esc>", "|abc")]
    [InlineData("|", "ix<Esc>", "|x")]
    [InlineData("|", "i<Esc>", "|")]
    public void InsertSessions(string before, string keys, string after) => Check(before, keys, after);

    [Fact]
    public void Insert_PassesKeysToTheTextArea()
    {
        var s = From("|abc").Run("A");
        Assert.Equal(VimMode.Insert, s.Mode);
        s = s.Run("de<Left><Left>X");
        Assert.Equal("abcXde", s.Text.Lines[0]);
    }

    [Fact]
    public void Insert_IgnoresUndoKeysSoTheSessionStaysOneStep()
    {
        var s = From("|abc").Run("ixy<C-z>z<Esc>");
        Assert.Equal("xyzabc", s.Text.Lines[0]);
        Assert.Equal(1, s.Text.UndoDepth);
    }

    [Fact]
    public void Paste_GoesIntoInsertMode_AndIsIgnoredInNormal()
    {
        var s = From("|abc").Run("a").Paste("X\nY");
        Assert.Equal("aX\nYbc", s.Text.Text());
        var n = From("|abc");
        Assert.Same(n, n.Paste("zzz"));
    }

    // ── Visual ────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("|foo bar", "vwd", "|ar")]
    [InlineData("foo |bar", "vhd", "foo|ar")]
    [InlineData("|foo bar", "ved", "| bar")]
    [InlineData("|foo bar", "vlcX<Esc>", "|Xo bar")]
    [InlineData("|a\nb\nc", "Vjd", "|c")]
    [InlineData("a\n|b\nc", "Vd", "a\n|c")]
    [InlineData("|ab\ncd", "vjd", "|d")]
    [InlineData("|foo bar", "vlod", "|o bar")]
    [InlineData("|foo", "vl<Esc>", "f|oo")]
    [InlineData("|foo bar", "vx", "|oo bar")]
    [InlineData("|foo\nbar", "vD", "|bar")]
    [InlineData("|a\nb\nc", "Vj>", "    |a\n    b\nc")]
    [InlineData("    |a\n    b\nc", "Vj<", "|a\nb\nc")]
    [InlineData("|a\nb\nc", "VjjJ", "a b| c")]
    [InlineData("|a\nb\nc", "VjC1<Esc>", "|1\nc")]
    [InlineData("|ab", "vlld", "|")]
    [InlineData("a|b\n\ncd", "vjjd", "|a")]
    public void VisualOperators(string before, string keys, string after) => Check(before, keys, after);

    [Fact]
    public void Visual_YankTakesTheSelectionIncludingTheCursorCharacter()
    {
        var s = From("|foo bar").Run("vly");
        Assert.Equal(new VimRegister("fo"), s.Register);
        Assert.Equal(new VimRegister("fo"), s.YankRegister);
        Assert.Equal(VimMode.Normal, s.Mode);
        Assert.Null(s.VisualAnchor);
        Assert.Equal("|foo bar", Show(s));

        var back = From("foo |bar").Run("vhhy");
        Assert.Equal("o b", back.Register.Text);
        Assert.Equal("fo|o bar", Show(back));
    }

    [Fact]
    public void Visual_LineYankIsLinewise()
    {
        var s = From("|a\nb\nc").Run("Vjy");
        Assert.Equal(new VimRegister("a\nb", true), s.Register);
        Assert.Equal("a\nb\nc\n|a\nb", Show(s.Run("Gp")));
    }

    [Fact]
    public void Visual_ModesToggleAndSwitch()
    {
        var s = From("|foo\nbar").Run("v");
        Assert.Equal(VimMode.Visual, s.Mode);
        Assert.Equal((0, 0), s.VisualAnchor);
        Assert.Equal(VimMode.VisualLine, s.Run("V").Mode);
        Assert.Equal(VimMode.Normal, s.Run("v").Mode);
        Assert.Equal(VimMode.Visual, s.Run("V").Run("v").Mode);
        Assert.Equal(VimMode.Normal, s.Run("V").Run("V").Mode);
        Assert.Equal("VISUAL", s.Label);
        Assert.Equal("VISUAL LINE", s.Run("V").Label);
        Assert.Equal(CursorShape.Block, s.CursorShape);
    }

    /// <summary>The text a <c>TextArea</c> built from DisplayText and HighlightEnd draws selected.</summary>
    internal static string Highlighted(VimState s)
    {
        var d = s.DisplayText;
        if (s.HighlightEnd is not { } end) return d.SelectedText;
        return new TextAreaState(d.Lines, end.Row, end.Col, selectionAnchor: d.SelectionAnchor).SelectedText;
    }

    [Fact]
    public void Visual_DisplayTextHighlightsBothEndsWithoutTheTerminalCursor()
    {
        Assert.Equal("fo", Highlighted(From("|foo bar").Run("vl")));
        Assert.Equal("f", Highlighted(From("|foo bar").Run("v")));
        Assert.Equal("foo b", Highlighted(From("|foo bar").Run("v4l")));
        Assert.Equal("ar", Highlighted(From("foo b|ar").Run("vl")));
        Assert.Equal(" ba", Highlighted(From("foo| bar").Run("vll")));

        var back = From("foo |bar").Run("vh");
        Assert.Equal(" b", Highlighted(back));
        Assert.Equal((0, 3), (back.DisplayText.CursorRow, back.DisplayText.CursorCol));

        var normal = From("|foo");
        Assert.Same(normal.Text, normal.DisplayText);
        Assert.Null(normal.HighlightEnd);
    }

    [Fact]
    public void Visual_DisplayTextNeverChangesTheRealCursor()
    {
        var s = From("|foo bar").Run("vll");
        Assert.Equal((0, 2), (s.Text.CursorRow, s.Text.CursorCol));
        Assert.False(s.Text.HasSelection);
    }

    [Fact]
    public void Visual_DisplayTextAcrossLinesTakesTheCursorCharacterToo()
    {
        Assert.Equal("oo\nbar", Highlighted(From("f|oo\nbar").Run("vjl")));
        Assert.Equal("oo\nba", Highlighted(From("f|oo\nbar").Run("vj")));
    }

    [Fact]
    public void VisualLine_DisplayTextSelectsWholeLines()
    {
        Assert.Equal("foo\nbar", Highlighted(From("f|oo\nbar\nbaz").Run("Vj")));
        Assert.Equal("foo", Highlighted(From("f|oo\nbar").Run("V")));
        Assert.Equal("foo\nbar", Highlighted(From("foo\nb|ar\nbaz").Run("Vk")));
    }

    [Fact]
    public void Visual_MotionsMoveTheCursorAndKeepTheAnchor()
    {
        var s = From("|ab\ncd\nef").Run("vjj");
        Assert.Equal((0, 0), s.VisualAnchor);
        Assert.Equal((2, 0), (s.Text.CursorRow, s.Text.CursorCol));
        Assert.False(s.Text.HasSelection);   // the selection is the state's, not the text area's
    }

    // ── Pending keys and counts ───────────────────────────────────────────────

    [Fact]
    public void PendingKeys_ShowTheCommandSoFar()
    {
        var s = From("|a b c d e f").Run("d");
        Assert.Equal("d", s.PendingKeys);
        s = s.Run("2");
        Assert.Equal("d2", s.PendingKeys);
        s = s.Run("w");
        Assert.Equal("", s.PendingKeys);

        Assert.Equal("\"", From("|a").Run("\"").PendingKeys);
        Assert.Equal("\"0", From("|a").Run("\"0").PendingKeys);
        Assert.Equal("12", From("|a").Run("12").PendingKeys);
        Assert.Equal("2d3", From("|a").Run("2d3").PendingKeys);
        Assert.Equal("g", From("|a").Run("g").PendingKeys);
        Assert.Equal("f", From("|a").Run("f").PendingKeys);
        Assert.Equal("dt", From("|a").Run("dt").PendingKeys);
        Assert.Equal("", From("|a").Run("d<Esc>").PendingKeys);
        Assert.Equal("", From("|a").Run("d2<Esc>").PendingKeys);
        Assert.Equal("", From("|a").Run("dz").PendingKeys);       // not a motion: cancelled
        Assert.Equal("", From("|a").Run("gz").PendingKeys);
    }

    [Theory]
    [InlineData("|0123456789ab", "10l", "0123456789|ab")]
    [InlineData("|a\nb\nc\nd\ne\nf\ng\nh\ni\nj\nk", "10j", "a\nb\nc\nd\ne\nf\ng\nh\ni\nj\n|k")]
    [InlineData("|abc", "0l", "a|bc")]   // a lone 0 is the motion
    public void Counts_AcceptMoreThanOneDigit(string before, string keys, string after) => Check(before, keys, after);

    [Fact]
    public void KeysThatMeanNothing_AreSwallowed()
    {
        var s = From("|abc");
        Assert.Equal("|abc", Show(s.Run("Z")));
        Assert.Equal("|abc", Show(s.Run("q")));
        Assert.Equal("|abc", Show(s.Run("<CR>")));
        Assert.Equal(VimMode.Normal, s.Run("Zq").Mode);
    }

    [Fact]
    public void Message_IsClearedByTheNextKey()
    {
        var s = From("|abc").Run("u");
        Assert.Equal("Already at oldest change", s.Message);
        Assert.Equal("", s.Run("l").Message);
    }

    // ── Ex commands ───────────────────────────────────────────────────────────

    [Fact]
    public void CommandLine_CollectsText_AndShowsThePrompt()
    {
        var s = From("|abc").Run(":wq");
        Assert.Equal(VimMode.CommandLine, s.Mode);
        Assert.Equal(':', s.Prompt);
        Assert.Equal("wq", s.CommandLine);
        Assert.Equal("COMMAND", s.Label);
        Assert.Equal(CursorShape.Default, s.CursorShape);

        s = s.Run("<Left>x");
        Assert.Equal("wxq", s.CommandLine);   // the line is a TextInputState: it edits like one
        Assert.Equal("q", s.Run("<BS><BS>").CommandLine);
    }

    [Theory]
    [InlineData(":w<CR>", VimExKind.Write, "w", "", false)]
    [InlineData(":w!<CR>", VimExKind.Write, "w", "", true)]
    [InlineData(":write out.txt<CR>", VimExKind.Write, "write", "out.txt", false)]
    [InlineData(":wq<CR>", VimExKind.WriteQuit, "wq", "", false)]
    [InlineData(":wq!<CR>", VimExKind.WriteQuit, "wq", "", true)]
    [InlineData(":x<CR>", VimExKind.WriteQuit, "x", "", false)]
    [InlineData(":q<CR>", VimExKind.Quit, "q", "", false)]
    [InlineData(":q!<CR>", VimExKind.Quit, "q", "", true)]
    [InlineData(":quit<CR>", VimExKind.Quit, "quit", "", false)]
    [InlineData(":set number<CR>", VimExKind.Unknown, "set", "number", false)]
    [InlineData(":foo<CR>", VimExKind.Unknown, "foo", "", false)]
    [InlineData(":  w  <CR>", VimExKind.Write, "w", "", false)]
    public void ExCommands_AreReportedToTheApp(string keys, VimExKind kind, string name, string args, bool force)
    {
        var (s, _, ex) = From("|abc").RunAll(keys);
        var c = Assert.Single(ex);
        Assert.Equal(kind, c.Kind);
        Assert.Equal(name, c.Name);
        Assert.Equal(args, c.Args);
        Assert.Equal(force, c.Force);
        Assert.Equal(VimMode.Normal, s.Mode);
        Assert.Equal("", s.CommandLine);
        Assert.Null(s.Prompt);
    }

    [Fact]
    public void UnknownExCommand_KeepsTheWholeLineForTheApp()
    {
        var (_, _, ex) = From("|abc").RunAll(":MyCmd  a b!<CR>");
        Assert.Equal("MyCmd  a b!", Assert.Single(ex).Text);
        Assert.Equal("MyCmd", ex[0].Name);
        Assert.Equal("a b!", ex[0].Args);
    }

    [Fact]
    public void ExCommand_OnlyComesBackFromTheKeyThatRunsIt()
    {
        var s = From("|abc");
        foreach (var key in Keys(":w"))
        {
            var r = s.HandleKey(key);
            Assert.Null(r.Ex);
            s = r.State;
        }
        Assert.NotNull(s.HandleKey(new KeyMsg(ConsoleKey.Enter, '\r')).Ex);
    }

    [Theory]
    [InlineData(":<CR>")]
    [InlineData(":<Esc>")]
    [InlineData(":w<Esc>")]
    [InlineData(":<BS>")]
    [InlineData(":2<CR>")]
    [InlineData(":$<CR>")]
    [InlineData(":99<CR>")]
    public void NoExCommandIsReported_ForBlankCancelledAndLineNumbers(string keys)
    {
        var (s, _, ex) = From("|a\nb\nc").RunAll(keys);
        Assert.Empty(ex);
        Assert.Equal(VimMode.Normal, s.Mode);
    }

    [Theory]
    [InlineData(":2<CR>", "a\n|b\nc")]
    [InlineData(":$<CR>", "a\nb\n|c")]
    [InlineData(":99<CR>", "a\nb\n|c")]
    [InlineData(":0<CR>", "|a\nb\nc")]
    public void LineNumberCommands_MoveTheCursor(string keys, string after) =>
        Assert.Equal(after, Show(From("|a\nb\nc").Run(keys)));

    [Fact]
    public void ExCommand_BackspaceOnAnEmptyLineCancels()
    {
        var s = From("|abc").Run(":a<BS>");
        Assert.Equal(VimMode.CommandLine, s.Mode);
        Assert.Equal(VimMode.Normal, s.Run("<BS>").Mode);
    }

    [Fact]
    public void ExCommand_FromVisualModeLeavesVisualMode()
    {
        var (s, _, ex) = From("|abc").RunAll("v:w<CR>");
        Assert.Equal(VimMode.Normal, s.Mode);
        Assert.Null(s.VisualAnchor);
        Assert.Equal(VimExKind.Write, Assert.Single(ex).Kind);
    }

    [Fact]
    public void ExParse_ReturnsNullForBlank()
    {
        Assert.Null(VimExCommand.Parse(""));
        Assert.Null(VimExCommand.Parse("   "));
    }

    // ── Clipboard ─────────────────────────────────────────────────────────────

    [Fact]
    public void Clipboard_IsOffByDefault()
    {
        var (_, cmds, _) = From("|foo bar").RunAll("ywdd");
        Assert.Empty(cmds);
    }

    [Fact]
    public void Clipboard_Sync_SendsYanksAndDeletes()
    {
        var s = From("|foo bar\nbaz") with { SyncClipboard = true };
        var (_, cmds, _) = s.RunAll("ywddx");
        Assert.Equal(["foo ", "foo bar\n", "b"], cmds.Select(ClipboardCmd.TextOf));
    }

    [Fact]
    public void Clipboard_SyncCoversVisualAndChange()
    {
        var s = From("|foo bar") with { SyncClipboard = true };
        var (_, cmds, _) = s.RunAll("vly<Esc>cwX<Esc>");
        Assert.Equal(["fo", "foo"], cmds.Select(ClipboardCmd.TextOf));
    }

    [Fact]
    public void Clipboard_NothingTaken_SendsNothing()
    {
        var s = From("|") with { SyncClipboard = true };
        var (_, cmds, _) = s.RunAll("xdwD");
        Assert.Empty(cmds);
    }

    // ── Cursor shape ──────────────────────────────────────────────────────────

    [Fact]
    public void CursorShape_FollowsTheMode()
    {
        var s = From("|abc");
        Assert.Equal(CursorShape.Block, s.CursorShape);
        Assert.Equal(CursorShape.Bar, s.Run("i").CursorShape);
        Assert.Equal(CursorShape.Block, s.Run("i<Esc>").CursorShape);
        Assert.Equal(CursorShape.Block, s.Run("v").CursorShape);
        Assert.Equal(CursorShape.Default, s.Run("/").CursorShape);
        Assert.Equal("NORMAL", s.Label);
        Assert.Equal("INSERT", s.Run("i").Label);
        Assert.Equal("SEARCH", s.Run("/").Label);
    }
}
