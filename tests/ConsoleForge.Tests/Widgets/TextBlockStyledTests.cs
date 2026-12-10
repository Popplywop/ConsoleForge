using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Testing;
using ConsoleForge.Widgets;

namespace ConsoleForge.Tests.Widgets;

/// <summary><see cref="TextBlock.Styled"/>: spans in their own styles, wrapped as one text.</summary>
public class TextBlockStyledTests
{
    private static readonly Style Bold = Style.Default.Bold(true);
    private static readonly Style Red  = Style.Default.Foreground(Color.Red);

    /// <summary>Records every write with its position, and the resulting grid of text.</summary>
    private sealed class GridContext(int width, int height) : IRenderContext
    {
        public Region Region { get; } = new(0, 0, width, height);
        public Theme Theme => Theme.Default;
        public ColorProfile ColorProfile => ColorProfile.TrueColor;
        public ResolvedLayout Layout { get; } = new();
        public CursorDescriptor? Cursor => null;
        public readonly List<(int Col, int Row, string Text, Style Style)> Writes = [];

        public void Write(int col, int row, string text, Style style)
        {
            Assert.InRange(row, 0, height - 1);
            Assert.InRange(col + TextUtils.VisualWidth(text), 0, width);
            Writes.Add((col, row, text, style));
        }

        public void WriteRawEscape(Region region, IRawEscapePayload payload) { }
        public void SetCursorDescriptor(CursorDescriptor cursor) { }
    }

    private static GridContext Render(TextBlock block, int width = 40, int height = 5)
    {
        var ctx = new GridContext(width, height);
        block.Render(ctx);
        return ctx;
    }

    private static Style Effective(Style span, Style block = default) =>
        span.Inherit(block.Inherit(Theme.Default.BaseStyle));

    [Fact]
    public void Each_span_is_written_in_its_own_style_at_its_own_column()
    {
        var ctx = Render(new TextBlock(StyledText.Of("Saved ", new StyledSpan("3", Bold), " files")));

        Assert.Equal(
            [(0, 0, "Saved ", Effective(Style.Default)), (6, 0, "3", Effective(Bold)), (7, 0, " files", Effective(Style.Default))],
            ctx.Writes);
    }

    [Fact]
    public void A_span_inherits_what_it_leaves_unset_from_the_block()
    {
        var ctx = Render(new TextBlock(StyledText.Of("a", new StyledSpan("b", Bold)), Red));

        var b = Assert.Single(ctx.Writes, w => w.Text == "b").Style;
        Assert.Equal(Effective(Bold, Red), b);
        Assert.Equal(Effective(Style.Default, Red), Assert.Single(ctx.Writes, w => w.Text == "a").Style);
    }

    [Fact]
    public void Wraps_across_span_boundaries_like_plain_text()
    {
        var styled = new TextBlock(StyledText.Of("abc", new StyledSpan("defg", Bold), "hij"));
        var ctx = Render(styled, width: 4);

        // abcd / efgh / ij, the same lines plain text makes; the bold span crosses two of them.
        Assert.Equal(
            [(0, 0, "abc", Effective(Style.Default)), (3, 0, "d", Effective(Bold)),
             (0, 1, "efg", Effective(Bold)), (3, 1, "h", Effective(Style.Default)),
             (0, 2, "ij", Effective(Style.Default))],
            ctx.Writes);
    }

    [Fact]
    public void Columns_advance_by_display_width()
    {
        var ctx = Render(new TextBlock(StyledText.Of("日本", new StyledSpan("語", Bold), "!")));
        Assert.Equal([0, 4, 6], ctx.Writes.Select(w => w.Col));
    }

    [Fact]
    public void A_cluster_straddling_two_spans_is_written_whole_in_the_first_spans_style()
    {
        // 'e' in one span, its combining accent in the next: one cell.
        var ctx = Render(new TextBlock(StyledText.Of(new StyledSpan("xe", Bold), "́y")));

        Assert.Equal(
            [(0, 0, "xé", Effective(Bold)), (2, 0, "y", Effective(Style.Default))],
            ctx.Writes);
    }

    [Fact]
    public void A_newline_inside_a_span_starts_a_line()
    {
        var ctx = Render(new TextBlock(StyledText.Of("one ", new StyledSpan("two\nthree", Bold), " four")));

        Assert.Equal(
            [(0, 0, "one ", Effective(Style.Default)), (4, 0, "two", Effective(Bold)),
             (0, 1, "three", Effective(Bold)), (5, 1, " four", Effective(Style.Default))],
            ctx.Writes);
    }

    [Fact]
    public void Rows_past_the_region_are_not_written()
    {
        var ctx = Render(new TextBlock(StyledText.Of("a\nb\nc")), height: 2);
        Assert.Equal(["a", "b"], ctx.Writes.Select(w => w.Text));
    }

    [Fact]
    public void Styled_replaces_Text()
    {
        var ctx = Render(new TextBlock("plain") { Styled = StyledText.Of("styled") });
        Assert.Equal("styled", Assert.Single(ctx.Writes).Text);
    }

    [Theory]
    [InlineData(40)]
    [InlineData(4)]
    [InlineData(1)]
    public void Measures_as_its_plain_text(int width)
    {
        var styled = StyledText.Of("Saved ", new StyledSpan("日本語 files", Bold), "\nto disk");
        Assert.Equal(
            new TextBlock(styled.PlainText).Measure(width, 10),
            new TextBlock(styled).Measure(width, 10));
    }

    [Fact]
    public void Equal_styled_text_makes_equal_blocks()
    {
        Assert.Equal(new TextBlock(StyledText.Of("a", new StyledSpan("b", Bold))),
                     new TextBlock(StyledText.Of("a", new StyledSpan("b", Bold))));
        Assert.NotEqual(new TextBlock(StyledText.Of("a", new StyledSpan("b", Bold))),
                        new TextBlock(StyledText.Of("ab")));
    }

    [Fact]
    public void Through_the_renderer_only_the_bold_span_is_bold()
    {
        var terminal = new VirtualTerminal(20, 2);
        var renderer = new Renderer();
        renderer.Render(new TextBlock(StyledText.Of("ab", new StyledSpan("CD", Bold), "ef")), 20, 2, Theme.Dark, ColorProfile.TrueColor);
        renderer.Flush(terminal);

        var screen = terminal.Snapshot();
        bool IsBold(int col) => screen[0, col].Style.Attributes.HasFlag(CellAttributes.Bold);
        Assert.Equal("abCDef", string.Concat(Enumerable.Range(0, 6).Select(c => screen[0, c].Grapheme)));
        Assert.Equal([false, false, true, true, false, false], Enumerable.Range(0, 6).Select(IsBold));
    }
}
