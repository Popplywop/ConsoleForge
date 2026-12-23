using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Widgets;

namespace ConsoleForge.Tests.Widgets;

/// <summary>
/// <see cref="TextBlock"/> wraps only the rows its region can draw. What it draws must be
/// exactly what wrapping the whole text and drawing the first rows would have drawn.
/// </summary>
// Renders through the style caches every thread shares; another test filling them past their bound
// would empty them mid-measurement and bill the refill to this one. See StyleCacheCollection.
[Collection(Styling.StyleCacheCollection.Name)]
public class TextBlockVisibleWrapTests
{
    private static readonly string[] Texts =
    [
        "",
        "short",
        "one\ntwo\nthree",
        "words that wrap at a narrow width, and then keep on wrapping for a while",
        "supercalifragilisticexpialidocious_with_no_spaces_at_all",
        "日本語のテキスト、折り返し\n日本語",
        "family \U0001F468‍\U0001F469‍\U0001F467 thumbs \U0001F44D\U0001F3FD flag \U0001F1EF\U0001F1F5 é ❤️",
        "blank\n\n\nlines\n\n",
        "trailing newline\n",
        "crlf\r\nline\r\nends\r\n",
        string.Join('\n', Enumerable.Range(0, 60).Select(i => $"line {i} of a longer text")),
    ];

    private static readonly Style Bold = Style.Default.Bold(true);

    private static IEnumerable<TextBlock> Blocks(string text)
    {
        yield return new TextBlock(text);
        yield return new TextBlock(StyledText.Of(text[..(text.Length / 2)], new StyledSpan(text[(text.Length / 2)..], Bold)));
        yield return new TextBlock(text) { Wrap = false };
        yield return new TextBlock(StyledText.Of(text[..(text.Length / 2)], new StyledSpan(text[(text.Length / 2)..], Bold))) { Wrap = false };
    }

    private static List<(int Col, int Row, string Text, Style Style)> Draw(TextBlock block, int width, int height)
    {
        var ctx = new WriteRecorder(width, height);
        block.Render(ctx);
        return ctx.Writes;
    }

    [Fact]
    public void Draws_the_cells_that_wrapping_the_whole_text_would_draw()
    {
        // Rows are drawn independently, so a region tall enough for every line is the
        // unlimited wrap, and the shorter region must draw exactly its first rows.
        const int Tall = 200;
        foreach (var text in Texts)
        foreach (var block in Blocks(text))
        foreach (var width in new[] { 2, 4, 9, 20 })
        {
            var everything = Draw(block, width, Tall);
            foreach (var height in new[] { 1, 2, 5, 40 })
            {
                var expected = everything.Where(w => w.Row < height).ToList();
                Assert.True(expected.SequenceEqual(Draw(block, width, height)),
                    $"{(block.Styled is null ? "plain" : "styled")}, Wrap={block.Wrap}, width {width}, height {height}: {text.Replace("\n", "\\n")}");
            }
        }
    }

    [Fact]
    public void Wraps_only_the_rows_the_region_can_show()
    {
        // The signature of the defect is work, not output: 10,000 lines in a 24-row
        // region must cost what 100 do.
        var small = string.Join('\n', Enumerable.Range(0, 100).Select(i => $"line {i} of the text"));
        var large = string.Join('\n', Enumerable.Range(0, 10_000).Select(i => $"line {i} of the text"));

        foreach (var make in new Func<string, TextBlock>[]
        {
            t => new TextBlock(t),
            t => new TextBlock(StyledText.Of(t, new StyledSpan("", Bold))),
            t => new TextBlock(t) { Wrap = false },
        })
        {
            var smallBlock = make(small);
            var largeBlock = make(large);
            long perSmall = AllocatedPerRender(smallBlock);
            long perLarge = AllocatedPerRender(largeBlock);

            Assert.True(perLarge <= perSmall * 1.2 + 512,
                $"10,000 lines allocated {perLarge} bytes a render, 100 lines {perSmall}");
        }
    }

    private static long AllocatedPerRender(TextBlock block)
    {
        var ctx = new WriteRecorder(80, 24);
        for (int i = 0; i < 20; i++) { ctx.Writes.Clear(); block.Render(ctx); }

        const int Iterations = 50;
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < Iterations; i++) { ctx.Writes.Clear(); block.Render(ctx); }
        return (GC.GetAllocatedBytesForCurrentThread() - before) / Iterations;
    }
}
