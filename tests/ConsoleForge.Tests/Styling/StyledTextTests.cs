using ConsoleForge.Styling;

namespace ConsoleForge.Tests.Styling;

public class StyledTextTests
{
    private static readonly Style Bold = Style.Default.Bold(true);

    [Fact]
    public void PlainText_JoinsTheSpans()
    {
        var text = StyledText.Of("Saved ", new StyledSpan("3 files", Bold), " to disk");
        Assert.Equal("Saved 3 files to disk", text.PlainText);
        Assert.Equal(3, text.Spans.Count);
    }

    [Fact]
    public void Spans_CanBeWrittenTargetTyped()
    {
        // The form the changelog shows: strings convert, styled spans need no type name.
        var text = StyledText.Of("Saved ", new("3", Bold), " files");
        Assert.Equal(new StyledSpan("3", Bold), text.Spans[1]);
    }

    [Fact]
    public void Equality_IsSpanBySpan()
    {
        var a = StyledText.Of("a", new StyledSpan("b", Bold));
        var b = StyledText.Of("a", new StyledSpan("b", Bold));
        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());

        // Same plain text, different styling: not equal, or the render cache would reuse the wrong cells.
        Assert.NotEqual(a, StyledText.Of("a", "b"));
        Assert.NotEqual(a, StyledText.Of(new StyledSpan("ab", Bold)));
    }

    [Fact]
    public void Appending_MakesNewText_AndLeavesTheOriginal()
    {
        var start = StyledText.Of("x");
        var grown = start + new StyledSpan("y", Bold) + "z";

        Assert.Equal("x", start.PlainText);
        Assert.Equal("xyz", grown.PlainText);
        Assert.Equal("xyzxyz", (grown + grown).PlainText);
        Assert.Equal(grown, start.Append("y", Bold).Append("z"));
    }

    [Fact]
    public void TheSpanArray_IsCopied()
    {
        StyledSpan[] spans = ["a", "b"];
        var text = new StyledText(spans);
        spans[0] = "changed";
        Assert.Equal("ab", text.PlainText);
    }

    [Fact]
    public void A_null_span_text_is_empty() =>
        Assert.Equal("", new StyledSpan(null!).Text);

    [Fact]
    public void SpanAt_SkipsEmptySpans()
    {
        var text = StyledText.Of("ab", "", "c");
        Assert.Equal(0, text.SpanAt(1));
        Assert.Equal(2, text.SpanAt(2));
    }
}
