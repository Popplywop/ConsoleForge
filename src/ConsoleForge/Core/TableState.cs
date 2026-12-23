namespace ConsoleForge.Core;

/// <summary>
/// A table's cell cursor and scroll as a pure value: the row and column counts, the selected
/// cell, the first visible row and column, the viewport, and one function from a
/// <see cref="KeyMsg"/> to the next state.
/// </summary>
/// <remarks>
/// <para>
/// Rows are a <see cref="ListState"/> — one copy of the rules for clamping, paging and
/// keeping the selection in view. Columns add the same rules sideways, measured in columns
/// rather than cells: <see cref="ColumnOffset"/> is the index of the first visible column,
/// and whether a column <em>fits</em> depends on its width, so the state takes the widths
/// (<see cref="ColumnWidths"/>) and the viewport width (<see cref="ViewportWidth"/>).
/// </para>
/// <code>
/// sealed record Model(TableState Grid, IReadOnlyList&lt;TableColumn&gt; Columns, IReadOnlyList&lt;IReadOnlyList&lt;string&gt;&gt; Rows) : IModel
/// {
///     public Step Update(IMsg msg) => msg switch
///     {
///         // Give the table a FocusKey and its region arrives here, header row included.
///         RegionChangedMsg { FocusKey: "grid" } r => (this with { Grid = Grid.WithViewport(r.Region.Height - 1, r.Region.Width) }, null),
///         KeyMsg k                                 => (this with { Grid = Grid.HandleKey(k) }, null),
///         _                                        => (this, null),
///     };
///     // View: new Table(Columns, Rows, Grid) { FocusKey = "grid" }
/// }
/// </code>
/// <para>
/// Like <see cref="ListState"/> it holds the <em>sizes</em> of the data, never the data, so
/// the model keeps its rows however it likes and reads the selected cell with
/// <see cref="SelectedCell"/>.
/// </para>
/// <para>
/// Widths are optional. Without them (or with a width count that does not match
/// <see cref="ColumnCount"/>) the state cannot know how many columns fit, so scrolling right
/// is left to <c>Table</c>, which slides the offset at render time to show the selected
/// column; moving left is always exact. Give it widths — fixed
/// <c>TableColumn.Width</c>s, or ones the model measured once in <c>Update</c> — and the
/// state and the widget agree on the offset at all times.
/// </para>
/// <para>Bindings handled by <see cref="HandleKey"/>:</para>
/// <list type="table">
///   <item><term>Up / Down</term><description>move one row</description></item>
///   <item><term>PageUp / PageDown</term><description>move one viewport of rows, or nothing when the viewport is unknown</description></item>
///   <item><term>Left / Right</term><description>move one column</description></item>
///   <item><term>Home / End</term><description>first, last column of the row (as in a spreadsheet)</description></item>
///   <item><term>Ctrl+Home / Ctrl+End</term><description>first, last row, keeping the column</description></item>
/// </list>
/// <para>
/// Tab and Shift+Tab are not handled: they move focus between widgets. Enter is not handled
/// either; what a cell means belongs to the model.
/// </para>
/// </remarks>
public sealed record TableState
{
    private readonly ListState _rows = new();
    private readonly int _columnCount;
    private readonly int _selectedColumn;
    private readonly int _columnOffset;
    private readonly int _viewportWidth;
    private readonly IReadOnlyList<int>? _columnWidths;
    private readonly int _columnGap;

    /// <summary>Number of data rows. Never negative. Changing it pulls the selection and scroll back into range.</summary>
    public int RowCount
    {
        get => _rows.Count;
        init => _rows = _rows with { Count = value };
    }

    /// <summary>
    /// Selected row, within <c>[0, RowCount - 1]</c>; 0 for an empty table (see <see cref="IsEmpty"/>);
    /// -1 for no row, as <see cref="ListState.SelectedIndex"/>, which Up or Down turns into the first.
    /// </summary>
    public int SelectedIndex
    {
        get => _rows.SelectedIndex;
        init => _rows = _rows with { SelectedIndex = value };
    }

    /// <summary>Index of the first visible data row. Maintained whenever <see cref="ViewportHeight"/> is known.</summary>
    public int ScrollOffset
    {
        get => _rows.ScrollOffset;
        init => _rows = _rows with { ScrollOffset = value };
    }

    /// <summary>Number of data rows visible at once (the header excluded). 0 means not yet known.</summary>
    public int ViewportHeight
    {
        get => _rows.ViewportHeight;
        init => _rows = _rows with { ViewportHeight = value };
    }

    /// <summary>Number of columns. Never negative. Changing it pulls the column cursor and offset back into range.</summary>
    public int ColumnCount
    {
        get => _columnCount;
        init => (_columnCount, _selectedColumn, _columnOffset) = NormalizeColumns(value, _selectedColumn, _columnOffset, _viewportWidth, _columnWidths, _columnGap);
    }

    /// <summary>Selected column, within <c>[0, ColumnCount - 1]</c>; 0 when there are no columns.</summary>
    public int SelectedColumn
    {
        get => _selectedColumn;
        init => (_columnCount, _selectedColumn, _columnOffset) = NormalizeColumns(_columnCount, value, _columnOffset, _viewportWidth, _columnWidths, _columnGap);
    }

    /// <summary>
    /// Index of the first visible column. Kept so the selected column is fully inside the
    /// viewport whenever <see cref="ColumnWidths"/> and <see cref="ViewportWidth"/> are known.
    /// </summary>
    public int ColumnOffset
    {
        get => _columnOffset;
        init => (_columnCount, _selectedColumn, _columnOffset) = NormalizeColumns(_columnCount, _selectedColumn, value, _viewportWidth, _columnWidths, _columnGap);
    }

    /// <summary>Width of the table's region in terminal columns. 0 means not yet known.</summary>
    public int ViewportWidth
    {
        get => _viewportWidth;
        init
        {
            _viewportWidth = Math.Max(0, value);
            (_columnCount, _selectedColumn, _columnOffset) = NormalizeColumns(_columnCount, _selectedColumn, _columnOffset, _viewportWidth, _columnWidths, _columnGap);
        }
    }

    /// <summary>
    /// On-screen width of every column, padding included (the unit of
    /// <c>TableColumn.Width</c>), or <c>null</c> when not known. Used only when its length
    /// equals <see cref="ColumnCount"/>.
    /// </summary>
    public IReadOnlyList<int>? ColumnWidths
    {
        get => _columnWidths;
        init
        {
            _columnWidths = value;
            (_columnCount, _selectedColumn, _columnOffset) = NormalizeColumns(_columnCount, _selectedColumn, _columnOffset, _viewportWidth, _columnWidths, _columnGap);
        }
    }

    /// <summary>Width of the separator between columns: 1 when the table draws a <c>Separator</c>, else 0.</summary>
    public int ColumnGap
    {
        get => _columnGap;
        init
        {
            _columnGap = Math.Max(0, value);
            (_columnCount, _selectedColumn, _columnOffset) = NormalizeColumns(_columnCount, _selectedColumn, _columnOffset, _viewportWidth, _columnWidths, _columnGap);
        }
    }

    /// <summary>An empty table: nothing to select, nothing to scroll.</summary>
    public TableState() { }

    /// <summary>
    /// A table of <paramref name="rowCount"/> rows and <paramref name="columnCount"/> columns.
    /// Every argument is reconciled against the others, so no combination yields a broken state.
    /// </summary>
    /// <param name="rowCount">Number of data rows. Negative is treated as empty.</param>
    /// <param name="columnCount">Number of columns. Negative is treated as none.</param>
    /// <param name="selectedIndex">Selected row; clamped. Negative selects no row (-1).</param>
    /// <param name="selectedColumn">Selected column; clamped.</param>
    /// <param name="scrollOffset">First visible row; clamped, then adjusted to show the selection.</param>
    /// <param name="columnOffset">First visible column; clamped, then adjusted to show the selection.</param>
    /// <param name="viewportHeight">Visible data rows; 0 when unknown.</param>
    /// <param name="viewportWidth">Region width in columns; 0 when unknown.</param>
    public TableState(int rowCount, int columnCount, int selectedIndex = 0, int selectedColumn = 0,
        int scrollOffset = 0, int columnOffset = 0, int viewportHeight = 0, int viewportWidth = 0)
    {
        _rows = new ListState(rowCount, selectedIndex, scrollOffset, viewportHeight);
        _viewportWidth = Math.Max(0, viewportWidth);
        (_columnCount, _selectedColumn, _columnOffset) =
            NormalizeColumns(columnCount, selectedColumn, columnOffset, _viewportWidth, null, 0);
    }

    /// <summary>True when there is no cell to select: no rows or no columns.</summary>
    public bool IsEmpty => _rows.Count == 0 || _columnCount == 0;

    /// <summary>
    /// The selected cell as <c>(Row, Column)</c> indices into the caller's data, for reading
    /// the value to copy. Check <see cref="IsEmpty"/> first; the row is -1 when none is selected.
    /// </summary>
    public (int Row, int Column) SelectedCell => (_rows.SelectedIndex, _selectedColumn);

    /// <summary>The slice of rows to draw: start and count. See <see cref="ListState.VisibleRange"/>.</summary>
    public (int Offset, int Length) VisibleRows => _rows.VisibleRange;

    // ── The reducer ───────────────────────────────────────────────────────────

    /// <summary>
    /// Apply one key press. Returns this same instance when the key is not a navigation key
    /// or the move would change nothing, so a caller can compare by reference.
    /// </summary>
    /// <param name="key">The key event to interpret.</param>
    public TableState HandleKey(KeyMsg key)
    {
        if (key is null || key.Alt) return this;

        switch (key.Key)
        {
            case ConsoleKey.UpArrow or ConsoleKey.DownArrow or ConsoleKey.PageUp or ConsoleKey.PageDown
                when !key.Ctrl:
                return WithRows(_rows.HandleKey(key));
            case ConsoleKey.LeftArrow when !key.Ctrl: return MoveColumnTo(_selectedColumn - 1);
            case ConsoleKey.RightArrow when !key.Ctrl: return MoveColumnTo(_selectedColumn + 1);
            case ConsoleKey.Home when key.Ctrl: return WithRows(_rows.MoveTo(0));
            case ConsoleKey.End when key.Ctrl: return WithRows(_rows.MoveTo(_rows.Count - 1));
            case ConsoleKey.Home: return MoveColumnTo(0);
            case ConsoleKey.End: return MoveColumnTo(_columnCount - 1);
            default: return this;
        }
    }

    // ── Explicit moves ────────────────────────────────────────────────────────

    /// <summary>Select the cell at <paramref name="row"/>, <paramref name="column"/>, clamped, scrolling it into view.</summary>
    public TableState MoveTo(int row, int column) => WithRows(_rows.MoveTo(row)).MoveColumnTo(column);

    /// <summary>Select <paramref name="column"/>, clamped, scrolling it into view.</summary>
    public TableState MoveColumnTo(int column)
    {
        var n = NormalizeColumns(_columnCount, column, _columnOffset, _viewportWidth, _columnWidths, _columnGap);
        return n.Selected == _selectedColumn && n.Offset == _columnOffset
            ? this
            : this with { SelectedColumn = n.Selected, ColumnOffset = n.Offset };
    }

    /// <summary>The table gained or lost rows. Selection and scroll are pulled back into range.</summary>
    public TableState WithRowCount(int rows) => WithRows(_rows.WithCount(rows));

    /// <summary>The table gained or lost columns. Cursor and offset are pulled back into range.</summary>
    public TableState WithColumnCount(int columns)
    {
        int c = Math.Max(0, columns);
        return c == _columnCount ? this : this with { ColumnCount = c };
    }

    /// <summary>
    /// The region changed — a resize, or a layout that finally knows it. Re-scrolls both axes
    /// to keep the selected cell visible.
    /// </summary>
    /// <param name="visibleRows">Data rows visible: the region's height less the header row.</param>
    /// <param name="width">The region's width in terminal columns.</param>
    public TableState WithViewport(int visibleRows, int width)
    {
        int h = Math.Max(0, visibleRows), w = Math.Max(0, width);
        return h == _rows.ViewportHeight && w == _viewportWidth ? this : this with { ViewportHeight = h, ViewportWidth = w };
    }

    /// <summary>
    /// The on-screen width of each column, as <c>Table</c> will draw it. Needed for the
    /// state to know how many columns fit; without it only <c>Table</c> knows.
    /// </summary>
    /// <param name="widths">One width per column, padding included.</param>
    /// <param name="gap">Separator width between columns: 1 with a <c>Table.Separator</c>, else 0.</param>
    public TableState WithColumnWidths(IReadOnlyList<int>? widths, int gap = 0) =>
        this with { ColumnWidths = widths, ColumnGap = gap };

    // ── Internals ─────────────────────────────────────────────────────────────

    private TableState WithRows(ListState rows) =>
        ReferenceEquals(rows, _rows) ? this : this with { RowsState = rows };

    // Lets WithRows swap the whole ListState in one step; not part of the public surface.
    private ListState RowsState { get => _rows; init => _rows = value; }

    /// <summary>
    /// Reconciles the column fields. Every constructor and init accessor goes through here:
    /// the cursor in range, the offset at most the last one that still fills the viewport
    /// (no blank space past the last column), and the cursor's column fully visible.
    /// </summary>
    private static (int Count, int Selected, int Offset) NormalizeColumns(
        int count, int selected, int offset, int viewport, IReadOnlyList<int>? widths, int gap)
    {
        count = Math.Max(0, count);
        selected = count == 0 ? 0 : Math.Clamp(selected, 0, count - 1);
        if (count == 0) return (0, 0, 0);

        if (viewport > 0 && widths is not null && widths.Count == count)
        {
            var w = new int[count];
            for (int i = 0; i < count; i++) w[i] = widths[i];
            return (count, selected, FitOffset(w, gap, viewport, selected, offset));
        }
        // Widths unknown: only the lower bound is exact. Table slides right at render time.
        offset = Math.Clamp(offset, 0, count - 1);
        return (count, selected, selected < offset ? selected : offset);
    }

    /// <summary>
    /// The one copy of the horizontal scroll rule, shared with <c>Table.Render</c> so the
    /// widget and the reducer cannot disagree: clamp <paramref name="offset"/> to the last
    /// one whose columns still reach the end of the viewport, then slide the minimum
    /// distance that shows <paramref name="selected"/> in full (pass -1 for no cursor).
    /// </summary>
    /// <param name="widths">Every column's width, padding included.</param>
    /// <param name="gap">Separator width between columns.</param>
    /// <param name="viewport">Region width.</param>
    /// <param name="selected">Column to show in full, or -1 for none.</param>
    /// <param name="offset">The offset asked for.</param>
    internal static int FitOffset(ReadOnlySpan<int> widths, int gap, int viewport, int selected, int offset)
    {
        int count = widths.Length;
        if (count == 0) return 0;

        // Walk back from the last column while the suffix still fits. The last column is
        // always taken, even when it is wider than the viewport.
        int used = 0, maxOffset = count;
        for (int i = count - 1; i >= 0; i--)
        {
            int w = Math.Max(0, widths[i]) + (i < count - 1 ? gap : 0);
            if (maxOffset != count && used + w > viewport) break;
            used += w;
            maxOffset = i;
            if (used > viewport) break;
        }
        offset = Math.Clamp(offset, 0, maxOffset);

        if (selected < 0 || selected >= count) return offset;
        if (selected < offset) return selected;

        // Slide right until the selected column's right edge is inside the viewport.
        int span = 0;
        for (int i = offset; i <= selected; i++) span += Math.Max(0, widths[i]) + (i > offset ? gap : 0);
        while (offset < selected && span > viewport)
        {
            span -= Math.Max(0, widths[offset]) + gap;
            offset++;
        }
        return offset;
    }
}
