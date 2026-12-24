using System.Text.RegularExpressions;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Widgets;

namespace ConsoleForge.Tests.Performance;

/// <summary>
/// Tier 1 counts of what a frame sends. A row of cells in one style used to carry its
/// opening SGR and its reset once per cell; the frame now carries them once per run.
/// </summary>
public partial class EmittedBytesTests
{
    [GeneratedRegex(@"\x1b\[[0-9;]*m")]
    private static partial Regex Sgr();

    private static RenderContext Ctx(int w, int h, IWidget? root = null)
    {
        root ??= new TextBlock();
        var layout = LayoutEngine.Resolve(root, w, h);
        return new RenderContext(new Region(0, 0, w, h), Theme.Dark, ColorProfile.TrueColor, layout);
    }

    /// <summary>
    /// What a terminal would hold after reading <paramref name="frame"/>[..<paramref name="end"/>]:
    /// whether an SGR other than reset is active.
    /// </summary>
    private static bool StyleActiveAt(string frame, int end)
    {
        bool active = false;
        foreach (Match m in Sgr().Matches(frame[..end]))
            active = m.Value != "\x1b[0m" && m.Value != "\x1b[m";
        return active;
    }

    /// <summary>Each printed glyph with whether a style was active when it was drawn.</summary>
    private static List<(char Glyph, bool Styled)> Printed(string frame)
    {
        var result = new List<(char, bool)>();
        bool active = false;
        for (int i = 0; i < frame.Length; i++)
        {
            if (frame[i] == '\x1b' && i + 1 < frame.Length && frame[i + 1] == '[')
            {
                int j = i + 2;
                while (j < frame.Length && !char.IsLetter(frame[j])) j++;
                if (frame[j] == 'm')
                    active = frame[(i + 2)..j] is not ("0" or "");
                i = j;
                continue;
            }
            result.Add((frame[i], active));
        }
        return result;
    }

    private static readonly Style Red = Style.Default.Foreground(Color.Red);
    private static readonly Style Blue = Style.Default.Foreground(Color.Blue);

    [Fact]
    public void A_row_in_one_style_carries_one_opening_sequence_and_one_reset()
    {
        var ctx = Ctx(20, 1);
        ctx.Write(0, 0, new string('x', 20), Red);

        var frame = ctx.ToAnsiFrame();

        Assert.Equal(2, Sgr().Count(frame)); // open + reset
        Assert.Contains(new string('x', 20), frame);
    }

    [Fact]
    public void A_themed_full_frame_stays_under_its_ceiling()
    {
        var root = new Container(Axis.Vertical, [.. Enumerable.Range(0, 24)
            .Select(i => (IWidget)new TextBlock($"Item {i:D2}"))]);
        var ctx = Ctx(80, 24, root);
        root.Render(ctx);

        var frame = ctx.ToAnsiFrame();

        // Measured at 80x24 with Theme.Dark: 73,119 chars with an SGR pair per cell, 2,116 merged.
        Assert.True(frame.Length < 3_200, $"full frame was {frame.Length} chars");
    }

    [Fact]
    public void A_list_selection_move_stays_under_its_ceiling()
    {
        var items = Enumerable.Range(0, 20).Select(i => $"Item {i:D2}").ToList();
        var list  = new ConsoleForge.Widgets.List(items, 3);
        var ctx   = Ctx(40, 24, list);
        list.Render(ctx);
        ctx.ToAnsiFrame();

        var layout = ctx.Layout;
        var moved  = new ConsoleForge.Widgets.List(items, 4);
        ctx.Reset(ctx.Region, Theme.Dark, ColorProfile.TrueColor, layout);
        moved.Render(ctx);
        var frame = ctx.ToAnsiFrame();

        // Two rows change, 40x24, Theme.Dark. Measured: 3,132 chars with an SGR pair per cell, 168 merged.
        Assert.True(frame.Length < 250, $"selection move was {frame.Length} chars");
    }

    [Fact]
    public void An_unstyled_cell_is_drawn_with_no_style_active()
    {
        var ctx = Ctx(3, 1);
        ctx.Write(0, 0, "R", Red);
        ctx.Write(1, 0, "p", Style.Default);
        ctx.Write(2, 0, "R", Red);

        var printed = Printed(ctx.ToAnsiFrame());

        Assert.Contains(('R', true), printed);
        Assert.Contains(('p', false), printed);
        Assert.DoesNotContain(('p', true), printed);
    }

    [Fact]
    public void Different_styles_close_the_first_before_opening_the_next()
    {
        var ctx = Ctx(4, 1);
        ctx.Write(0, 0, "ab", Red);
        ctx.Write(2, 0, "cd", Blue);

        var frame = ctx.ToAnsiFrame();

        Assert.Matches(@"ab\x1b\[0m\x1b\[[0-9;]*mcd\x1b\[0m$", frame);
    }

    [Fact]
    public void Nothing_is_left_open_when_the_frame_ends()
    {
        var ctx = Ctx(10, 2);
        ctx.Write(0, 0, "hello", Red);
        ctx.Write(0, 1, "world", Blue);

        var frame = ctx.ToAnsiFrame();

        Assert.False(StyleActiveAt(frame, frame.Length));
    }

    [Fact]
    public void A_style_stays_open_across_a_cursor_move_between_changed_cells()
    {
        var ctx = Ctx(10, 1);
        ctx.Write(0, 0, new string('a', 10), Red);
        ctx.ToAnsiFrame();

        ctx.Reset(ctx.Region, Theme.Dark, ColorProfile.TrueColor, ctx.Layout);
        ctx.Write(0, 0, "bacadaeaaa", Red); // changes columns 0, 2, 4, 6 only
        var frame = ctx.ToAnsiFrame();

        Assert.Equal(2, Sgr().Count(frame));
        Assert.Equal(['b', 'c', 'd', 'e'],
            Printed(frame).Select(p => p.Glyph).Where(char.IsLetter).ToArray());
    }

    [Fact]
    public void A_style_is_closed_before_a_raw_escape_region()
    {
        var ctx = Ctx(20, 4);
        ctx.Write(0, 0, "styled", Red);
        ctx.WriteRawEscape(new Region(10, 1, 4, 2), new Payload("RAWDATA"));

        var frame = ctx.ToAnsiFrame();

        int at = frame.IndexOf("RAWDATA", StringComparison.Ordinal);
        Assert.True(at > 0);
        Assert.False(StyleActiveAt(frame, at));
    }

    [Fact]
    public void An_inline_frame_leaves_no_style_open()
    {
        var ctx = Ctx(10, 3);
        ctx.Write(0, 0, "aaa", Red);
        ctx.Write(0, 2, "bbb", Blue);
        int cursorRow = 0;

        var frame = ctx.ToRelativeAnsiFrame(ref cursorRow);

        Assert.False(StyleActiveAt(frame, frame.Length));
        Assert.Contains("aaa", frame);
        Assert.Contains("bbb", frame);
        Assert.Equal(2, cursorRow);
    }

    [Fact]
    public void A_wide_glyph_run_shares_one_opening_and_skips_its_spacers()
    {
        var ctx = Ctx(4, 1);
        ctx.Write(0, 0, "日本", Red);

        var frame = ctx.ToAnsiFrame();

        Assert.Equal(2, Sgr().Count(frame));
        Assert.Contains("日本", frame);
    }

    [Fact]
    public void Each_change_of_style_closes_the_old_one_and_an_unstyled_glyph_closes_the_last()
    {
        var ctx = new RenderContext(new Region(0, 0, 4, 1), Theme.Default, ColorProfile.TrueColor,
            LayoutEngine.Resolve(new TextBlock(), 4, 1));
        ctx.Write(0, 0, "AB", Red);
        ctx.Write(2, 0, "C", Style.Default.Bold());
        ctx.Write(3, 0, "D", Style.Default);

        Assert.Equal("\x1b[1;1H\x1b[31mAB\x1b[0m\x1b[1mC\x1b[0mD", ctx.ToAnsiFrame());
    }

    private sealed class Payload(string sequence) : IRawEscapePayload
    {
        public int ContentHash => 7;
        public IEnumerable<string> Encode(Region region, ColorProfile profile) { yield return sequence; }
        public string? Cleanup(Region region) => null;
    }
}
