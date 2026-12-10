using ConsoleForge.Core;

namespace ConsoleForge.Tests.Core;

public class ViewportTests
{
    [Fact]
    public void FullScreen_takes_the_terminals_height()
    {
        Assert.False(Viewport.FullScreen.IsInline);
        Assert.Equal(24, Viewport.FullScreen.RowsOn(24));
    }

    [Theory]
    [InlineData(3, 24, 3)]
    [InlineData(30, 24, 24)] // capped at the terminal
    public void Inline_rows_are_capped_at_the_terminal(int height, int terminalHeight, int expected) =>
        Assert.Equal(expected, Viewport.Inline(height).RowsOn(terminalHeight));

    [Fact]
    public void Inline_without_a_height_may_grow_to_the_terminals() =>
        Assert.Equal(24, Viewport.Inline().RowsOn(24));

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Inline_needs_a_row(int height) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Viewport.Inline(height));
}
