using ConsoleForge.Styling;
using ConsoleForge.Widgets;

namespace ConsoleForge.Tests.Widgets;

/// <summary><see cref="StyledWriter.WriteLine"/>: one line of styled text, cut to a width.</summary>
public class StyledWriterTests
{
    private static readonly Style Bold = Style.Default.Bold(true);
    private static readonly Style Red  = Style.Default.Foreground(Color.Red);

    private static (WriteRecorder Ctx, int Written, int Stop) Write(StyledText text, int maxWidth, int start = 0, int? end = null)
    {
        var ctx = new WriteRecorder(40, 1);
        int written = StyledWriter.WriteLine(ctx, 2, 0, text, start, end ?? text.PlainText.Length, maxWidth, Red, out int stop);
        return (ctx, written, stop);
    }

    [Fact]
    public void Ascii_is_cut_at_the_width_across_spans()
    {
        var (ctx, written, stop) = Write(StyledText.Of("ab", new StyledSpan("cdef", Bold), "gh"), 4);

        Assert.Equal([(2, 0, "ab", Red), (4, 0, "cd", Bold.Inherit(Red))], ctx.Writes);
        Assert.Equal(4, written);
        Assert.Equal(4, stop);
    }

    [Fact]
    public void A_wide_cluster_that_would_cross_the_width_is_left_out()
    {
        var (ctx, written, stop) = Write(StyledText.Of("a", new StyledSpan("日本", Bold)), 4);

        Assert.Equal([(2, 0, "a", Red), (3, 0, "日", Bold.Inherit(Red))], ctx.Writes);
        Assert.Equal(3, written);
        Assert.Equal(2, stop);
    }

    [Fact]
    public void Everything_fits_stops_at_the_end()
    {
        var text = StyledText.Of("日", new StyledSpan("x", Bold));
        var (_, written, stop) = Write(text, 10);
        Assert.Equal(3, written);
        Assert.Equal(text.PlainText.Length, stop);
    }

    [Fact]
    public void A_range_starting_mid_span_takes_that_spans_style()
    {
        var (ctx, _, _) = Write(StyledText.Of("ab", new StyledSpan("cdef", Bold)), 10, start: 3);
        Assert.Equal([(2, 0, "def", Bold.Inherit(Red))], ctx.Writes);
    }

    [Fact]
    public void No_width_writes_nothing()
    {
        var (ctx, written, stop) = Write(StyledText.Of("abc"), 0);
        Assert.Empty(ctx.Writes);
        Assert.Equal(0, written);
        Assert.Equal(0, stop);
    }

    [Fact]
    public void Empty_spans_are_skipped()
    {
        var (ctx, _, _) = Write(StyledText.Of("a", new StyledSpan("", Bold), "b"), 10);
        Assert.Equal([(2, 0, "a", Red), (3, 0, "b", Red)], ctx.Writes);
    }
}
