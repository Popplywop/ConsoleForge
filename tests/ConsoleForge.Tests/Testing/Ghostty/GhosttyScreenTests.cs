using System.Text;

namespace ConsoleForge.Testing.Ghostty;

/// <summary>
/// Proves the libghostty-vt bindings with raw bytes, before any ConsoleForge code is
/// involved, so a failure here is a binding problem and not a framework one.
/// </summary>
public sealed class GhosttyScreenTests
{
    [GhosttyFact]
    public void Text_written_reads_back_through_the_plain_formatter()
    {
        using var screen = new GhosttyScreen(20, 5);

        screen.Write("hello\r\nworld");

        Assert.Equal("hello\nworld", screen.PlainText());
    }

    [GhosttyFact]
    public void Cursor_follows_text_and_absolute_positioning()
    {
        using var screen = new GhosttyScreen(20, 5);

        screen.Write("ab\r\ncd");
        Assert.Equal((1, 2), screen.Cursor);

        screen.Write("\u001b[4;10H");
        Assert.Equal((3, 9), screen.Cursor);
    }

    [GhosttyFact]
    public void Alternate_screen_round_trip_leaves_the_primary_screen_clean()
    {
        using var screen = new GhosttyScreen(20, 5);
        screen.Write("primary");

        screen.Write("\u001b[?1049h");
        screen.Write("\u001b[Halt text");
        Assert.Equal(GhosttyTerminalScreen.Alternate, screen.ActiveScreen);
        Assert.True(screen.GetMode(1049));
        Assert.Equal("alt text", screen.PlainText());

        screen.Write("\u001b[?1049l");
        Assert.Equal(GhosttyTerminalScreen.Primary, screen.ActiveScreen);
        Assert.False(screen.GetMode(1049));
        Assert.Equal("primary", screen.PlainText());
    }

    [GhosttyFact]
    public void Osc_2_sets_the_title()
    {
        using var screen = new GhosttyScreen(20, 5);
        Assert.Equal("", screen.Title);

        screen.Write("\u001b]2;ConsoleForge ✓\a");

        Assert.Equal("ConsoleForge ✓", screen.Title);
    }

    [GhosttyFact]
    public void Wide_characters_advance_the_cursor_two_columns()
    {
        using var screen = new GhosttyScreen(20, 5);

        screen.Write("界x");

        Assert.Equal((0, 3), screen.Cursor);
        Assert.Equal("界x", screen.PlainText());
    }

    [GhosttyFact]
    public void Modes_read_back_for_dec_private_and_ansi_numbering()
    {
        using var screen = new GhosttyScreen(20, 5);
        Assert.True(screen.CursorVisible);
        Assert.False(screen.GetMode(2004));
        Assert.False(screen.GetMode(4, ansi: true));

        // ?25l hides the cursor; ?2004h is bracketed paste; plain 4h is ANSI insert mode,
        // distinct from DEC private mode 4 (slow scroll).
        screen.Write("\u001b[?25l\u001b[?2004h\u001b[4h");

        Assert.False(screen.CursorVisible);
        Assert.False(screen.GetMode(25));
        Assert.True(screen.GetMode(2004));
        Assert.True(screen.GetMode(4, ansi: true));
        Assert.False(screen.GetMode(4));
    }

    [GhosttyFact]
    public void Resize_changes_the_grid()
    {
        using var screen = new GhosttyScreen(20, 5);

        screen.Resize(40, 10);

        Assert.Equal(40, screen.Columns);
        Assert.Equal(10, screen.Rows);
    }

    [GhosttyFact]
    public void Replies_are_complete_when_write_returns()
    {
        using var screen = new GhosttyScreen(20, 5);
        screen.Write("\u001b[3;5H");

        // Cursor position report: answered inside ghostty_terminal_vt_write.
        screen.Write("\u001b[6n");

        Assert.Equal("\u001b[3;5R", Encoding.ASCII.GetString(screen.TakeReplies()));
        Assert.Empty(screen.TakeReplies());
    }

    [GhosttyFact]
    public void Kitty_graphics_acknowledgements_arrive_as_replies()
    {
        using var screen = new GhosttyScreen(20, 5);

        // Transmit a 1x2 RGB image (6 bytes, base64 "////////") with id 1.
        screen.Write("\u001b_Ga=t,t=d,f=24,i=1,s=1,v=2;////////\u001b\\");
        Assert.Equal("\u001b_Gi=1;OK\u001b\\", Encoding.ASCII.GetString(screen.TakeReplies()));

        // Placing an image that was never sent is an error the terminal reports.
        screen.Write("\u001b_Ga=p,i=99\u001b\\");
        Assert.Contains("ENOENT", Encoding.ASCII.GetString(screen.TakeReplies()));
    }
}
