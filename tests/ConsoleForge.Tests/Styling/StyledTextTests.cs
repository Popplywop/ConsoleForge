using ConsoleForge.Styling;
using FsCheck;
using FsCheck.Fluent;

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

    // ── StyledText.Lines ──────────────────────────────────────────────────────

    private static readonly Style Red = Style.Default.Foreground(Color.Red);

    [Fact]
    public void Lines_SplitsASpanAcrossALineBreak()
    {
        var lines = StyledText.Lines("ab\ncd", [(1, 3, Bold)]);
        Assert.Equal(StyledText.Of("a", new StyledSpan("b", Bold)), lines[0]);
        Assert.Equal(StyledText.Of(new StyledSpan("c", Bold), "d"), lines[1]);
    }

    [Fact]
    public void Lines_BreaksAtCrLfAndLoneCrAndKeepsATrailingEmptyLine()
    {
        Assert.Equal(["a", "b", "c", ""], StyledText.Lines("a\r\nb\rc\n", []).Select(l => l.PlainText));
        Assert.Equal([""], StyledText.Lines("", []).Select(l => l.PlainText));
    }

    [Fact]
    public void Lines_ClipsAndTrimsSpansThatReachOutsideOrOverlap()
    {
        var lines = StyledText.Lines("abcdef", [(4, 99, Red), (-2, 4, Bold), (1, 2, Red), (3, 0, Red)]);
        Assert.Equal(StyledText.Of(new StyledSpan("ab", Bold), new StyledSpan("c", Red), "d", new StyledSpan("ef", Red)), lines[0]);
    }

    [Fact]
    public void Lines_EveryLineHasTheTextOfTheMatchingLine()
    {
        string[] chunks = ["a", "bc", "\n", "\r\n", "\r", "界", "e\u0301", " "];
        var spans = from start in Gen.Choose(-3, 30)
                    from length in Gen.Choose(-2, 12)
                    from bold in Gen.Elements(true, false)
                    select (Start: start, Length: length, Style: bold ? Bold : Red);
        var input = from parts in Gen.ListOf(Gen.Elements(chunks), 12)
                    from list in Gen.ListOf(spans, 6)
                    select (Text: string.Concat(parts), Spans: list.ToArray());

        Prop.ForAll(Arb.From(input), p =>
        {
            var expected = p.Text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            var lines = StyledText.Lines(p.Text, p.Spans);
            Assert.Equal(expected, lines.Select(l => l.PlainText));
        }).QuickCheckThrowOnFailure();
    }

    [Fact]
    public void Lines_StylesExactlyTheCharactersTheSpansCover()
    {
        // Non-overlapping spans, so every character's style is known from the input.
        var input = from sizes in Gen.ListOf(Gen.Choose(0, 4), 8)
                    from text in Gen.ListOf(Gen.Elements("a", "b", "\n", "界"), 14)
                    select (Text: string.Concat(text), Sizes: sizes.ToArray());

        Prop.ForAll(Arb.From(input), p =>
        {
            var spans = new List<(int, int, Style)>();
            var expected = new Style[p.Text.Length];
            int at = 0;
            for (int i = 0; i < p.Sizes.Length && at < p.Text.Length; i++, at += 1)
            {
                int len = Math.Min(p.Sizes[i], p.Text.Length - at);
                if (len > 0) spans.Add((at, len, Bold));
                for (int k = 0; k < len; k++) expected[at + k] = Bold;
                at += len;
            }

            var lines = StyledText.Lines(p.Text, spans);
            int offset = 0;
            foreach (var line in lines)
            {
                int pos = offset;
                foreach (var span in line.Spans)
                    foreach (var _ in span.Text)
                    {
                        Assert.Equal(p.Text[pos] == '\n' ? Style.Default : expected[pos] == Bold ? Bold : Style.Default, span.Style);
                        pos++;
                    }
                offset += line.PlainText.Length + 1;
            }
        }).QuickCheckThrowOnFailure();
    }
}
