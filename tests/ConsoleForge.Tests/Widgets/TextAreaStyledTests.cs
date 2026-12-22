using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Testing;
using ConsoleForge.Widgets;

namespace ConsoleForge.Tests.Widgets;

/// <summary><see cref="TextArea.StyledLines"/>: lines drawn span by span, selection and cursor as for plain lines.</summary>
public class TextAreaStyledTests
{
    private static readonly Style Bold = Style.Default.Bold(true);

    private static ScreenSnapshot Draw(TextArea area, int width = 12, int height = 3)
    {
        var terminal = new VirtualTerminal(width, height);
        var renderer = new Renderer();
        renderer.Render(area, width, height, Theme.Dark, ColorProfile.TrueColor);
        renderer.Flush(terminal);
        return terminal.Snapshot();
    }

    private static string Text(ScreenSnapshot screen, int row, int width = 12) =>
        string.Concat(Enumerable.Range(0, width).Select(c => screen[row, c].Grapheme ?? " "));

    private static readonly TextArea Plain = new(["let x", "ab"]) { HasFocus = true };

    private static readonly TextArea Styled = Plain with
    {
        StyledLines = [StyledText.Of("let", new StyledSpan(" x", Bold)), StyledText.Of("ab")],
    };

    [Fact]
    public void Styled_lines_draw_where_plain_ones_do()
    {
        var plain = Draw(Plain);
        var styled = Draw(Styled);
        for (int r = 0; r < 3; r++) Assert.Equal(Text(plain, r), Text(styled, r));
    }

    [Fact]
    public void A_span_is_drawn_in_its_style_at_its_cells()
    {
        var screen = Draw(Styled);
        Assert.False(screen[0, 2].Style.Attributes.HasFlag(CellAttributes.Bold));
        Assert.True(screen[0, 3].Style.Attributes.HasFlag(CellAttributes.Bold));
        Assert.True(screen[0, 4].Style.Attributes.HasFlag(CellAttributes.Bold));
        Assert.False(screen[1, 0].Style.Attributes.HasFlag(CellAttributes.Bold));
    }

    [Fact]
    public void The_selection_is_a_background_over_highlighted_text_and_keeps_the_spans()
    {
        var red = Style.Default.Foreground(Color.Red);
        var area = Plain with
        {
            CursorRow = 0, CursorCol = 5, SelectionAnchor = (0, 2),
            StyledLines = [StyledText.Of("le", new StyledSpan("t x", red)), StyledText.Of("ab")],
        };
        var screen = Draw(area);

        Assert.False(screen[0, 1].Style.Attributes.HasFlag(CellAttributes.Inverse));
        var selection = CellColor.FromRgb(0x3A, 0x4D, 0x70);
        for (int c = 2; c < 5; c++)
        {
            Assert.False(screen[0, c].Style.Attributes.HasFlag(CellAttributes.Inverse));
            Assert.Equal(selection, screen[0, c].Style.Background);
        }
        Assert.NotEqual(selection, screen[0, 1].Style.Background);
        Assert.NotEqual(selection, screen[0, 5].Style.Background);
        Assert.Equal(screen[0, 3].Style.Foreground, screen[0, 2].Style.Foreground); // 't' and ' ' both red
        Assert.NotEqual(screen[0, 1].Style.Foreground, screen[0, 3].Style.Foreground);
        Assert.Equal(Text(Draw(area with { StyledLines = null }), 0), Text(screen, 0));
    }

    [Fact]
    public void A_line_whose_styled_text_differs_is_drawn_plain()
    {
        var area = Plain with { StyledLines = [StyledText.Of(new StyledSpan("stale", Bold))] };
        var screen = Draw(area);

        Assert.Equal("let x", Text(screen, 0).TrimEnd());
        Assert.False(screen[0, 0].Style.Attributes.HasFlag(CellAttributes.Bold));
    }

    [Fact]
    public void Lines_without_an_entry_are_drawn_plain_and_extra_entries_are_ignored()
    {
        var area = Plain with { StyledLines = [StyledText.Of(new StyledSpan("let x", Bold))] };
        var screen = Draw(area);
        Assert.True(screen[0, 0].Style.Attributes.HasFlag(CellAttributes.Bold));
        Assert.Equal("ab", Text(screen, 1).TrimEnd());

        var many = Plain with { StyledLines = [.. Enumerable.Repeat(StyledText.Empty, 9)] };
        Draw(many); // does not throw
    }

    [Fact]
    public void Wide_characters_and_sideways_scroll_match_plain_lines()
    {
        string line = "ab界cd界ef界gh";
        var plain = new TextArea([line], 0, line.Length) { HasFocus = true };
        var styled = plain with
        {
            StyledLines = [StyledText.Of("ab", new StyledSpan("界cd", Bold), "界ef界gh")],
        };
        foreach (var width in new[] { 5, 9, 20 })
        {
            var a = Draw(plain, width, 1);
            var b = Draw(styled, width, 1);
            Assert.Equal(Text(a, 0, width), Text(b, 0, width));
        }
        Assert.Equal(Draw(plain with { CursorCol = 0 }, 7, 1)[0, 3].Grapheme,
                     Draw(styled with { CursorCol = 0 }, 7, 1)[0, 3].Grapheme);
    }

    [Fact]
    public void The_cursor_is_placed_as_for_plain_lines()
    {
        var area = new TextArea(["ab界c"], 0, 3) { HasFocus = true, FocusKey = "t" };
        var styled = area with { StyledLines = [StyledText.Of("ab", new StyledSpan("界c", Style.Default))] };
        string Frame(TextArea widget)
        {
            var layout = LayoutEngine.Resolve(widget, 10, 1);
            var ctx = new RenderContext(new Region(0, 0, 10, 1), Theme.Dark, ColorProfile.TrueColor, layout);
            widget.Render(ctx);
            return ctx.ToAnsiFrame();
        }
        Assert.Equal(Frame(area), Frame(styled));
    }
}
