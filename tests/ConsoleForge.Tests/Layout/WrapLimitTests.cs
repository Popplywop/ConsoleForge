using ConsoleForge.Layout;
using FsCheck;
using FsCheck.Fluent;

namespace ConsoleForge.Tests.Layout;

/// <summary>
/// A wrap given a line limit is the first lines of the unlimited wrap. The limit lets
/// <c>TextBlock</c> skip rows it cannot draw; it must never move where an earlier line breaks.
/// </summary>
public class WrapLimitTests
{
    private static readonly string[] Pieces =
    [
        "a", "b", "word", "wrapping", "supercalifragilistic", " ", "  ", "\n", "\n\n", "\r\n", "\r",
        "日", "日本語", "é", "❤️", "\U0001F468‍\U0001F469‍\U0001F467",
        "\U0001F44D\U0001F3FD", "\U0001F1EF\U0001F1F5", "\U0001F39E", "​", "#️⃣",
    ];

    private static readonly string[] Corpus =
    [
        "", "\n", "\n\n\n", "trailing\n", "\nleading", "a\r\nb\r\n", "hello world",
        "one very long line that will certainly need to wrap several times over",
        "line one\nand a much longer second line that wraps\nshort",
        "supercalifragilisticexpialidocious", "日本語のテキストです\n日本語", "a日b本c語",
        "family \U0001F468‍\U0001F469‍\U0001F467 end", "éééé",
    ];

    private static readonly int[] Widths = [1, 2, 3, 4, 5, 7, 10, 80];
    private static readonly int[] Limits = [0, 1, 2, 3, 5, 100];

    private static string Build(int seed)
    {
        var random = new Random(seed);
        var sb = new System.Text.StringBuilder();
        for (int n = random.Next(0, 40); n > 0; n--) sb.Append(Pieces[random.Next(Pieces.Length)]);
        return sb.ToString();
    }

    [Fact]
    public void WrapToWidth_with_a_limit_is_a_prefix_of_the_unlimited_wrap_over_a_corpus()
    {
        foreach (var text in Corpus)
        foreach (var width in Widths)
        {
            var all = TextUtils.WrapToWidth(text, width);
            foreach (var limit in Limits)
                Assert.Equal(all.Take(limit), TextUtils.WrapToWidth(text, width, limit));
        }
    }

    [Fact]
    public void WrapRanges_with_a_limit_is_a_prefix_of_the_unlimited_wrap_over_a_corpus()
    {
        foreach (var text in Corpus)
        foreach (var width in Widths)
        {
            var all = TextUtils.WrapRanges(text, width);
            foreach (var limit in Limits)
                Assert.Equal(all.Take(limit), TextUtils.WrapRanges(text, width, limit));
        }
    }

    [Fact]
    public void A_limit_never_changes_where_an_earlier_line_breaks_for_any_text()
    {
        var gen =
            from seed in Gen.Choose(0, int.MaxValue)
            from width in Gen.Choose(1, 12)
            from limit in Gen.Choose(0, 12)
            select (Seed: seed, Width: width, Limit: limit);

        Prop.ForAll(Arb.From(gen), p =>
        {
            var text = Build(p.Seed);
            Assert.Equal(
                TextUtils.WrapToWidth(text, p.Width).Take(p.Limit),
                TextUtils.WrapToWidth(text, p.Width, p.Limit));
            Assert.Equal(
                TextUtils.WrapRanges(text, p.Width).Take(p.Limit),
                TextUtils.WrapRanges(text, p.Width, p.Limit));
        }).QuickCheckThrowOnFailure();
    }

    [Fact]
    public void Non_positive_width_or_limit_produces_no_lines()
    {
        Assert.Empty(TextUtils.WrapToWidth("abc", 0, 5));
        Assert.Empty(TextUtils.WrapToWidth("abc", 5, 0));
        Assert.Empty(TextUtils.WrapRanges("abc", 0, 5));
        Assert.Empty(TextUtils.WrapRanges("abc", 5, 0));
    }
}
