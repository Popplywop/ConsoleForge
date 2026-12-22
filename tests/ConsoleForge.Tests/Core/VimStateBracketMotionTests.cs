using ConsoleForge.Core;
using static ConsoleForge.Tests.Core.VimKit;

namespace ConsoleForge.Tests.Core;

/// <summary><c>%</c>, <c>{</c> and <c>}</c>, alone and with operators.</summary>
public class VimStateBracketMotionTests
{
    [Theory]
    [InlineData("|f(a, b)", "%", "f(a, b|)")]
    [InlineData("f(a, b|)", "%", "f|(a, b)")]
    [InlineData("|abc (d [e] f) g", "%", "abc (d [e] f|) g")]
    [InlineData("abc |(d [e] f) g", "%", "abc (d [e] f|) g")]
    [InlineData("abc (d |[e] f) g", "%", "abc (d [e|] f) g")]
    [InlineData("abc (d [e|] f) g", "%", "abc (d |[e] f) g")]
    [InlineData("x(a(b)c|)", "%", "x|(a(b)c)")]
    [InlineData("|x(a(b)c)", "%", "x(a(b)c|)")]
    [InlineData("a {\n  b\n|}", "%", "a |{\n  b\n}")]
    [InlineData("a |{\n  b\n}", "%", "a {\n  b\n|}")]
    [InlineData("f(\n  a,\n  (b|)\n)", "%", "f(\n  a,\n  |(b)\n)")]
    [InlineData("f|(\n  a,\n  (b)\n)", "%", "f(\n  a,\n  (b)\n|)")]
    [InlineData("|abc", "%", "|abc")]
    [InlineData("|f(a", "%", "|f(a")]
    [InlineData("a|)", "%", "a|)")]
    public void Percent_JumpsToTheMatchingBracket(string before, string keys, string after) => Check(before, keys, after);

    [Theory]
    [InlineData("|f(a, b) c", "d%", "| c")]
    [InlineData("f(a, b|) c", "d%", "f| c")]
    [InlineData("x |(a, (b), c) y", "d%", "x | y")]
    [InlineData("x |(a, (b), c) y", "y%P", "x (a, (b), c|)(a, (b), c) y")]
    [InlineData("|(\n  a\n) b", "d%", "| b")]
    [InlineData("|(a) (b)", "c%x<Esc>", "|x (b)")]
    public void Percent_WorksWithOperators(string before, string keys, string after) => Check(before, keys, after);

    [Fact]
    public void Percent_InVisualMode_ExtendsTheSelection()
    {
        var s = From("|f(a, b) c").Run("v%");
        Assert.Equal(VimMode.Visual, s.Mode);
        Assert.Equal("f(a, b)", VimStateModeTests.Highlighted(s));
    }

    [Theory]
    [InlineData("a\nb\nc\nd\ne\nf\ng\nh\ni\nj", "50%", "a\nb\nc\nd\n|e\nf\ng\nh\ni\nj")]
    [InlineData("a\nb\nc\nd\ne\nf\ng\nh\ni\nj", "100%", "a\nb\nc\nd\ne\nf\ng\nh\ni\n|j")]
    [InlineData("a\nb\nc\nd\ne\nf\ng\nh\ni\nj", "1%", "|a\nb\nc\nd\ne\nf\ng\nh\ni\nj")]
    [InlineData("a\nb\nc\nd\ne\nf\ng\nh\ni\nj", "101%", "|a\nb\nc\nd\ne\nf\ng\nh\ni\nj")]
    public void CountedPercent_IsALineByPercentage(string before, string keys, string after) => Check(before, keys, after);

    [Theory]
    [InlineData("a\n|b\n\nc\nd", "}", "a\nb\n|\nc\nd")]
    [InlineData("|a\nb\n\nc\nd", "}", "a\nb\n|\nc\nd")]
    [InlineData("a\nb\n|\nc\nd", "}", "a\nb\n\nc\n|d")]
    [InlineData("a\nb\n|\n\nc\nd", "}", "a\nb\n\n\nc\n|d")]
    [InlineData("a\n\nb\n\n|c", "}", "a\n\nb\n\n|c")]
    [InlineData("a\n\n|b\n\nc", "2}", "a\n\nb\n\n|c")]
    [InlineData("a\n\n|b\n\nc\n\nd", "2}", "a\n\nb\n\nc\n|\nd")]
    [InlineData("|a\nb\n\nc", "{", "|a\nb\n\nc")]
    [InlineData("a\nb\n\n|c\nd", "{", "a\nb\n|\nc\nd")]
    [InlineData("a\nb\n\nc\n|d", "{", "a\nb\n|\nc\nd")]
    [InlineData("a\nb\n|\nc\nd", "{", "|a\nb\n\nc\nd")]
    [InlineData("a\n\nb\n\n|c", "2{", "a\n|\nb\n\nc")]
    [InlineData("a\n\nb\n\n|c", "3{", "|a\n\nb\n\nc")]
    public void Paragraphs_MoveBetweenBlankLines(string before, string keys, string after) => Check(before, keys, after);

    [Theory]
    [InlineData("a\n|b\nc\n\nd", "d}", "a\n|\nd")]
    [InlineData("|a\nb\nc\n\nd", "d}", "|\nd")]
    [InlineData("a |b\nc\n\nd", "d}", "a| \n\nd")]
    [InlineData("a\nb\n\n|c\nd", "d{", "a\nb\n|c\nd")]
    [InlineData("a\nb\nc\n\n|d\ne", "d{", "a\nb\nc\n|d\ne")]
    [InlineData("a\n|b\nc", "d}", "a\n|")]
    public void Paragraphs_WorkWithOperators(string before, string keys, string after) => Check(before, keys, after);

    [Fact]
    public void YankToTheEndOfAParagraph_TakesTheLinesAndStaysPut()
    {
        var s = From("a |b\nc\n\nd").Run("y}");
        Assert.Equal("b\nc", s.Register.Text);
        Assert.False(s.Register.Linewise);
        Assert.Equal("a |b\nc\n\nd", Show(s));
    }
}
