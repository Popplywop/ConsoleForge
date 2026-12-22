using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Widgets;
using FsCheck;
using FsCheck.Fluent;

namespace ConsoleForge.Tests.Widgets;

/// <summary><see cref="TextBlock.WordWrap"/>: breaks at spaces, and Measure agrees with Render.</summary>
public class TextBlockWordWrapTests
{
    private static readonly Style Bold = Style.Default.Bold(true);

    private static WriteRecorder Render(TextBlock block, int width, int height = 6)
    {
        var ctx = new WriteRecorder(width, height);
        block.Render(ctx);
        return ctx;
    }

    private static string Row(WriteRecorder ctx, int row) =>
        string.Concat(ctx.Writes.Where(w => w.Row == row).OrderBy(w => w.Col).Select(w => w.Text));

    [Fact]
    public void Breaks_at_spaces()
    {
        var ctx = Render(new TextBlock("hello wonderful world") { WordWrap = true }, 10);
        Assert.Equal(["hello", "wonderful", "world"], Enumerable.Range(0, 3).Select(r => Row(ctx, r)));
    }

    [Fact]
    public void Default_still_breaks_mid_word()
    {
        var ctx = Render(new TextBlock("hello world"), 8);
        Assert.Equal("hello wo", Row(ctx, 0));
        Assert.Equal("rld", Row(ctx, 1));
    }

    [Fact]
    public void Word_wider_than_the_line_is_broken_by_character()
    {
        var ctx = Render(new TextBlock("a abcdefghij") { WordWrap = true }, 4);
        Assert.Equal(["a", "abcd", "efgh", "ij"], Enumerable.Range(0, 4).Select(r => Row(ctx, r)));
    }

    [Fact]
    public void Only_the_rows_that_fit_are_drawn()
    {
        var ctx = Render(new TextBlock("one two three four") { WordWrap = true }, 5, 2);
        Assert.DoesNotContain(ctx.Writes, w => w.Row > 1);
        Assert.Equal("two", Row(ctx, 1));
    }

    [Fact]
    public void Styled_spans_follow_the_words_across_a_break()
    {
        var block = new TextBlock(StyledText.Of("hello ", new StyledSpan("world", Bold))) { WordWrap = true };
        var ctx = Render(block, 8);
        Assert.Equal("hello", Row(ctx, 0));
        var world = ctx.Writes.Single(w => w.Row == 1);
        Assert.Equal("world", world.Text);
        Assert.Equal(Bold.Inherit(Theme.Default.BaseStyle), world.Style);
    }

    [Fact]
    public void Wrap_off_ignores_WordWrap()
    {
        var ctx = Render(new TextBlock("hello world") { Wrap = false, WordWrap = true }, 8);
        Assert.Equal("hello w…", Row(ctx, 0));
    }

    [Fact]
    public void Measure_reports_the_word_wrapped_shape()
    {
        var size = new TextBlock("hello wonderful world") { WordWrap = true }.Measure(10, 20);
        Assert.Equal(new Size(9, 3), size);
    }

    [Fact]
    public void A_line_of_spaces_wider_than_the_row_is_cut_to_the_row()
    {
        // Found by the property below in CI (seed 782552469, width 2): three spaces were drawn
        // three columns wide into a two-column row.
        var block = new TextBlock("   ") { WordWrap = true };
        var size = block.Measure(2, 1000);
        var ctx = Render(block, 2, size.Height);

        Assert.Equal(new Size(2, 1), size);
        Assert.All(ctx.Writes, w => Assert.True(w.Col + TextUtils.VisualWidth(w.Text) <= 2));
    }

    [Fact]
    public void Measure_agrees_with_the_rows_Render_draws_for_any_text()
    {
        string[] pieces = ["a", "word", "wrapping", "supercalifragilistic", " ", "  ", "\n", "日本", "é", "\U0001F468‍\U0001F469‍\U0001F467"];
        var gen =
            from seed in Gen.Choose(0, int.MaxValue)
            from width in Gen.Choose(2, 16)
            select (Seed: seed, Width: width);

        Prop.ForAll(Arb.From(gen), p =>
        {
            var rng = new Random(p.Seed);
            var text = string.Concat(Enumerable.Range(0, rng.Next(0, 12)).Select(_ => pieces[rng.Next(pieces.Length)]));
            var block = new TextBlock(text) { WordWrap = true };

            var size = block.Measure(p.Width, 1000);
            var ctx = Render(block, p.Width, size.Height);

            // Every row Render drew lies inside what Measure promised, and no row is cut off.
            Assert.All(ctx.Writes, w => Assert.True(w.Row < size.Height && w.Col + TextUtils.VisualWidth(w.Text) <= size.Width));
            var rowsDrawn = Enumerable.Range(0, size.Height).Select(r => Row(ctx, r)).ToList();
            Assert.Equal(
                text.Replace(" ", "").Replace("\n", ""),
                string.Concat(rowsDrawn).Replace(" ", ""));
        }).QuickCheckThrowOnFailure();
    }
}
