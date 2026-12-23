using ConsoleForge.Core;

namespace ConsoleForge.Tests.Core;

public class TableStateTests
{
    private static KeyMsg Key(ConsoleKey k, bool ctrl = false) => new(k, null, Ctrl: ctrl);

    // Five columns of 10 in a viewport of 25: two and a half fit.
    private static TableState Wide(int selectedColumn = 0, int offset = 0, int gap = 0) =>
        new TableState(100, 5, selectedColumn: selectedColumn, columnOffset: offset, viewportHeight: 10, viewportWidth: 25)
            .WithColumnWidths([10, 10, 10, 10, 10], gap);

    [Fact]
    public void NoRow_IsKept_AndDownOrUpSelectsTheFirstRow()
    {
        var s = new TableState(10, 3, selectedIndex: -1, viewportHeight: 5);
        Assert.Equal(-1, s.SelectedIndex);
        Assert.Equal(-1, s.WithRowCount(20).SelectedIndex);
        Assert.Equal(0, s.HandleKey(Key(ConsoleKey.DownArrow)).SelectedIndex);
        Assert.Equal(0, s.HandleKey(Key(ConsoleKey.UpArrow)).SelectedIndex);
        Assert.Equal(9, s.HandleKey(Key(ConsoleKey.End, ctrl: true)).SelectedIndex);
    }

    // ── Invariants ────────────────────────────────────────────────────────────

    [Fact]
    public void Cursor_ClampsIntoRange()
    {
        var s = new TableState(5, 3, selectedIndex: 99, selectedColumn: 99);
        Assert.Equal((4, 2), s.SelectedCell);
        // A negative row is "no row" (-1) since 0.12; a negative column still clamps.
        s = new TableState(5, 3, selectedIndex: -2, selectedColumn: -2);
        Assert.Equal((-1, 0), s.SelectedCell);
    }

    [Fact]
    public void NoRowsOrNoColumns_IsEmpty()
    {
        Assert.True(new TableState().IsEmpty);
        Assert.True(new TableState(0, 4).IsEmpty);
        Assert.True(new TableState(4, 0).IsEmpty);
        Assert.False(new TableState(1, 1).IsEmpty);
    }

    [Fact]
    public void ShrinkingColumns_PullsCursorAndOffsetBack()
    {
        var s = Wide(selectedColumn: 4).WithColumnCount(2);
        Assert.Equal(1, s.SelectedColumn);
        Assert.True(s.ColumnOffset <= 1);
    }

    [Fact]
    public void ShrinkingRows_PullsSelectionBack()
    {
        var s = Wide().MoveTo(90, 0).WithRowCount(5);
        Assert.Equal(4, s.SelectedIndex);
    }

    // ── Rows delegate to ListState ────────────────────────────────────────────

    [Fact]
    public void UpDownPageHome_MatchListState()
    {
        var table = new TableState(100, 5, viewportHeight: 10, viewportWidth: 80);
        var list = new ListState(100, viewportHeight: 10);
        foreach (var k in new[] { ConsoleKey.DownArrow, ConsoleKey.PageDown, ConsoleKey.PageDown, ConsoleKey.UpArrow, ConsoleKey.PageUp })
        {
            table = table.HandleKey(Key(k));
            list = list.HandleKey(Key(k));
            Assert.Equal(list.SelectedIndex, table.SelectedIndex);
            Assert.Equal(list.ScrollOffset, table.ScrollOffset);
        }
    }

    [Fact]
    public void PageKeys_DoNothingWithoutViewport()
    {
        var s = new TableState(100, 5);
        Assert.Same(s, s.HandleKey(Key(ConsoleKey.PageDown)));
    }

    [Fact]
    public void CtrlHomeEnd_GoToFirstAndLastRow_KeepingTheColumn()
    {
        var s = Wide(selectedColumn: 2);
        var end = s.HandleKey(Key(ConsoleKey.End, ctrl: true));
        Assert.Equal((99, 2), end.SelectedCell);
        Assert.Equal(90, end.ScrollOffset);
        Assert.Equal((0, 2), end.HandleKey(Key(ConsoleKey.Home, ctrl: true)).SelectedCell);
    }

    // ── Columns ───────────────────────────────────────────────────────────────

    [Fact]
    public void LeftRightHomeEnd_MoveTheColumn()
    {
        var s = Wide();
        s = s.HandleKey(Key(ConsoleKey.RightArrow));
        Assert.Equal(1, s.SelectedColumn);
        Assert.Equal(4, s.HandleKey(Key(ConsoleKey.End)).SelectedColumn);
        Assert.Equal(0, s.HandleKey(Key(ConsoleKey.Home)).SelectedColumn);
        Assert.Equal(0, s.HandleKey(Key(ConsoleKey.LeftArrow)).SelectedColumn);
    }

    [Fact]
    public void MovesThatChangeNothing_ReturnTheSameInstance()
    {
        var s = Wide();
        Assert.Same(s, s.HandleKey(Key(ConsoleKey.LeftArrow)));
        Assert.Same(s, s.HandleKey(Key(ConsoleKey.UpArrow)));
        Assert.Same(s, s.HandleKey(Key(ConsoleKey.Tab)));
        Assert.Same(s, s.HandleKey(Key(ConsoleKey.A)));
    }

    [Fact]
    public void Right_ScrollsTheMinimumToShowTheColumnInFull()
    {
        // Viewport 25: columns 0 and 1 fit (20). Column 2 ends at 30, so the offset moves to 1.
        var s = Wide();
        s = s.HandleKey(Key(ConsoleKey.RightArrow));
        Assert.Equal(0, s.ColumnOffset);
        s = s.HandleKey(Key(ConsoleKey.RightArrow));
        Assert.Equal((2, 1), (s.SelectedColumn, s.ColumnOffset));
    }

    [Fact]
    public void Left_ScrollsBackWhenTheCursorLeavesTheEdge()
    {
        var s = Wide(selectedColumn: 4);
        Assert.Equal(3, s.ColumnOffset); // 3,4 fit; nothing blank to the right
        s = s.HandleKey(Key(ConsoleKey.LeftArrow));
        Assert.Equal(3, s.SelectedColumn);
        Assert.Equal(3, s.ColumnOffset);
        s = s.HandleKey(Key(ConsoleKey.LeftArrow));
        Assert.Equal((2, 2), (s.SelectedColumn, s.ColumnOffset));
    }

    [Fact]
    public void Offset_NeverLeavesBlankSpaceAfterTheLastColumn()
    {
        Assert.Equal(3, Wide(selectedColumn: 4, offset: 4).ColumnOffset);
    }

    [Fact]
    public void Gap_CountsTowardsWhatFits()
    {
        // 10 + 1 + 10 = 21 fits in 21, 10 + 1 + 10 + 1 + 10 does not.
        var s = new TableState(1, 3, viewportWidth: 21).WithColumnWidths([10, 10, 10], gap: 1);
        Assert.Equal(0, s.MoveColumnTo(1).ColumnOffset);
        Assert.Equal(1, s.MoveColumnTo(2).ColumnOffset);
    }

    [Fact]
    public void AColumnWiderThanTheViewport_GetsTheOffsetToItself()
    {
        var s = new TableState(1, 3, viewportWidth: 8).WithColumnWidths([5, 20, 5]);
        Assert.Equal(1, s.MoveColumnTo(1).ColumnOffset);
        Assert.Equal(2, s.MoveColumnTo(2).ColumnOffset);
    }

    [Fact]
    public void UnknownWidths_MoveLeftExactly_AndLeaveRightToTheWidget()
    {
        var s = new TableState(10, 5, selectedColumn: 3, columnOffset: 2, viewportWidth: 25);
        Assert.Equal(2, s.ColumnOffset);
        Assert.Equal(1, s.MoveColumnTo(1).ColumnOffset);
        Assert.Equal(4, s.MoveColumnTo(4).SelectedColumn);
    }

    [Fact]
    public void WidthsOfTheWrongLength_AreIgnored()
    {
        var s = new TableState(10, 5, viewportWidth: 25).WithColumnWidths([10, 10]);
        Assert.Equal(0, s.MoveColumnTo(4).ColumnOffset);
    }

    [Fact]
    public void ResizingTheViewport_ReScrollsToKeepTheCellVisible()
    {
        var s = Wide(selectedColumn: 2); // offset 1
        var narrow = s.WithViewport(10, 10);
        Assert.Equal(2, narrow.ColumnOffset);
        var wide = s.WithViewport(10, 100);
        Assert.Equal(0, wide.ColumnOffset);
        Assert.Same(s, s.WithViewport(10, 25));
    }

    [Fact]
    public void With_IsOrderIndependent()
    {
        var s = Wide();
        var a = s with { SelectedColumn = 4, ColumnCount = 3 };
        var b = s with { ColumnCount = 3, SelectedColumn = 4 };
        Assert.Equal(2, a.SelectedColumn);
        Assert.Equal(2, b.SelectedColumn);
    }

    [Fact]
    public void TheCursor_IsAlwaysFullyVisible_WhateverTheSequence()
    {
        var s = Wide();
        var keys = new[] { ConsoleKey.RightArrow, ConsoleKey.RightArrow, ConsoleKey.End, ConsoleKey.LeftArrow,
                           ConsoleKey.Home, ConsoleKey.RightArrow, ConsoleKey.DownArrow, ConsoleKey.PageDown };
        foreach (var k in keys)
        {
            s = s.HandleKey(Key(k));
            Assert.True(s.ColumnOffset <= s.SelectedColumn);
            int span = (s.SelectedColumn - s.ColumnOffset + 1) * 10;
            Assert.True(span <= 25, $"{k}: columns {s.ColumnOffset}..{s.SelectedColumn} need {span}");
        }
    }
}
