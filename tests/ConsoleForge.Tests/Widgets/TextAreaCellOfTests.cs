using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Widgets;

namespace ConsoleForge.Tests.Widgets;

/// <summary><see cref="TextArea.CellOf"/>: where text is drawn, and agreement with where Render puts the cursor.</summary>
public class TextAreaCellOfTests
{
    private static readonly string[] Doc =
    [
        "plain text line",
        "漢字 wide characters 漢字",
        "\tindented with a tab",
        new string('x', 70),
        "",
        "last",
    ];

    private static CursorDescriptor? RenderedCursor(TextArea area, Region region)
    {
        var ctx = new RenderContext(region, Theme.Default, ColorProfile.TrueColor,
            LayoutEngine.Resolve(area, region.Width, region.Height));
        area.Render(ctx);
        return ctx.Cursor;
    }

    [Theory]
    [InlineData(0, 0, 0, false, false)]
    [InlineData(0, 7, 0, false, false)]
    [InlineData(1, 4, 0, false, false)]   // after the two wide characters and a space
    [InlineData(1, 12, 0, true, false)]
    [InlineData(2, 5, 0, false, false)]   // after a tab
    [InlineData(3, 69, 0, false, false)]  // far right: the sideways scroll kicks in
    [InlineData(3, 40, 0, true, false)]
    [InlineData(3, 69, 2, true, true)]    // scrolled, gutter and markers
    [InlineData(5, 4, 3, true, true)]
    [InlineData(4, 0, 4, false, true)]
    [InlineData(1, 12, 1, true, true)]
    public void CellOf_AgreesWithWhereRenderPutsTheCursor(int row, int col, int scrollRow, bool numbers, bool markers)
    {
        var area = new TextArea(Doc)
        {
            HasFocus = true,
            FocusKey = "a",
            CursorRow = row,
            CursorCol = col,
            ScrollRow = scrollRow,
            LineNumbers = numbers,
            GutterMarkers = markers ? new Dictionary<int, StyledText>() : null,
        };
        var region = new Region(3, 2, 30, 6);

        var cursor = RenderedCursor(area, region);
        var (c, r) = area.CellOf(row, col, region.Width);

        Assert.True(cursor is { Visible: true }, "cursor row is on screen in every case");
        Assert.Equal(region.Col + c, cursor!.Value.Col);
        Assert.Equal(region.Row + r, cursor.Value.Row);
    }

    [Fact]
    public void CellOf_ScrollRow_ShiftsRowsUp()
    {
        var area = new TextArea(Doc) { ScrollRow = 2 };
        Assert.Equal((0, 0), area.CellOf(2, 0, 30));
        Assert.Equal((0, 3), area.CellOf(5, 0, 30));
    }

    [Fact]
    public void CellOf_RowAboveTheViewport_IsNegative()
        => Assert.Equal(-1, new TextArea(Doc) { ScrollRow = 3 }.CellOf(2, 0, 30).Row);

    [Fact]
    public void CellOf_Gutter_ShiftsColumnsRight()
    {
        // 6 lines: one digit + a space; with markers, one more.
        Assert.Equal((2 + 3, 0), new TextArea(Doc) { LineNumbers = true }.CellOf(0, 3, 30));
        Assert.Equal((3 + 3, 0), new TextArea(Doc) { LineNumbers = true, GutterMarkers = new Dictionary<int, StyledText>() }.CellOf(0, 3, 30));
    }

    [Fact]
    public void CellOf_GutterGrowsWithTheLineCount()
    {
        var ten = Enumerable.Repeat("abc", 10).ToArray();
        Assert.Equal(3 + 1, new TextArea(ten) { LineNumbers = true }.CellOf(0, 1, 30).Col);
    }

    [Fact]
    public void CellOf_WideCharacters_CountTwoCells()
        => Assert.Equal(4 + 1, new TextArea(Doc).CellOf(1, 3, 30).Col); // "漢字" (4 cells) + " "

    [Fact]
    public void CellOf_UnfocusedAreaDoesNotScrollSideways()
    {
        var area = new TextArea(Doc) { CursorRow = 3, CursorCol = 69 };
        Assert.Equal(69, area.CellOf(3, 69, 30).Col);
        Assert.Equal(29, (area with { HasFocus = true }).CellOf(3, 69, 30).Col);
    }

    [Fact]
    public void CellOf_FocusedAreaScrollsSoTheCursorIsInTheLastColumn()
    {
        var area = new TextArea(Doc) { HasFocus = true, CursorRow = 3, CursorCol = 69 };
        Assert.Equal(29, area.CellOf(3, 69, 30).Col);
        // A word earlier on the same line moves with it.
        Assert.Equal(29 - 9, area.CellOf(3, 60, 30).Col);
    }

    [Fact]
    public void CellOf_AnotherLineThanTheCursors_UsesTheSameSideScroll()
    {
        var area = new TextArea(Doc) { HasFocus = true, CursorRow = 3, CursorCol = 69 };
        Assert.Equal(5 - 40, area.CellOf(0, 5, 30).Col);
    }

    [Fact]
    public void CellOf_ColumnPastTheEnd_IsTheCellAfterTheLastCharacter()
        => Assert.Equal(4, new TextArea(Doc).CellOf(5, 99, 30).Col);

    [Fact]
    public void CellOf_RowOutsideTheDocument_DoesNotThrow()
    {
        var area = new TextArea(Doc);
        Assert.Null(Record.Exception(() => area.CellOf(-3, 2, 30)));
        Assert.Null(Record.Exception(() => area.CellOf(99, 2, 30)));
        Assert.Equal(-3, area.CellOf(-3, 2, 30).Row);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    public void CellOf_AreaNarrowerThanItsGutter_DoesNotThrow(int width)
        => Assert.Null(Record.Exception(() => new TextArea(Doc) { LineNumbers = true, HasFocus = true }.CellOf(1, 5, width)));

    [Fact]
    public void LocateText_IsCellOfAtTheRegionsWidth()
    {
        var area = new TextArea(Doc) { LineNumbers = true, ScrollRow = 1 };
        Assert.Equal(area.CellOf(2, 3, 25), ((ITextLocator)area).LocateText(2, 3, new Region(9, 9, 25, 5)));
    }
}
