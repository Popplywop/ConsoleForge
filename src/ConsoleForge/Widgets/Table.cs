using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;

namespace ConsoleForge.Widgets;

/// <summary>Defines a single column in a <see cref="Table"/> widget.</summary>
/// <param name="Header">Column header text.</param>
/// <param name="Width">
/// Column width in characters, padding included. Use 0 to distribute remaining space equally
/// among all zero-width columns, or <see cref="TableColumn.AutoWidth"/> to size to content.
/// </param>
/// <param name="Style">Optional per-column style for the data cells.</param>
public sealed record TableColumn(string Header, int Width = 0, Style? Style = null)
{
    /// <summary>
    /// Pass as <c>Width</c> to size the column to its content: the widest of the header and
    /// the cells <em>currently visible</em> (the rows in the viewport), plus the table's
    /// padding, up to <see cref="MaxWidth"/>. Only the visible rows are measured, so the cost
    /// is the same for a thousand rows as for twenty — and a column can change width as rows
    /// scroll past. For a width that never moves, measure once in <c>Update</c> and set
    /// <c>Width</c>.
    /// </summary>
    public const int AutoWidth = -1;

    /// <summary>
    /// Upper bound for an <see cref="AutoWidth"/> column, in the same unit as <c>Width</c>
    /// (padding included). 0 means no bound. Ignored for other widths.
    /// </summary>
    public int MaxWidth { get; init; }

    /// <summary>A column sized to its content, no wider than <paramref name="maxWidth"/>.</summary>
    /// <param name="header">Column header text.</param>
    /// <param name="maxWidth">Widest the column may grow, padding included; 0 for no bound.</param>
    /// <param name="style">Optional per-column style for the data cells.</param>
    public static TableColumn Auto(string header, int maxWidth = 40, Style? style = null) =>
        new(header, AutoWidth, style) { MaxWidth = maxWidth };
}

/// <summary>
/// A tabular data widget. Renders a header row followed by data rows.
/// Columns are defined by <see cref="Columns"/>; each row is a string array
/// whose elements correspond to each column in order.
/// </summary>
/// <remarks>
/// Columns with <c>Width == 0</c> share the remaining horizontal space equally.
/// Content that exceeds a column's width is truncated. Only the rows in the viewport are
/// drawn, starting at <see cref="ScrollOffset"/>. A table wider than its region scrolls
/// sideways from <see cref="ColumnOffset"/>, with a cell cursor at <see cref="SelectedColumn"/>;
/// a model holds a <see cref="TableState"/> to keep all four consistent and builds the widget
/// from it with <see cref="Table(IReadOnlyList{TableColumn}, IReadOnlyList{IReadOnlyList{string}}, TableState, Style?, Style?, int, int)"/>.
/// The widget draws; keys go to <see cref="TableState.HandleKey"/>.
/// <para>
/// A table is a focus target only once it has a <see cref="FocusKey"/>; without one it is
/// drawn, laid out and clicked exactly as before. With one it joins the Tab order, takes a
/// click, and the framework sends a <see cref="RegionChangedMsg"/> for its key — the region
/// <em>including</em> the header row — so a model need not work out the grid's size from the
/// window and its own chrome:
/// </para>
/// <code>
/// RegionChangedMsg { Key: "grid" } r =>
///     (this with { Grid = Grid.WithViewport(r.Region.Height - 1, r.Region.Width) }, null),
/// // View: Focus.Bind(new Table(Columns, Rows, Grid), "grid")
/// </code>
/// </remarks>
public sealed record Table : IFocusable
{
    // ── IFocusable ───────────────────────────────────────────────────────────
    /// <inheritdoc/>
    public bool HasFocus { get; init; }

    /// <summary>
    /// Opt-in focus key. Null, the default, leaves the table out of the focus order, out of
    /// click-to-focus and out of <see cref="RegionChangedMsg"/> reporting, and its look
    /// unchanged. Set it to make the table focusable; while it has focus the selected row is
    /// drawn over <see cref="Theme.FocusedStyle"/> as a <see cref="List"/>'s is.
    /// </summary>
    public string? FocusKey { get; init; }

    // ── Render-cache constants ────────────────────────────────────────────────

    // Columns beyond this threshold fall back to a rented array instead of stackalloc.
    private const int StackAllocThreshold = 64;

    // ── IWidget ─────────────────────────────────────────────────────────────
    /// <summary>Horizontal size constraint. Defaults to <see cref="SizeConstraint.Flex(int)"/> weight 1 (fill available width).</summary>
    public SizeConstraint Width  { get; init; } = SizeConstraint.Flex(1);
    /// <summary>Vertical size constraint. Defaults to <see cref="SizeConstraint.Flex(int)"/> weight 1 (fill available height).</summary>
    public SizeConstraint Height { get; init; } = SizeConstraint.Flex(1);
    /// <summary>Base style applied to the widget. Individual row and header styles override this per-section.</summary>
    public Style Style { get; init; } = Style.Default;

    // ── Table-specific ───────────────────────────────────────────────────────
    /// <summary>Column definitions. Must not be empty.</summary>
    public IReadOnlyList<TableColumn> Columns { get; init; } = [];

    /// <summary>
    /// Data rows. Each row must have the same number of elements as <see cref="Columns"/>;
    /// extra elements are ignored, missing elements are treated as empty strings.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<string>> Rows { get; init; } = [];

    /// <summary>
    /// Data rows whose cells' spans each have a style, shown in place of <see cref="Rows"/>
    /// when set; missing cells are empty, as there. A span takes what its style leaves
    /// unset from the cell's style — the column's over the row's — so the selected row
    /// keeps its highlight.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<StyledText>>? StyledRows { get; init; }

    private int RowCount => StyledRows?.Count ?? Rows.Count;

    /// <summary>Style applied to the header row. Inherits theme base style when unset.</summary>
    public Style HeaderStyle { get; init; } = Style.Default.Bold(true);

    /// <summary>Style applied to data rows. Inherits theme base style when unset.</summary>
    public Style RowStyle { get; init; } = Style.Default;

    /// <summary>
    /// Style applied to the currently selected row (when <see cref="SelectedIndex"/> ≥ 0). Left unset
    /// (the default), the row is drawn in the theme's <see cref="Theme.SelectedRowStyle"/> while the
    /// widget has the focus (or no <see cref="FocusKey"/>, so nothing else could) and in
    /// <see cref="Theme.SelectedRowInactiveStyle"/> otherwise: a background that keeps each
    /// span's foreground, and reverse video under 256 colours. Set, it is used as given.
    /// </summary>
    public Style SelectedRowStyle { get; init; } = Style.Default;

    /// <summary>
    /// Style of the cell at <see cref="SelectedIndex"/>, <see cref="SelectedColumn"/>, drawn
    /// over <see cref="SelectedRowStyle"/>. Left unset (the default), the
    /// theme's <see cref="Theme.SelectedCellStyle"/>: a brighter background than the row's, so the
    /// cell reads as the cursor inside the highlighted row, and the row's reverse video
    /// switched back off and bold under 256 colours. An unfocused table draws it a step
    /// quieter. A row style set explicitly with no cell style set keeps that reverse-off,
    /// bold cell, as it did before.
    /// </summary>
    public Style SelectedCellStyle { get; init; } = Style.Default;

    /// <summary>Zero-based index of the selected row. -1 means no selection.</summary>
    public int SelectedIndex { get; init; } = -1;

    /// <summary>
    /// Zero-based index of the cell cursor's column. -1, the default, draws no cursor cell,
    /// so existing tables look as they did. A selected column is always scrolled into view
    /// at render time, whatever <see cref="ColumnOffset"/> says.
    /// </summary>
    public int SelectedColumn { get; init; } = -1;

    /// <summary>
    /// Zero-based index of the first column drawn. Columns left of it are scrolled out.
    /// Clamped at render time so the columns never end short of the right edge, and moved
    /// the least distance that shows <see cref="SelectedColumn"/>. A model keeps it in
    /// step with a <see cref="TableState"/>.
    /// </summary>
    public int ColumnOffset { get; init; }

    /// <summary>
    /// Draws <c>‹</c> at the left edge of the header when columns are scrolled out on the
    /// left, and <c>›</c> at the right edge when columns continue past it. Shown only
    /// while the table scrolls sideways (<see cref="ColumnOffset"/> above 0 or a
    /// <see cref="SelectedColumn"/>), so a table that never opts in is unchanged. The marker
    /// replaces whatever the header cell has in that column. Defaults to <c>true</c>.
    /// </summary>
    public bool ColumnMarkers { get; init; } = true;

    /// <summary>
    /// Zero-based index of the first data row rendered in the viewport.
    /// The header row is not affected by this offset.
    /// Update via <see cref="ComputeScrollOffset"/> when handling
    /// <see cref="TableSelectionChangedMsg"/> to keep the selected row visible.
    /// </summary>
    public int ScrollOffset { get; init; }

    /// <summary>
    /// Character used to separate columns. Defaults to <c>'\0'</c> (no separator).
    /// When non-zero the separator is always rendered with the base row style so it
    /// never inherits the selection highlight.
    /// </summary>
    public char Separator { get; init; } = '\0';

    /// <summary>
    /// Blank columns inserted to the left of each cell's text.
    /// Provides breathing room between the column edge and the content.
    /// Defaults to <c>1</c>, matching the Bubbles table convention.
    /// </summary>
    public int PaddingLeft { get; init; } = 1;

    /// <summary>
    /// Blank columns reserved to the right of each cell's text.
    /// Defaults to <c>1</c>, matching the Bubbles table convention.
    /// </summary>
    public int PaddingRight { get; init; } = 1;

    // ── Cached render helpers (allocated once per Table instance) ────────────

    // Single-char string for the column separator — avoids Separator.ToString() per cell.
    private string? _separatorStr;
    private string SeparatorStr => _separatorStr ??= Separator.ToString();

    /// <summary>Object-initializer constructor.</summary>
    public Table() { }

    /// <summary>Positional constructor for inline usage.</summary>
    public Table(
        IReadOnlyList<TableColumn> columns,
        IReadOnlyList<IReadOnlyList<string>> rows,
        int selectedIndex = -1,
        Style? headerStyle = null,
        Style? rowStyle = null,
        int paddingLeft = 1,
        int paddingRight = 1,
        int scrollOffset = 0)
    {
        Columns       = columns;
        Rows          = rows;
        SelectedIndex = selectedIndex;
        if (headerStyle is not null) HeaderStyle = headerStyle.Value;
        if (rowStyle is not null)    RowStyle    = rowStyle.Value;
        PaddingLeft   = paddingLeft;
        PaddingRight  = paddingRight;
        ScrollOffset  = Math.Max(0, scrollOffset);
    }

    /// <summary>
    /// Show <paramref name="rows"/> with the cell cursor and scroll of <paramref name="state"/>,
    /// as a model holding a <see cref="TableState"/> keeps them.
    /// </summary>
    /// <param name="columns">Column definitions.</param>
    /// <param name="rows">Data rows; <paramref name="state"/> should count them.</param>
    /// <param name="state">Selected cell, first visible row and first visible column.</param>
    /// <param name="headerStyle">Optional style for the header row.</param>
    /// <param name="rowStyle">Optional style for data rows.</param>
    /// <param name="paddingLeft">Blank columns to the left of each cell's text.</param>
    /// <param name="paddingRight">Blank columns to the right of each cell's text.</param>
    public Table(
        IReadOnlyList<TableColumn> columns,
        IReadOnlyList<IReadOnlyList<string>> rows,
        TableState state,
        Style? headerStyle = null,
        Style? rowStyle = null,
        int paddingLeft = 1,
        int paddingRight = 1)
        : this(columns, rows, state.IsEmpty ? -1 : state.SelectedIndex, headerStyle, rowStyle,
               paddingLeft, paddingRight, state.ScrollOffset)
    {
        SelectedColumn = state.IsEmpty ? -1 : state.SelectedColumn;
        ColumnOffset   = state.ColumnOffset;
    }

    /// <inheritdoc/>
    public IFocusable WithFocus(string key, bool hasFocus) =>
        HasFocus == hasFocus && string.Equals(FocusKey, key, StringComparison.Ordinal)
            ? this
            : this with { FocusKey = key, HasFocus = hasFocus };

    // ── Key handling ─────────────────────────────────────────────────────────
    /// <inheritdoc/>
    /// <remarks>
    /// Navigation lives in <see cref="TableState"/>; this builds one from the widget's own
    /// selection and scroll, hands it the key, and carries the result back, so a model that
    /// keeps its own <see cref="TableState"/> and one that stores the widget behave
    /// identically. Returns this same instance and no command when the key moves nothing.
    /// With no row selected (<see cref="SelectedIndex"/> -1), Up or Down selects the first row;
    /// with no cell cursor (<see cref="SelectedColumn"/> -1), Left, Right, Home and End do nothing.
    /// <para>
    /// The widget has no viewport to hand over — it learns its region only at render time —
    /// so PageUp and PageDown do nothing here, and a row moved to may be below the
    /// viewport until the model scrolls it with <see cref="ComputeScrollOffset"/>. A model
    /// holding a <see cref="TableState"/> and giving it the key's region
    /// (<see cref="RegionChangedMsg"/> into <see cref="TableState.WithViewport"/>) gets both.
    /// </para>
    /// </remarks>
    public (IFocusable Next, ICmd? Cmd) Update(KeyMsg key)
    {
        var before = new TableState(RowCount, Columns.Count, SelectedIndex, SelectedColumn, ScrollOffset, ColumnOffset);

        // A table that never chose a cell cursor (SelectedColumn -1) keeps drawing none: the
        // state clamps -1 to column 0, so its column moves are not carried across.
        bool cells = SelectedColumn >= 0;

        // With no selection (-1) the state starts from row 0, so a Down would skip to row 1.
        // The first vertical key selects the first row instead.
        if (SelectedIndex < 0 && !before.IsEmpty
            && key is { Key: ConsoleKey.UpArrow or ConsoleKey.DownArrow, Ctrl: false, Alt: false })
        {
            return (this with { SelectedIndex = 0, ScrollOffset = before.ScrollOffset }, null);
        }

        var after = before.HandleKey(key);
        if (ReferenceEquals(after, before)) return (this, null);

        var next = this with
        {
            SelectedIndex = after.SelectedIndex,
            ScrollOffset = after.ScrollOffset,
            SelectedColumn = cells ? after.SelectedColumn : SelectedColumn,
            ColumnOffset = cells ? after.ColumnOffset : ColumnOffset,
        };
        return (next == this ? this : next, null);
    }

    // ── Render ───────────────────────────────────────────────────────────────
    /// <summary>
    /// Renders the header row, separator line, and data rows into <paramref name="ctx"/>'s
    /// allocated region. Rows that exceed the available height are clipped.
    /// Column widths are resolved on each render; flex columns share remaining space equally.
    /// </summary>
    /// <param name="ctx">The render context providing the target region, theme, and write methods.</param>
    public void Render(IRenderContext ctx)
    {
        var region = ctx.Region;
        if (region.Width <= 0 || region.Height <= 0 || Columns.Count == 0) return;

        var colCount = Columns.Count;
        var effectiveHeader   = HeaderStyle.Inherit(ctx.Theme.BaseStyle);
        var effectiveRow      = RowStyle.Inherit(ctx.Theme.BaseStyle);
        // Only a keyed table is a focus target, so a keyless one never takes the focused
        // look: it draws as it did before it could be focused.
        bool active = FocusKey is null || HasFocus;
        var effectiveSelected = SelectedRowStyle.IsEmpty
            ? ctx.Theme.ResolveSelectedRow(active, ctx.ColorProfile).Inherit(effectiveRow)
            : SelectedRowStyle.Inherit(
                FocusKey is not null && HasFocus ? ctx.Theme.FocusedStyle : ctx.Theme.BaseStyle);
        var cellBase = !SelectedCellStyle.IsEmpty ? SelectedCellStyle
            : SelectedRowStyle.IsEmpty ? ctx.Theme.ResolveSelectedCell(active, ctx.ColorProfile)
            : Style.Default.Reverse(false).Bold(true);
        var effectiveCell     = cellBase.Inherit(effectiveSelected);

        int renderRow = region.Row;
        int maxRow    = region.Row + region.Height;

        // The data window, settled before the widths: an auto column is measured over
        // exactly the rows about to be drawn. The offset is clamped as List's is: one past
        // the end drew an empty table.
        var visibleRows = Math.Max(0, region.Height - 1); // rows remaining after header
        var scroll      = Math.Clamp(ScrollOffset, 0, Math.Max(0, RowCount - visibleRows));
        var lastRow     = Math.Min(scroll + visibleRows, RowCount);

        // ── Resolve column widths — stack-allocated for small tables ─────────
        int[]? rentedWidths = null;
        Span<int> colWidths = colCount <= StackAllocThreshold
            ? stackalloc int[colCount]
            : (rentedWidths = System.Buffers.ArrayPool<int>.Shared.Rent(colCount)).AsSpan(0, colCount);

        try
        {
            ResolveColumnWidths(region.Width, colWidths, scroll, lastRow);

            // First column drawn: the same rule TableState applies, so a model holding one
            // and a widget drawing it agree. It also covers a model that sets only
            // SelectedColumn, or whose state does not know the widths.
            var gap   = Separator != '\0' ? 1 : 0;
            var first = TableState.FitOffset(colWidths, gap, region.Width,
                SelectedColumn < colCount ? SelectedColumn : -1, ColumnOffset);

            var scrolling = first > 0 || SelectedColumn >= 0;

            // Header row — iterate Columns directly, no ToList()
            if (renderRow < maxRow)
            {
                var more = RenderHeaderRow(ctx, region, renderRow, colWidths, first, effectiveHeader);
                if (ColumnMarkers && scrolling)
                {
                    if (first > 0) ctx.Write(region.Col, renderRow, "‹", effectiveHeader);
                    if (more) ctx.Write(region.Col + region.Width - 1, renderRow, "›", effectiveHeader);
                }
                renderRow++;
            }

            // Data rows — only render the visible window [scroll, scroll+visibleRows)
            for (var i = scroll; i < lastRow && renderRow < maxRow; i++, renderRow++)
            {
                var style = i == SelectedIndex ? effectiveSelected : effectiveRow;
                RenderDataRow(ctx, region, renderRow, colWidths, first, i, style, effectiveRow, effectiveCell);
            }
        }
        finally
        {
            if (rentedWidths is not null)
                System.Buffers.ArrayPool<int>.Shared.Return(rentedWidths);
        }
    }

    // ── Private helpers ──────────────────────────────────────────────────────

    private void ResolveColumnWidths(int totalWidth, Span<int> colWidths, int firstRow, int lastRow)
    {
        // Only reserve space for separator characters when one is actually configured.
        var separatorCount = Separator != '\0' ? Columns.Count - 1 : 0;
        var availableWidth = totalWidth - separatorCount;

        int fixedTotal = 0;
        int flexCount  = 0;
        for (var i = 0; i < Columns.Count; i++)
        {
            var w = Columns[i].Width;
            if (w < 0) w = MeasureColumn(i, firstRow, lastRow);
            colWidths[i] = w;
            if (w > 0) fixedTotal += w;
            else        flexCount++;
        }

        int flexWidth = flexCount > 0
            ? Math.Max(0, (availableWidth - fixedTotal) / flexCount)
            : 0;

        if (flexCount > 0)
        {
            for (var i = 0; i < colWidths.Length; i++)
                if (colWidths[i] == 0) colWidths[i] = flexWidth;
        }
    }

    // Width of an AutoWidth column: header and the rows being drawn, plus padding, capped.
    // Never touches a row outside [firstRow, lastRow), so 100k rows cost what 20 do.
    private int MeasureColumn(int column, int firstRow, int lastRow)
    {
        var widest = TextUtils.VisualWidth(Columns[column].Header);
        for (var r = firstRow; r < lastRow; r++)
        {
            string? text = null;
            if (StyledRows is { } styled)
            {
                if (column < styled[r].Count) text = styled[r][column].PlainText;
            }
            else if (column < Rows[r].Count)
            {
                text = Rows[r][column];
            }
            if (text is not null) widest = Math.Max(widest, TextUtils.VisualWidth(text));
        }

        var width = widest + Math.Max(0, PaddingLeft) + Math.Max(0, PaddingRight);
        var cap   = Columns[column].MaxWidth;
        if (cap > 0) width = Math.Min(width, cap);
        return Math.Max(1, width);
    }

    // Draws the header from column `first` to the region's right edge. True when a column
    // is cut off at, or lies beyond, that edge.
    private bool RenderHeaderRow(IRenderContext ctx, Region region, int row,
        Span<int> colWidths, int first, Style style)
    {
        var col    = region.Col;
        var right  = region.Col + region.Width;
        var padL   = Math.Max(0, PaddingLeft);
        var padR   = Math.Max(0, PaddingRight);
        for (var i = first; i < colWidths.Length; i++)
        {
            if (col >= right) return true;

            if (i > first && Separator != '\0')
            {
                // Separator always uses the base header style — never inherits selection.
                ctx.Write(col, row, SeparatorStr, style);
                col++;
            }

            var w = colWidths[i];
            if (w <= 0) continue;

            var textW = Math.Max(0, w - padL - padR);
            var text  = Columns[i].Header;
            text = TextUtils.FitToWidth(text, textW);

            // Write: left-pad · text · right-pad — fills exactly w columns.
            ctx.Write(col,          row, TextUtils.Spaces(padL), style);
            ctx.Write(col + padL,   row, text,                  style);
            ctx.Write(col + padL + textW, row, TextUtils.Spaces(padR), style);
            col += w;
        }
        return col > right;
    }

    private void RenderDataRow(IRenderContext ctx, Region region, int row,
        Span<int> colWidths, int first, int rowIndex, Style rowStyle, Style baseRowStyle, Style selectedCellStyle)
    {
        var cells       = StyledRows is null ? Rows[rowIndex] : null;
        var styledCells = StyledRows?[rowIndex];
        var col   = region.Col;
        var right = region.Col + region.Width;
        var padL = Math.Max(0, PaddingLeft);
        var padR = Math.Max(0, PaddingRight);
        for (var i = first; i < colWidths.Length; i++)
        {
            if (col >= right) break;

            if (i > first && Separator != '\0')
            {
                // Separator is always rendered with the neutral base row style so it
                // never gets reverse-highlighted when the row is selected.
                ctx.Write(col, row, SeparatorStr, baseRowStyle);
                col++;
            }

            var w = colWidths[i];
            if (w <= 0) continue;

            var textW = Math.Max(0, w - padL - padR);

            // The cursor cell replaces the column's own style; elsewhere it is applied on
            // top of rowStyle.
            var cursor    = i == SelectedColumn && rowIndex == SelectedIndex;
            var cellPad   = cursor ? selectedCellStyle : rowStyle;
            var cellStyle = cursor ? selectedCellStyle : (Columns[i].Style?.Inherit(rowStyle)) ?? rowStyle;

            ctx.Write(col,          row, TextUtils.Spaces(padL), cellPad);
            if (styledCells is not null)
            {
                // Fill the cell first so the spans' text sits on its background, as
                // FitToWidth's padding does for a plain cell.
                ctx.Write(col + padL, row, TextUtils.Spaces(textW), cellStyle);
                if (i < styledCells.Count)
                    StyledWriter.WriteLine(ctx, col + padL, row, styledCells[i],
                        0, styledCells[i].PlainText.Length, textW, cellStyle, out _);
            }
            else
            {
                var text = i < cells!.Count ? cells[i] : ""; // cells is set whenever styledCells is not
                ctx.Write(col + padL, row, TextUtils.FitToWidth(text, textW), cellStyle);
            }
            ctx.Write(col + padL + textW, row, TextUtils.Spaces(padR), cellPad);
            col += w;
        }
    }

    // ── Scroll helper ──────────────────────────────────────────────────────────

    /// <summary>
    /// Computes a new <see cref="ScrollOffset"/> that keeps
    /// <paramref name="selectedIndex"/> within the visible data-row viewport.
    /// Call this from your model's Update handler when processing
    /// <see cref="TableSelectionChangedMsg"/>.
    /// </summary>
    /// <param name="selectedIndex">The newly selected row index.</param>
    /// <param name="viewportHeight">
    /// Number of rows in the Table's region minus 1 for the header row.
    /// </param>
    /// <param name="currentScrollOffset">Current <see cref="ScrollOffset"/>.</param>
    public static int ComputeScrollOffset(
        int selectedIndex, int viewportHeight, int currentScrollOffset)
    {
        if (viewportHeight <= 0) return currentScrollOffset;
        if (selectedIndex < currentScrollOffset)
            return selectedIndex;
        if (selectedIndex >= currentScrollOffset + viewportHeight)
            return selectedIndex - viewportHeight + 1;
        return currentScrollOffset;
    }
}

/// <summary>
/// Dispatched when the selected row in a <see cref="Table"/> changes.
/// The model should replace its Table reference with
/// <c>table with { SelectedIndex = msg.NewIndex, ScrollOffset = Table.ComputeScrollOffset(...) }</c>.
/// </summary>
public sealed record TableSelectionChangedMsg(Table Source, int NewIndex) : IMsg;