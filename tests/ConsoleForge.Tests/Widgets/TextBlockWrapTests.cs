using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Widgets;

namespace ConsoleForge.Tests.Widgets;

/// <summary><see cref="TextBlock.Wrap"/> off: each line on one row, cut with an ellipsis.</summary>
public class TextBlockWrapTests
{
    private static readonly Style Bold = Style.Default.Bold(true);
    private static readonly Style Base = Theme.Default.BaseStyle;

    private static WriteRecorder Render(TextBlock block, int width = 8, int height = 3)
    {
        var ctx = new WriteRecorder(width, height);
        block.Render(ctx);
        return ctx;
    }

    private static string Row(WriteRecorder ctx, int row) =>
        string.Concat(ctx.Writes.Where(w => w.Row == row).OrderBy(w => w.Col).Select(w => w.Text));

    [Fact]
    public void A_long_line_is_cut_with_an_ellipsis_instead_of_wrapping()
    {
        var ctx = Render(new TextBlock("hello world") { Wrap = false });
        Assert.Equal("hello w…", Row(ctx, 0));
        Assert.DoesNotContain(ctx.Writes, w => w.Row > 0);
    }

    [Fact]
    public void A_line_that_fits_has_no_ellipsis()
    {
        var ctx = Render(new TextBlock("exactly8") { Wrap = false });
        Assert.Equal("exactly8", Row(ctx, 0));
    }

    [Fact]
    public void Each_newline_line_is_cut_on_its_own()
    {
        var ctx = Render(new TextBlock("short\na line too long\nok") { Wrap = false });
        Assert.Equal(["short", "a line …", "ok"], Enumerable.Range(0, 3).Select(r => Row(ctx, r)));
    }

    [Fact]
    public void The_ellipsis_takes_the_style_of_the_span_it_cuts()
    {
        var ctx = Render(new TextBlock(StyledText.Of("abc", new StyledSpan("defghij", Bold))) { Wrap = false });

        Assert.Equal("abcdefg…", Row(ctx, 0));
        Assert.Equal(Bold.Inherit(Base), ctx.Writes.Single(w => w.Text == "…").Style);
    }

    [Fact]
    public void A_wide_character_that_does_not_fit_before_the_ellipsis_is_dropped()
    {
        var ctx = Render(new TextBlock("abcdef日本") { Wrap = false });
        Assert.Equal("abcdef…", Row(ctx, 0));
    }

    [Fact]
    public void An_empty_ellipsis_cuts_without_a_mark()
    {
        var ctx = Render(new TextBlock("hello world") { Wrap = false, Ellipsis = "" });
        Assert.Equal("hello wo", Row(ctx, 0));
    }

    [Fact]
    public void An_ellipsis_wider_than_the_region_is_itself_cut()
    {
        var ctx = Render(new TextBlock("hello") { Wrap = false, Ellipsis = "..." }, width: 2);
        Assert.Equal("..", Row(ctx, 0));
    }

    [Fact]
    public void Measures_each_line_up_to_the_offer()
    {
        var block = new TextBlock("short\na line too long\nok") { Wrap = false };
        Assert.Equal(new Size(8, 3), block.Measure(8, 10));
        Assert.Equal(new Size(15, 3), block.Measure(40, 10));
    }
}
