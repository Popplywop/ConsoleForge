using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Testing;
using ConsoleForge.Widgets;

namespace ConsoleForge.Tests.Widgets;

/// <summary>
/// <see cref="Table"/> past its region's width: <see cref="Table.ColumnOffset"/>, the cell
/// cursor, the edge markers, and columns sized to content.
/// </summary>
public class TableColumnsTests
{
    private static TableColumn[] Fixed(int count, int width = 6) =>
        [.. Enumerable.Range(0, count).Select(i => new TableColumn($"C{i}", width))];

    private static IReadOnlyList<IReadOnlyList<string>> Rows(int rows, int columns) =>
        [.. Enumerable.Range(0, rows).Select(r => (IReadOnlyList<string>)[.. Enumerable.Range(0, columns).Select(c => $"{r}.{c}")])];

    private static ScreenSnapshot Draw(IWidget widget, int width = 20, int height = 4)
    {
        var terminal = new VirtualTerminal(width, height);
        var renderer = new Renderer();
        renderer.Render(widget, width, height, Theme.Dark, ColorProfile.TrueColor);
        renderer.Flush(terminal);
        return terminal.Snapshot();
    }

    private static string Line(ScreenSnapshot screen, int row, int width = 20) =>
        string.Concat(Enumerable.Range(0, width).Select(c => screen[row, c].Grapheme ?? " "));

    // ── Offset ────────────────────────────────────────────────────────────────

    [Fact]
    public void ColumnOffset_StartsDrawingAtThatColumn()
    {
        var table = new Table(Fixed(6), Rows(2, 6)) { ColumnOffset = 2 };
        var screen = Draw(table);
        Assert.Contains("C2", Line(screen, 0));
        Assert.DoesNotContain("C0", Line(screen, 0));
        Assert.Contains("0.2", Line(screen, 1));
        Assert.DoesNotContain("0.1", Line(screen, 1));
    }

    [Fact]
    public void ColumnOffset_PastTheLastUsefulOne_IsClamped()
    {
        // Six columns of 6 in 20: columns 3..5 (18) are the last that fill the region.
        var screen = Draw(new Table(Fixed(6), Rows(1, 6)) { ColumnOffset = 5 });
        Assert.Contains("C3", Line(screen, 0));
        Assert.Contains("C5", Line(screen, 0));
    }

    [Fact]
    public void ColumnOffsetZero_NoCursor_DrawsAsBefore()
    {
        var plain = Draw(new Table(Fixed(6), Rows(2, 6), selectedIndex: 0));
        var line = Line(plain, 0);
        Assert.DoesNotContain("‹", line);
        Assert.DoesNotContain("›", line);
        Assert.Equal(" C0   ", line[..6]);
    }

    [Fact]
    public void ACutColumn_IsClippedAtTheRegionEdge()
    {
        // 20 wide: three columns whole (18) and 2 columns of the fourth.
        var screen = Draw(new Table(Fixed(6), Rows(1, 6)));
        Assert.Equal(" 0", Line(screen, 1)[18..20]);
    }

    // ── Cell cursor ───────────────────────────────────────────────────────────

    [Fact]
    public void TheCursorCell_IsDrawnDifferentlyFromItsRow()
    {
        var screen = Draw(new Table(Fixed(3), Rows(2, 3), selectedIndex: 1) { SelectedColumn = 1 });
        var row = screen[2, 1].Style.Attributes;       // a cell of the selected row
        var cell = screen[2, 7].Style.Attributes;      // "1.1" in the cursor column
        Assert.False(row.HasFlag(CellAttributes.Inverse));
        Assert.False(cell.HasFlag(CellAttributes.Inverse));
        Assert.True(cell.HasFlag(CellAttributes.Bold));
        // Both are backgrounds; the cell's is the brighter step.
        Assert.Equal(CellColor.FromRgb(0x2E, 0x3B, 0x52), screen[2, 1].Style.Background); // the row
        Assert.Equal(CellColor.FromRgb(0x45, 0x5B, 0x80), screen[2, 7].Style.Background); // the cell
        Assert.Equal("1", screen[2, 7].Grapheme);
    }

    [Fact]
    public void NoSelectedRow_NoCursorCell()
    {
        var screen = Draw(new Table(Fixed(3), Rows(2, 3), selectedIndex: -1) { SelectedColumn = 1 });
        Assert.False(screen[1, 7].Style.Attributes.HasFlag(CellAttributes.Bold));
    }

    [Fact]
    public void ASelectedColumnOutsideTheOffset_IsScrolledIntoView()
    {
        var table = new Table(Fixed(6), Rows(1, 6), selectedIndex: 0) { SelectedColumn = 5, ColumnOffset = 0 };
        Assert.Contains("0.5", Line(Draw(table), 1));
        var left = new Table(Fixed(6), Rows(1, 6), selectedIndex: 0) { SelectedColumn = 1, ColumnOffset = 3 };
        Assert.Contains("0.1", Line(Draw(left), 1));
    }

    // ── State ─────────────────────────────────────────────────────────────────

    [Fact]
    public void BuiltFromAState_ShowsItsCellAndScroll()
    {
        var state = new TableState(50, 6, selectedIndex: 30, selectedColumn: 5, viewportHeight: 3, viewportWidth: 20)
            .WithColumnWidths([6, 6, 6, 6, 6, 6]);
        var table = new Table(Fixed(6), Rows(50, 6), state);

        Assert.Equal(30, table.SelectedIndex);
        Assert.Equal(5, table.SelectedColumn);
        Assert.Equal(state.ScrollOffset, table.ScrollOffset);
        Assert.Equal(state.ColumnOffset, table.ColumnOffset);

        var screen = Draw(table);
        Assert.Contains("30.5", Line(screen, 3));
    }

    [Fact]
    public void WidgetAndState_AgreeOnTheOffset()
    {
        // The widget re-derives the offset from the same rule, so a state that knows the
        // widths and the widget drawing it never disagree.
        var columns = Fixed(8);
        var state = new TableState(1, 8, viewportWidth: 20).WithColumnWidths([6, 6, 6, 6, 6, 6, 6, 6], gap: 1);
        for (var c = 0; c < 8; c++)
        {
            state = state.MoveColumnTo(c);
            var table = new Table(columns, Rows(1, 8), state) { Separator = '|' };
            var line = Line(Draw(table), 1);
            Assert.Contains($"0.{c}", line);
        }
    }

    [Fact]
    public void AnEmptyState_ShowsNoCursor()
    {
        var table = new Table(Fixed(3), Rows(0, 3), new TableState());
        Assert.Equal(-1, table.SelectedIndex);
        Assert.Equal(-1, table.SelectedColumn);
    }

    // ── Markers ───────────────────────────────────────────────────────────────

    [Fact]
    public void Markers_ShowColumnsOutOnEitherSide()
    {
        var mid = Line(Draw(new Table(Fixed(8), Rows(1, 8)) { ColumnOffset = 2 }), 0);
        Assert.Equal('‹', mid[0]);
        Assert.Equal('›', mid[19]);

        var last = Line(Draw(new Table(Fixed(8), Rows(1, 8)) { ColumnOffset = 8 }), 0);
        Assert.Equal('‹', last[0]);
        Assert.DoesNotContain("›", last);

        var first = Line(Draw(new Table(Fixed(8), Rows(1, 8), selectedIndex: 0) { SelectedColumn = 0 }), 0);
        Assert.DoesNotContain("‹", first);
        Assert.Equal('›', first[19]);
    }

    [Fact]
    public void Markers_CanBeTurnedOff()
    {
        var line = Line(Draw(new Table(Fixed(8), Rows(1, 8)) { ColumnOffset = 2, ColumnMarkers = false }), 0);
        Assert.DoesNotContain("‹", line);
        Assert.DoesNotContain("›", line);
    }

    [Fact]
    public void ATableThatFits_ShowsNoMarkers()
    {
        var line = Line(Draw(new Table(Fixed(3), Rows(1, 3), selectedIndex: 0) { SelectedColumn = 1 }), 0);
        Assert.DoesNotContain("›", line);
        Assert.DoesNotContain("‹", line);
    }

    // ── Auto width ────────────────────────────────────────────────────────────

    [Fact]
    public void AutoColumn_FitsTheWidestVisibleCellAndHeader()
    {
        var columns = new[] { TableColumn.Auto("Name"), new TableColumn("X", 4) };
        var rows = new IReadOnlyList<string>[] { ["ab", "1"], ["abcdefgh", "2"] };
        var line = Line(Draw(new Table(columns, rows) { Separator = '|' }), 1);
        // 8 chars + 1 padding each side = 10, then the separator.
        Assert.Equal('|', line[10]);
    }

    [Fact]
    public void AutoColumn_IsCappedAtMaxWidth()
    {
        var columns = new[] { TableColumn.Auto("Name", maxWidth: 6), new TableColumn("X", 4) };
        var rows = new IReadOnlyList<string>[] { ["a very long cell value", "1"] };
        var line = Line(Draw(new Table(columns, rows) { Separator = '|' }), 1);
        Assert.Equal('|', line[6]);
        Assert.Equal(" a ve |", line[..7]);
    }

    [Fact]
    public void AutoColumn_MeasuresOnlyTheRowsInView()
    {
        // The widest cell is 90,000 rows away: reading it would be the 100k-row scan.
        var rows = new IReadOnlyList<string>[100_000];
        for (var i = 0; i < rows.Length; i++) rows[i] = [i == 90_000 ? "xxxxxxxxxxxxxxx" : "a"];
        var table = new Table([TableColumn.Auto("H", 40)], rows) { Separator = '|' };
        var screen = Draw(table, width: 20, height: 4);
        Assert.Equal(" a ", Line(screen, 1)[..3]);
        Assert.DoesNotContain("x", Line(screen, 1));
    }

    [Fact]
    public void AutoAndFlexColumns_ShareTheRest()
    {
        var columns = new[] { TableColumn.Auto("ab"), new TableColumn("F") };
        var rows = new IReadOnlyList<string>[] { ["abc", "1"] };
        var line = Line(Draw(new Table(columns, rows) { Separator = '|' }), 1);
        Assert.Equal('|', line[5]); // "abc" + padding
    }
}
