using ConsoleForge.Layout;

namespace ConsoleForge.Tests.Layout;

public class GraphemeTailoringTests
{
    [Fact]
    public void IsLinker_agrees_with_the_generated_table_for_every_bmp_char()
    {
        for (int c = 0; c <= 0xFFFF; c++)
        {
            if (c is >= 0xD800 and <= 0xDFFF) continue;
            Assert.True(GraphemeTailoring.IsLinker((char)c) == GraphemeTailoring.IsLinkerCodePoint(c), $"U+{c:X4}");
        }
    }

    [Theory]
    [InlineData("a\U0001F3FD", 1)]                  // stray: split before it
    [InlineData("\U0001F44D\U0001F3FD", 4)]         // on a modifier base: kept
    [InlineData("\U0001F44D\U0001F3FD\U0001F3FB", 4)]
    [InlineData("\U0001F3FD̀", 3)]             // one at the start is never split off
    public void SplitAtStrayModifier(string cluster, int expected) =>
        Assert.Equal(expected, GraphemeTailoring.SplitAtStrayModifier(cluster));

    [Theory]
    [InlineData("क्", "ष", true)]
    [InlineData("क्‍", "ष", true)]   // ZWJ is InCB=Extend
    [InlineData("क्‌", "ष", false)]  // ZWNJ is not
    [InlineData("क्", "a", false)]             // only a consonant joins
    [InlineData("कि", "ष", false)]        // no linker
    public void JoinsNext(string cluster, string next, bool expected) =>
        Assert.Equal(expected, GraphemeTailoring.JoinsNext(cluster, next));
}
