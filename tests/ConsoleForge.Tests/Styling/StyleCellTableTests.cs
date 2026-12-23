using ConsoleForge.Layout;
using ConsoleForge.Styling;

namespace ConsoleForge.Tests.Styling;

/// <summary>
/// <see cref="RenderContext.Write"/> looks a style up once per call and then indexes a
/// table of cells by character; the cells must be what <see cref="Style.RenderChar"/> gives.
/// </summary>
/// <remarks>
/// Runs by itself: the table cache is shared by the whole process, and a test drawing on
/// another thread can add a table between this one's add and the clear that follows it,
/// so the count it asserts on read one over the limit.
/// </remarks>
[Collection(StyleCacheCollection.Name)]
public class StyleCellTableTests
{
    private static RenderContext Context(int width, ColorProfile profile)
    {
        var region = new Region(0, 0, width, 1);
        var layout = LayoutEngine.Resolve(new ConsoleForge.Widgets.TextBlock(""), width, 1);
        return new RenderContext(region, Theme.Dark, profile, layout);
    }

    private static IEnumerable<Style> Styles()
    {
        yield return Style.Default;
        yield return Style.Default.Bold();
        yield return Style.Default.Foreground(Color.FromRgb(1, 2, 3));
        yield return Style.Default.Foreground(Color.FromRgb(1, 2, 3)).Background(Color.FromRgb(9, 8, 7)).Italic().Underline();
    }

    [Fact]
    public void Write_EveryPrintableAscii_MatchesRenderChar()
    {
        string text = string.Concat(Enumerable.Range(0x20, 0x5F).Select(i => (char)i));
        foreach (var profile in Enum.GetValues<ColorProfile>())
        foreach (var style in Styles())
        {
            var ctx = Context(text.Length, profile);
            ctx.Write(0, 0, text, style);
            // A second pass reads cells the first filled into the table.
            ctx.Write(0, 0, text, style);
            for (int i = 0; i < text.Length; i++)
                Assert.Equal(style.RenderChar(text[i], profile), ctx.CellAt(i, 0));
        }
    }

    [Fact]
    public void Write_TabIsABlank_ControlsDrawNothing()
    {
        var style = Style.Default.Bold();
        var ctx = Context(4, ColorProfile.TrueColor);
        ctx.Write(0, 0, "a\tb\u0001", style);
        Assert.Equal(style.RenderChar('a'), ctx.CellAt(0, 0));
        Assert.Equal(style.RenderChar(' '), ctx.CellAt(1, 0));
        Assert.Equal(style.RenderChar('b'), ctx.CellAt(2, 0));
        Assert.Null(ctx.CellAt(3, 0));
    }

    [Fact]
    public void Write_TwoStylesAlternating_KeepTheirOwnCells()
    {
        var red  = Style.Default.Foreground(Color.FromRgb(255, 0, 0));
        var blue = Style.Default.Foreground(Color.FromRgb(0, 0, 255));
        var ctx = Context(12, ColorProfile.TrueColor);
        for (int round = 0; round < 3; round++)
        {
            ctx.Write(0, 0, "abcdef", red);
            ctx.Write(6, 0, "abcdef", blue);
            ctx.Write(0, 0, "ghijkl", blue);
            ctx.Write(6, 0, "ghijkl", red);
        }
        for (int i = 0; i < 6; i++)
        {
            Assert.Equal(blue.RenderChar("ghijkl"[i]), ctx.CellAt(i, 0));
            Assert.Equal(red.RenderChar("ghijkl"[i]), ctx.CellAt(6 + i, 0));
        }
    }

    [Fact]
    public void Tables_StayBounded_AndOutputIsRightAfterTheyReset()
    {
        var ctx = Context(8, ColorProfile.TrueColor);
        for (int i = 0; i < 3 * Style.MaxCellTablesForTests; i++)
        {
            var style = Style.Default.Foreground(Color.FromRgb((byte)i, (byte)(i >> 8), 7));
            ctx.Write(0, 0, "hello  x", style);
            Assert.True(Style.CellTableCount <= Style.MaxCellTablesForTests, $"{Style.CellTableCount} tables");
            Assert.Equal(style.RenderChar('x'), ctx.CellAt(7, 0));
            Assert.Equal(style.RenderChar('h'), ctx.CellAt(0, 0));
        }
        // A style cached before the reset still draws correctly.
        var first = Style.Default.Foreground(Color.FromRgb(0, 0, 7));
        ctx.Write(0, 0, "hello  x", first);
        Assert.Equal(first.RenderChar('e'), ctx.CellAt(1, 0));
    }

    [Fact]
    public void Write_WarmBlankRun_AllocatesNothing()
    {
        var style = Style.Default.Background(Color.FromRgb(10, 20, 30));
        var ctx = Context(80, ColorProfile.TrueColor);
        string blanks = new(' ', 80);
        for (int i = 0; i < 50; i++) ctx.Write(0, 0, blanks, style);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++) ctx.Write(0, 0, blanks, style);
        long perCall = (GC.GetAllocatedBytesForCurrentThread() - before) / 100;
        Assert.True(perCall <= 8, $"{perCall} bytes per Write");
    }
}

/// <summary>
/// Tests that fill or count the style caches every thread shares, and the allocation budgets that render
/// through them: run apart from all others, so a cache emptied at its bound is never refilled mid-measurement.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class StyleCacheCollection
{
    /// <summary>The collection's name.</summary>
    public const string Name = "Style caches";
}
