using ConsoleForge.Terminal;

namespace ConsoleForge.Testing;

public sealed class VirtualTerminalTests
{
    // A string sequence (OSC, DCS, APC) runs to its terminator, BEL or ST. Stopping at
    // the first byte >= '@' instead ends an OSC at ']' and prints its body into the grid.
    [Theory]
    [InlineData("\u001b]0;window title\u0007")]
    [InlineData("\u001b]2;window title\u001b\\")]
    [InlineData("\u001b_Ga=d,d=A;\u001b\\")]
    [InlineData("\u001bP+q544e\u001b\\")]
    public void String_sequences_print_nothing(string sequence)
    {
        var terminal = new VirtualTerminal(20, 2);

        terminal.Write(sequence + "ok");

        Assert.Equal("ok".PadRight(20), terminal.Lines[0]);
    }

    [Fact]
    public void Dispose_restores_the_modes_still_on()
    {
        var terminal = new VirtualTerminal(10, 2);
        terminal.EnterRawMode();
        terminal.EnterAlternateScreen();

        terminal.Dispose();

        Assert.True(terminal.ExitedCleanly);
        Assert.False(terminal.InRawMode);
        Assert.Equal(ScreenBuffer.Primary, terminal.Snapshot().ActiveScreen);
    }

    [Fact]
    public void A_wide_character_takes_two_cells_and_advances_the_cursor_two()
    {
        var terminal = new VirtualTerminal(10, 2);

        terminal.Write("界x");

        var snap = terminal.Snapshot();
        Assert.Equal(new SnapshotCell("界", 2, CellStyle.Default), snap[0, 0]);
        Assert.True(snap[0, 1].IsSpacer);
        Assert.Equal("x", snap[0, 2].Grapheme);
        Assert.Equal((0, 3), snap.Cursor);
        Assert.Equal("界x".PadRight(9), terminal.Lines[0]);
    }

    [Fact]
    public void Vs16_widens_a_narrow_character_as_TextUtils_measures_it()
    {
        var terminal = new VirtualTerminal(10, 2);

        terminal.Write("\u2764\uFE0Fx");

        var snap = terminal.Snapshot();
        Assert.Equal(new SnapshotCell("\u2764\uFE0F", 2, CellStyle.Default), snap[0, 0]);
        Assert.True(snap[0, 1].IsSpacer);
        Assert.Equal("x", snap[0, 2].Grapheme);
        Assert.Equal((0, 3), snap.Cursor);
    }

    [Fact]
    public void Overwriting_half_a_wide_character_blanks_the_other_half()
    {
        var terminal = new VirtualTerminal(10, 2);

        terminal.Write("界\u001b[1;2Hy");

        var snap = terminal.Snapshot();
        Assert.Equal(SnapshotCell.Blank, snap[0, 0]);
        Assert.Equal(new SnapshotCell("y", 1, CellStyle.Default), snap[0, 1]);
    }

    [Fact]
    public void Sgr_sets_the_style_of_printed_cells_and_0_resets_it()
    {
        var terminal = new VirtualTerminal(10, 2);

        terminal.Write("\u001b[1;3;4;31;48;2;1;2;3mA\u001b[0mB\u001b[38;5;200;9mC");

        var snap = terminal.Snapshot();
        Assert.Equal(new CellStyle(
            CellColor.FromPalette(1), CellColor.FromRgb(1, 2, 3), CellColor.Default,
            CellAttributes.Bold | CellAttributes.Italic, UnderlineStyle.Single), snap[0, 0].Style);
        Assert.Equal(CellStyle.Default, snap[0, 1].Style);
        Assert.Equal(CellStyle.Default with { Foreground = CellColor.FromPalette(200), Attributes = CellAttributes.Strikethrough },
            snap[0, 2].Style);
    }

    [Fact]
    public void A_sequence_split_across_writes_still_applies()
    {
        var terminal = new VirtualTerminal(10, 2);

        terminal.Write("\u001b[3");
        terminal.Write("1mX\u001b]2;ti");
        terminal.Write("tle\u0007");

        var snap = terminal.Snapshot();
        Assert.Equal(CellColor.FromPalette(1), snap[0, 0].Style.Foreground);
        Assert.Equal("title", snap.Title);
        Assert.Equal("X".PadRight(10), terminal.Lines[0]);
    }

    [Fact]
    public void Erasing_keeps_the_current_background()
    {
        var terminal = new VirtualTerminal(4, 2);

        terminal.Write("ab\u001b[1;44m\u001b[2K");

        var snap = terminal.Snapshot();
        Assert.All(Enumerable.Range(0, 4), c =>
            Assert.Equal(new SnapshotCell(" ", 1, CellStyle.Default with { Background = CellColor.FromPalette(4) }), snap[0, c]));
    }

    [Fact]
    public void Printing_past_the_last_column_wraps_and_scrolls()
    {
        var terminal = new VirtualTerminal(4, 2);

        terminal.Write("abcd");
        Assert.Equal((0, 3), terminal.Snapshot().Cursor); // pending wrap: the cursor stays on the last column

        terminal.Write("efghi");

        Assert.Equal(["efgh", "i   "], terminal.Lines);
    }

    [Fact]
    public void The_alternate_screen_starts_blank_and_leaving_it_restores_the_primary_screen()
    {
        var terminal = new VirtualTerminal(10, 2);
        terminal.Write("primary");

        terminal.EnterAlternateScreen();
        Assert.Equal(ScreenBuffer.Alternate, terminal.Snapshot().ActiveScreen);
        Assert.Equal(new string(' ', 10), terminal.Lines[0]);
        terminal.Write("\u001b[Halt");

        terminal.ExitAlternateScreen();

        var snap = terminal.Snapshot();
        Assert.Equal(ScreenBuffer.Primary, snap.ActiveScreen);
        Assert.Equal("primary   ", terminal.Lines[0]);
        Assert.Equal((0, 7), snap.Cursor);
    }

    [Fact]
    public void Terminal_calls_set_the_modes_and_title_AnsiTerminal_would_write()
    {
        var terminal = new VirtualTerminal(10, 2);

        terminal.SetTitle("ConsoleForge");
        terminal.SetCursorVisible(false);
        terminal.EnableMouse(MouseMode.AllMotion);
        terminal.EnableBracketedPaste();
        terminal.Write("\u001b[5 q");

        var snap = terminal.Snapshot();
        Assert.Equal("ConsoleForge", snap.Title);
        Assert.False(snap.CursorVisible);
        Assert.Equal(CursorShape.Bar, snap.CursorShape);
        Assert.True(snap.Modes[1003]);
        Assert.True(snap.Modes[1006]);
        Assert.False(snap.Modes[1000]);
        Assert.True(snap.Modes[2004]);

        terminal.Dispose();

        snap = terminal.Snapshot();
        Assert.True(snap.CursorVisible);
        Assert.False(snap.Modes[1003]);
        Assert.False(snap.Modes[2004]);
    }
}
