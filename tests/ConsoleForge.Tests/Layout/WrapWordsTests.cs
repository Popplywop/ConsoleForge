using ConsoleForge.Layout;
using FsCheck;
using FsCheck.Fluent;

namespace ConsoleForge.Tests.Layout;

/// <summary>Word wrap: breaks at spaces, falls back to the grapheme for a word that cannot fit.</summary>
public class WrapWordsTests
{
    private static string[] Lines(string text, int width)
    {
        var ranges = new List<(int Start, int Length)>();
        TextUtils.WrapWords(text, width, int.MaxValue, ranges, out _);
        return ranges.Select(r => text.Substring(r.Start, r.Length)).ToArray();
    }

    [Theory]
    [InlineData("hello world", 8, new[] { "hello", "world" })]
    [InlineData("hello world", 11, new[] { "hello world" })]
    [InlineData("the quick brown fox", 10, new[] { "the quick", "brown fox" })]
    [InlineData("a  b", 2, new[] { "a", "b" })]
    [InlineData("abcdefghij", 4, new[] { "abcd", "efgh", "ij" })]
    [InlineData("ab abcdefghij", 4, new[] { "ab", "abcd", "efgh", "ij" })]
    [InlineData("one\n\ntwo three", 5, new[] { "one", "", "two", "three" })]
    [InlineData("日本語 日本", 6, new[] { "日本語", "日本" })]
    [InlineData("日本語日本", 4, new[] { "日本", "語日", "本" })]
    [InlineData("trailing   ", 8, new[] { "trailing" })]
    [InlineData("   ", 2, new[] { "  " })]
    [InlineData("ab\n     ", 3, new[] { "ab", "   " })]
    public void Breaks_where_expected(string text, int width, string[] expected) =>
        Assert.Equal(expected, Lines(text, width));

    [Fact]
    public void Indent_is_kept_on_the_first_line_and_dropped_when_a_word_cannot_share_it()
    {
        Assert.Equal(["  ab", "cd"], Lines("  ab cd", 5));
        Assert.Equal(["abcd", "efgh"], Lines("    abcdefgh", 4));
    }

    private static readonly string[] Pieces =
    [
        "a", "word", "wrapping", "supercalifragilistic", " ", "  ", " ", "\n", "\n\n",
        "日", "日本語", "é", "❤️", "\U0001F468‍\U0001F469‍\U0001F467", "\U0001F1EF\U0001F1F5", "#️⃣",
    ];

    private static string Build(int seed)
    {
        var rng = new Random(seed);
        return string.Concat(Enumerable.Range(0, rng.Next(0, 14)).Select(_ => Pieces[rng.Next(Pieces.Length)]));
    }

    [Fact]
    public void For_any_text_lines_fit_nothing_is_lost_and_measuring_agrees_with_building()
    {
        var gen =
            from seed in Gen.Choose(0, int.MaxValue)
            from width in Gen.Choose(2, 14)
            from limit in Gen.Choose(0, 12)
            select (Seed: seed, Width: width, Limit: limit);

        Prop.ForAll(Arb.From(gen), p =>
        {
            var text = Build(p.Seed);
            var ranges = new List<(int Start, int Length)>();
            int count = TextUtils.WrapWords(text, p.Width, int.MaxValue, ranges, out int widest);

            // Measure and Render share the function; this pins the shape it reports to the lines it builds.
            Assert.Equal(ranges.Count, count);
            Assert.Equal(TextUtils.WrapWords(text, p.Width, int.MaxValue, null, out int w2), count);
            Assert.Equal(widest, w2);
            var lines = ranges.Select(r => text.Substring(r.Start, r.Length)).ToList();
            Assert.Equal(lines.Count == 0 ? 0 : lines.Max(l => TextUtils.VisualWidth(l)), widest);
            Assert.All(lines, l => Assert.True(TextUtils.VisualWidth(l) <= p.Width, $"'{l}' wider than {p.Width}"));

            // Only spaces and newlines may vanish.
            string Strip(string s) => s.Replace(" ", "").Replace("\n", "");
            Assert.Equal(Strip(text), Strip(string.Concat(lines)));

            // A limit is a prefix of the unlimited wrap.
            var limited = new List<(int Start, int Length)>();
            TextUtils.WrapWords(text, p.Width, p.Limit, limited, out _);
            Assert.Equal(ranges.Take(p.Limit), limited);
        }).QuickCheckThrowOnFailure();
    }

    [Fact]
    public void Non_positive_width_or_limit_produces_no_lines()
    {
        Assert.Equal(0, TextUtils.WrapWords("abc", 0, 5, null, out _));
        Assert.Equal(0, TextUtils.WrapWords("abc", 5, 0, null, out _));
    }
}
