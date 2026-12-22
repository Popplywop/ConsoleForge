using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Widgets;

namespace ConsoleForge.Tests.Widgets;

/// <summary>Unit tests for <see cref="Table"/>.</summary>
public class TableTests
{
    private static IReadOnlyList<IReadOnlyList<string>> MakeRows(params string[][] rows) =>
        rows.Select(r => (IReadOnlyList<string>)r).ToArray();

    // ── Column width resolution ───────────────────────────────────────────────

    [Fact]
    public void Render_FixedColumns_ShowHeadersAndData()
    {
        var cols = new[]
        {
            new TableColumn("Name",   Width: 10),
            new TableColumn("Status", Width: 10),
        };
        var rows = MakeRows(["Alice", "Active"], ["Bob", "Idle"]);
        var table = new Table(cols, rows);

        var descriptor = ViewDescriptor.From(table, width: 30, height: 10);
        var plain = TestHelpers.StripAnsi(descriptor.Content);
        Assert.Contains("Name",   plain);
        Assert.Contains("Status", plain);
        Assert.Contains("Alice",  plain);
        Assert.Contains("Bob",    plain);
    }

    [Fact]
    public void Render_FlexColumns_FillAvailableWidth()
    {
        // Two flex columns in 40px: each should get ~20px
        var cols = new[] { new TableColumn("A"), new TableColumn("B") };
        var rows = MakeRows(["x", "y"]);
        var table = new Table(cols, rows, paddingLeft: 0, paddingRight: 0);

        // Just verify it renders without error and contains data
        var descriptor = ViewDescriptor.From(table, width: 40, height: 5);
        var plain = TestHelpers.StripAnsi(descriptor.Content);
        Assert.Contains("A", plain);
        Assert.Contains("B", plain);
        Assert.Contains("x", plain);
    }

    [Fact]
    public void Render_MixedColumns_FixedGetsExactWidth()
    {
        var cols = new[]
        {
            new TableColumn("Fixed", Width: 8),
            new TableColumn("Flex"),   // flex fills rest
        };
        var rows = MakeRows(["abc", "def"]);
        var table = new Table(cols, rows);

        var descriptor = ViewDescriptor.From(table, width: 40, height: 5);
        var plain = TestHelpers.StripAnsi(descriptor.Content);
        Assert.Contains("Fixed", plain);
        Assert.Contains("Flex",  plain);
    }

    // ── Header ────────────────────────────────────────────────────────────────

    [Fact]
    public void Render_HeaderAppears_OnFirstRow()
    {
        var cols = new[] { new TableColumn("ColHeader", Width: 15) };
        var table = new Table(cols, MakeRows(["data"]));

        var descriptor = ViewDescriptor.From(table, width: 30, height: 5);
        Assert.Contains("ColHeader", TestHelpers.StripAnsi(descriptor.Content));
    }

    [Fact]
    public void Render_EmptyRows_OnlyShowsHeader()
    {
        var cols = new[] { new TableColumn("OnlyHeader", Width: 15) };
        var table = new Table(cols, []);

        var descriptor = ViewDescriptor.From(table, width: 30, height: 5);
        Assert.Contains("OnlyHeader", TestHelpers.StripAnsi(descriptor.Content));
    }

    // ── Separator ─────────────────────────────────────────────────────────────

    [Fact]
    public void Render_WithSeparator_SeparatorAppearsInOutput()
    {
        var cols = new[]
        {
            new TableColumn("A", Width: 10),
            new TableColumn("B", Width: 10),
        };
        var table = new Table(cols, MakeRows(["x", "y"])) { Separator = '|' };

        var descriptor = ViewDescriptor.From(table, width: 30, height: 5);
        Assert.Contains("|", descriptor.Content);
    }

    [Fact]
    public void Render_NoSeparator_PipeNotInOutput()
    {
        var cols = new[]
        {
            new TableColumn("A", Width: 10),
            new TableColumn("B", Width: 10),
        };
        // Data rows that don't contain pipes
        var table = new Table(cols, MakeRows(["x", "y"]));

        var descriptor = ViewDescriptor.From(table, width: 30, height: 5);
        Assert.DoesNotContain("|", descriptor.Content);
    }

    // ── Selected row ──────────────────────────────────────────────────────────

    [Fact]
    public void Render_NoSelection_NegativeIndex_AllRowsNormal()
    {
        var cols = new[] { new TableColumn("Name", Width: 10) };
        var rows = MakeRows(["Alice"], ["Bob"]);
        var table = new Table(cols, rows, selectedIndex: -1);

        // No selection — just verify render is fine
        var descriptor = ViewDescriptor.From(table, width: 20, height: 5);
        Assert.Contains("Alice", descriptor.Content);
        Assert.Contains("Bob",   descriptor.Content);
    }

    [Fact]
    public void Render_SelectedRow_AppearInOutput()
    {
        var cols = new[] { new TableColumn("Name", Width: 15) };
        var rows = MakeRows(["Alice"], ["Bob"], ["Charlie"]);
        var table = new Table(cols, rows, selectedIndex: 1);

        var descriptor = ViewDescriptor.From(table, width: 30, height: 10);
        Assert.Contains("Bob", TestHelpers.StripAnsi(descriptor.Content));
    }

    // ── Data truncation ───────────────────────────────────────────────────────

    [Fact]
    public void Render_DataExceedsColumnWidth_IsTruncated()
    {
        var cols = new[] { new TableColumn("Name", Width: 5) };
        var rows = MakeRows(["VeryLongName"]);
        var table = new Table(cols, rows, paddingLeft: 0, paddingRight: 0);

        var descriptor = ViewDescriptor.From(table, width: 10, height: 5);
        Assert.DoesNotContain("VeryLongName", TestHelpers.StripAnsi(descriptor.Content));
    }

    // ── Missing cells ─────────────────────────────────────────────────────────

    [Fact]
    public void Render_RowWithFewerCells_DoesNotThrow()
    {
        var cols = new[]
        {
            new TableColumn("A", Width: 10),
            new TableColumn("B", Width: 10),
            new TableColumn("C", Width: 10),
        };
        var rows = MakeRows(["only one cell"]); // missing B and C
        var table = new Table(cols, rows);

        var ex = Record.Exception(() => ViewDescriptor.From(table, width: 40, height: 5));
        Assert.Null(ex);
    }

    // ── Render clipping ───────────────────────────────────────────────────────

    [Fact]
    public void Render_MoreRowsThanHeight_CutsOff()
    {
        var cols = new[] { new TableColumn("Name", Width: 10) };
        var rows = Enumerable.Range(1, 20).Select(i => (IReadOnlyList<string>)[$"row{i}"]).ToArray();
        var table = new Table(cols, rows);

        // Height 4: 1 header + 3 data rows max
        var descriptor = ViewDescriptor.From(table, width: 20, height: 4);
        Assert.DoesNotContain("row4",  descriptor.Content);
        Assert.DoesNotContain("row20", descriptor.Content);
    }

    // ── Empty column list ─────────────────────────────────────────────────────

    [Fact]
    public void Render_EmptyColumns_DoesNotThrow()
    {
        var table = new Table([], []);
        var ex = Record.Exception(() => ViewDescriptor.From(table, width: 40, height: 5));
        Assert.Null(ex);
    }

    // ── TableSelectionChangedMsg ──────────────────────────────────────────────

    [Fact]
    public void TableSelectionChangedMsg_HoldsSourceAndIndex()
    {
        var cols = new[] { new TableColumn("A", Width: 10) };
        var table = new Table(cols, MakeRows(["x"]));
        var msg = new TableSelectionChangedMsg(table, 0);

        Assert.Same(table, msg.Source);
        Assert.Equal(0, msg.NewIndex);
    }

    // ── Scroll offset past the end ────────────────────────────────────────────

    [Fact]
    public void ScrollOffsetPastTheEnd_ShowsTheLastRows()
    {
        var table = new Table([new TableColumn("H", 4)], [["r0"], ["r1"], ["r2"], ["r3"]], scrollOffset: 10);
        var sim = new ConsoleForge.Tests.Rendering.TerminalSim(8, 3);
        sim.Apply(new Renderer().Render(table, 8, 3, Theme.Dark, ColorProfile.TrueColor).Content);
        Assert.Contains("r2", sim.Lines[1]);
        Assert.Contains("r3", sim.Lines[2]);
    }

    // ── Focus: opt-in through FocusKey ───────────────────────────────────────

    private static Table Grid(int selected = 1, int column = -1) => new(
        [new TableColumn("A", 6), new TableColumn("B", 6), new TableColumn("C", 6)],
        MakeRows(["a0", "b0", "c0"], ["a1", "b1", "c1"], ["a2", "b2", "c2"]), selected)
    { SelectedColumn = column };

    // The frame as the terminal receives it, under a theme whose FocusedStyle is not empty.
    private static string Writes(Table table)
    {
        var layout = LayoutEngine.Resolve(table, 20, 6);
        var ctx = new RenderContext(new Region(0, 0, 20, 6), Theme.Dark, ColorProfile.TrueColor, layout);
        table.Render(ctx);
        return ctx.ToAnsiFrame();
    }

    private static KeyMsg Key(ConsoleKey key, bool ctrl = false) => new(key, null, Ctrl: ctrl);

    [Fact]
    public void KeylessTable_IsNotACollectedFocusTarget()
    {
        var table = Grid();
        Assert.Empty(FocusManager.CollectFocusKeys(table));
        Assert.Null(table.FocusKey);
        Assert.False(table.HasFocus);
    }

    [Fact]
    public void KeyedTable_JoinsTheFocusOrder()
    {
        var root = new Container(Axis.Vertical,
            [new TextInput { FocusKey = "q", Height = SizeConstraint.Fixed(1) }, Grid() with { FocusKey = "grid" }]);
        Assert.Equal<string>(["q", "grid"], FocusManager.CollectFocusKeys(root));
    }

    [Fact]
    public void Render_Keyless_IgnoresHasFocus_DrawingAsItAlwaysDid()
    {
        // HasFocus without a key can only be a hand-built value; it must not change a frame.
        Assert.Equal(Writes(Grid()), Writes(Grid() with { HasFocus = true }));
    }

    [Fact]
    public void Render_KeyedButUnfocused_DrawsTheSelectedRowDimmerThanAKeylessTableDoes()
    {
        var keyless = Writes(Grid());
        var unfocused = Writes(Grid() with { FocusKey = "grid" });

        // A keyless table has no focus to lack, so its row is at full strength; a keyed one
        // that is not focused is the inactive window.
        Assert.NotEqual(keyless, unfocused);
        Assert.Equal(TestHelpers.StripAnsi(keyless), TestHelpers.StripAnsi(unfocused));
        Assert.Equal(keyless, Writes(Grid() with { FocusKey = "grid", HasFocus = true }));
    }

    [Fact]
    public void Render_KeyedAndFocused_DrawsTheSelectedRowInTheFocusedStyle()
    {
        var plain = Writes(Grid() with { FocusKey = "grid" });
        var focused = Writes(Grid() with { FocusKey = "grid", HasFocus = true });

        Assert.NotEqual(plain, focused);
        // Same text, only styled differently.
        Assert.Equal(TestHelpers.StripAnsi(plain), TestHelpers.StripAnsi(focused));
    }

    [Fact]
    public void WithFocus_SetsBoth_AndReturnsTheSameInstanceWhenUnchanged()
    {
        var table = Grid();
        var bound = Assert.IsType<Table>(table.WithFocus("grid", true));
        Assert.Equal(("grid", true), (bound.FocusKey, bound.HasFocus));
        Assert.Equal(table with { FocusKey = "grid", HasFocus = true }, bound);
        Assert.Same(bound, bound.WithFocus("grid", true));
    }

    // ── Update: delegates to TableState ──────────────────────────────────────

    [Theory]
    [InlineData(ConsoleKey.DownArrow, 2, 1)]
    [InlineData(ConsoleKey.UpArrow, 0, 1)]
    public void Update_VerticalKeys_MoveTheSelectedRow(ConsoleKey key, int row, int column)
    {
        var (next, cmd) = Grid(selected: 1, column: column).Update(Key(key));

        var table = Assert.IsType<Table>(next);
        Assert.Equal(row, table.SelectedIndex);
        Assert.Equal(column, table.SelectedColumn);
        Assert.Null(cmd);
    }

    [Fact]
    public void Update_AgreesWithTableState_ForEveryNavigationKey()
    {
        ConsoleKey[] keys = [ConsoleKey.UpArrow, ConsoleKey.DownArrow, ConsoleKey.LeftArrow, ConsoleKey.RightArrow,
                             ConsoleKey.Home, ConsoleKey.End];
        foreach (var key in keys)
            foreach (var ctrl in new[] { false, true })
            {
                var table = Grid(selected: 1, column: 1);
                var expected = new TableState(3, 3, 1, 1).HandleKey(Key(key, ctrl));

                var (next, _) = table.Update(Key(key, ctrl));

                var after = Assert.IsType<Table>(next);
                Assert.Equal((expected.SelectedIndex, expected.SelectedColumn, expected.ScrollOffset, expected.ColumnOffset),
                    (after.SelectedIndex, after.SelectedColumn, after.ScrollOffset, after.ColumnOffset));
            }
    }

    [Fact]
    public void Update_RightArrow_MovesTheCellCursor()
    {
        var (next, _) = Grid(column: 0).Update(Key(ConsoleKey.RightArrow));
        Assert.Equal(1, ((Table)next).SelectedColumn);
    }

    [Fact]
    public void Update_KeyThatMovesNothing_ReturnsTheSameInstance()
    {
        var table = Grid(selected: 0, column: 0);
        Assert.Same(table, table.Update(Key(ConsoleKey.UpArrow)).Next);
        Assert.Same(table, table.Update(Key(ConsoleKey.Tab)).Next);
        Assert.Same(table, table.Update(Key(ConsoleKey.Enter)).Next);
        Assert.Same(table, table.Update(Key(ConsoleKey.PageDown)).Next); // no viewport known
    }

    [Fact]
    public void Update_WithoutACellCursor_LeavesColumnsAlone()
    {
        // SelectedColumn -1 means "draw no cursor cell"; moving sideways must not turn one on.
        var table = Grid(selected: 1, column: -1);
        Assert.Same(table, table.Update(Key(ConsoleKey.RightArrow)).Next);
        Assert.Same(table, table.Update(Key(ConsoleKey.End)).Next);

        var down = (Table)table.Update(Key(ConsoleKey.DownArrow)).Next;
        Assert.Equal((2, -1), (down.SelectedIndex, down.SelectedColumn));
    }

    [Fact]
    public void Update_WithNothingSelected_FirstVerticalKeySelectsTheFirstRow()
    {
        var none = Grid(selected: -1);
        Assert.Equal(0, ((Table)none.Update(Key(ConsoleKey.DownArrow)).Next).SelectedIndex);
        Assert.Equal(0, ((Table)none.Update(Key(ConsoleKey.UpArrow)).Next).SelectedIndex);
    }

    [Fact]
    public void Update_EmptyTable_ReturnsTheSameInstance()
    {
        var table = new Table([new TableColumn("A", 4)], []);
        Assert.Same(table, table.Update(Key(ConsoleKey.DownArrow)).Next);
        Assert.Same(table, table.Update(Key(ConsoleKey.RightArrow)).Next);
    }
}
