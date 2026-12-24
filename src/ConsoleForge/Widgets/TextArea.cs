using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;

namespace ConsoleForge.Widgets;

/// <summary>
/// A multi-line text input widget.
/// Cursor position and scroll state live in the model (all properties are
/// <c>{ get; init; }</c>) — <see cref="Update"/> returns the next widget rather than
/// mutating this one, so the model stores what it returns.
/// </summary>
/// <remarks>
/// <para><b>Scroll</b> — The widget renders lines
/// <c>[ScrollRow, ScrollRow + visibleHeight)</c>. Update <see cref="ScrollRow"/> in your
/// model's Update handler; use <see cref="ComputeScrollRow"/> as a helper.</para>
/// <para><b>Line endings</b> — All text is stored as a list of strings (one per logical
/// line). The widget does not produce or consume <c>\n</c> in its messages.</para>
/// </remarks>
public sealed record TextArea : IFocusable, ITextLocator
{
    // ── IFocusable ───────────────────────────────────────────────────────────
    /// <inheritdoc/>
    public bool HasFocus { get; init; }

    /// <inheritdoc/>
    public string? FocusKey { get; init; }

    // ── IWidget ─────────────────────────────────────────────────────────────
    /// <inheritdoc/>
    public SizeConstraint Width { get; init; } = SizeConstraint.Flex(1);
    /// <inheritdoc/>
    public SizeConstraint Height { get; init; } = SizeConstraint.Flex(1);

    // ── TextArea-specific ────────────────────────────────────────────────────
    /// <summary>Visual style for the text content. Inherits theme base style when unset.</summary>
    public Style Style { get; init; } = Style.Default;

    /// <summary>Lines of text. Never null; empty list = empty document.</summary>
    public IReadOnlyList<string> Lines { get; init; } = [""];

    /// <summary>
    /// One <see cref="StyledText"/> per line of <see cref="Lines"/>, drawn in place of the
    /// plain text when set: syntax highlighting, as the model computes it. The widget never
    /// tokenizes; an app tokenizes the whole text when it changes (so a block comment or a
    /// string across lines is seen whole) and keeps the result, and
    /// <see cref="StyledText.Lines"/> cuts spans over the whole text into this list. A span
    /// takes what its style leaves unset from <see cref="Style"/> and the theme. The
    /// selection, search matches and cursor line draw over it as backgrounds that leave each
    /// span's foreground alone (see <see cref="Theme.SelectionStyle"/>), and the cursor,
    /// scrolling and cutting at the box's width behave as for plain lines.
    /// </summary>
    /// <remarks>
    /// Line <c>i</c> is drawn styled only if <c>StyledLines[i].PlainText</c> equals
    /// <c>Lines[i]</c>. A line with no entry, or whose entry differs, is drawn plain and
    /// nothing throws — right after an edit and before the model re-tokenizes, a stale
    /// list shows the changed line unhighlighted rather than wrong.
    /// </remarks>
    public IReadOnlyList<StyledText>? StyledLines { get; init; }

    /// <summary>Zero-based row of the cursor within <see cref="Lines"/>.</summary>
    public int CursorRow { get; init; }

    /// <summary>Zero-based column of the cursor within the current line.</summary>
    public int CursorCol { get; init; }

    /// <summary>
    /// The fixed end of the selection, as a row and a column into that row's line (the other
    /// end is the cursor); null selects nothing. Drawn in <see cref="Theme.SelectionStyle"/>
    /// (reverse video where the terminal has under 256 colours) while the area has focus.
    /// </summary>
    public (int Row, int Col)? SelectionAnchor { get; init; }

    /// <summary>
    /// The other end of the selection, when it is not the cursor: null (the default) draws the selection
    /// from <see cref="SelectionAnchor"/> to the cursor, as every editor does. Set, it draws it from the
    /// anchor to here and the cursor stays where <see cref="CursorRow"/> and <see cref="CursorCol"/> put
    /// it, so a highlight can run past the cursor, which is what Vim's Visual mode does (the character
    /// under the cursor is selected). The range is half open, as the cursor end is.
    /// </summary>
    public (int Row, int Col)? SelectionEnd { get; init; }

    /// <summary>
    /// Ranges to draw as search matches, in <see cref="Theme.SearchMatchStyle"/>: opt-in, null
    /// (the default) draws none. The model runs its search and keeps the result; the area
    /// draws it, so a match shows whether or not the area has focus.
    /// </summary>
    /// <remarks>
    /// Must be ordered by <see cref="TextHighlight.Row"/> and then
    /// <see cref="TextHighlight.StartCol"/>, and not overlap, as the matches of one search
    /// are: the area finds the visible ones by binary search, so a long list costs nothing
    /// for the lines scrolled off. Out of order, matches may not draw. A range is clipped to
    /// its line, and an empty one or one on a line that does not exist draws nothing.
    /// Draws over <see cref="StyledLines"/> and under the selection: a match inside the
    /// selection shows as selected.
    /// </remarks>
    public IReadOnlyList<TextHighlight>? Highlights { get; init; }

    /// <summary>
    /// Index into <see cref="Highlights"/> of the match the model is on, drawn in
    /// <see cref="Theme.CurrentSearchMatchStyle"/> instead; -1 (the default), or an index out
    /// of range, marks none.
    /// </summary>
    public int CurrentHighlight { get; init; } = -1;

    /// <summary>
    /// Ranges to draw in a style of the model's choosing: Vim's <c>matchaddpos</c> with a
    /// group. Opt-in, null (the default) draws none. A debugger's current statement over
    /// several lines is one <see cref="TextMark"/> per line, the middle ones
    /// <see cref="TextMark.Line"/>. Drawn whether or not the area has focus.
    /// </summary>
    /// <remarks>
    /// The same contract as <see cref="Highlights"/>: ordered by <see cref="TextMark.Row"/>
    /// and then <see cref="TextMark.StartCol"/>, and not overlapping one another, so the area
    /// finds the visible ones by binary search; out of order, marks may not draw. Marks may
    /// overlap <see cref="Highlights"/> and the selection, which draw over them. A range is
    /// clipped to its line unless its end is <see cref="TextMark.ToEnd"/>, which fills on to
    /// the right edge; an empty range or a line that does not exist draws nothing.
    /// <para>
    /// Precedence, highest first: the selection, the current match, a match, a mark, the
    /// cursor line, the syntax colours. A mark's style is laid over the text's as the
    /// others are, so a mark that sets only a background keeps each span's foreground.
    /// Below 256 colours it is drawn as <see cref="Theme.ResolveMark"/> says: a mark with a
    /// background and no foreground is reverse video there.
    /// </para>
    /// </remarks>
    public IReadOnlyList<TextMark>? Marks { get; init; }

    /// <summary>
    /// Tint the cursor's whole row, to the edge of the text area and past the end of its
    /// text, in <see cref="Theme.CursorLineStyle"/>: Vim's <c>cursorline</c>. Off by default,
    /// and drawn only while the area has focus. The gutter's number for that row is drawn
    /// with the tint and without <see cref="GutterStyle"/>'s faintness, so the row reads as
    /// one. Lowest in precedence: spans, matches and the selection draw over it.
    /// </summary>
    public bool HighlightCursorLine { get; init; }

    /// <summary>
    /// First line index rendered. Used for vertical scrolling.
    /// The widget cannot maintain this — it has no viewport until render time — so a model
    /// updates it with <see cref="ComputeScrollRow"/> after storing the widget
    /// <see cref="Update"/> returned.
    /// </summary>
    public int ScrollRow { get; init; }

    /// <summary>
    /// Maximum number of lines allowed. 0 = unlimited.
    /// When at the limit, Enter is a no-op.
    /// </summary>
    public int MaxLines { get; init; }

    /// <summary>
    /// Shape of the terminal cursor while the area has focus. <see cref="CursorShape.Default"/>
    /// leaves it to the terminal's own setting.
    /// </summary>
    public CursorShape CursorShape { get; init; } = CursorShape.Default;

    /// <summary>
    /// Whether the terminal cursor blinks while the area has focus. Has no effect with
    /// <see cref="CursorShape.Default"/>.
    /// </summary>
    public bool CursorBlink { get; init; }

    /// <summary>
    /// Show a line number beside every line, right-aligned in a gutter at the left edge: the
    /// number is the line's index plus one, so lines scrolled off the top by
    /// <see cref="ScrollRow"/> keep their real numbers. Off by default, and a text area
    /// without a gutter draws exactly as it did before there was one.
    /// </summary>
    /// <remarks>
    /// The gutter takes <see cref="GutterWidth"/> columns off the left of the area. The
    /// text, the sideways scroll that keeps the cursor in view, the selection, the cursor
    /// and the cutting at the edge all work in what is left, so a line's column
    /// <c>0</c> is drawn <see cref="GutterWidth"/> columns right of the area's own left edge:
    /// a model that maps a mouse position to a cursor column subtracts it. The gutter's
    /// width follows the digits of the line count, so it grows as a document goes from 9 to
    /// 10 lines.
    /// </remarks>
    public bool LineNumbers { get; init; }

    /// <summary>
    /// A marker for chosen lines — a breakpoint, an error, a changed line — drawn in the
    /// gutter's first column, keyed by the zero-based line index (as <see cref="CursorRow"/>
    /// is). Null (the default) means no marker column; a non-null map, even an empty one,
    /// reserves one column so the text does not shift as markers come and go. Plain data,
    /// kept in the model and replaced when the markers change.
    /// </summary>
    /// <remarks>
    /// The marker column is one cell wide: of a longer text only what fits is drawn, and the
    /// spans' own styles take what they leave unset from <see cref="GutterStyle"/>. Markers
    /// show with or without <see cref="LineNumbers"/>; keys with no matching line are
    /// ignored.
    /// </remarks>
    public IReadOnlyDictionary<int, StyledText>? GutterMarkers { get; init; }

    /// <summary>
    /// Style of the gutter's line numbers and blank cells, and the base of the markers'.
    /// Whatever it leaves unset comes from <see cref="Style"/> and the theme. Faint by
    /// default, so the numbers recede from the text.
    /// </summary>
    public Style GutterStyle { get; init; } = Style.Default.Faint();

    /// <summary>
    /// Columns the gutter takes at the left of the area: the marker column when
    /// <see cref="GutterMarkers"/> is set, the digits of the line count when
    /// <see cref="LineNumbers"/> is, and one space between it and the text; 0 with neither.
    /// </summary>
    public int GutterWidth =>
        !LineNumbers && GutterMarkers is null ? 0
        : (GutterMarkers is null ? 0 : 1) + (LineNumbers ? NumberDigits : 0) + 1;

    private int NumberDigits
    {
        get
        {
            int digits = 1;
            for (int n = Lines.Count; n >= 10; n /= 10) digits++;
            return digits;
        }
    }

    // ── Constructors ─────────────────────────────────────────────────────────

    /// <summary>Object-initializer constructor; all properties default.</summary>
    public TextArea() { }

    /// <summary>Positional constructor for inline usage.</summary>
    /// <param name="lines">Initial line content. Null or empty → single empty line.</param>
    /// <param name="cursorRow">Initial cursor row (clamped).</param>
    /// <param name="cursorCol">Initial cursor column (clamped).</param>
    /// <param name="scrollRow">Initial vertical scroll offset.</param>
    /// <param name="maxLines">Max line count (0 = unlimited).</param>
    /// <param name="style">Optional visual style override.</param>
    public TextArea(
        IReadOnlyList<string>? lines = null,
        int cursorRow = 0,
        int cursorCol = 0,
        int scrollRow = 0,
        int maxLines = 0,
        Style? style = null)
    {
        Lines = lines is { Count: > 0 } ? lines : [""];
        CursorRow = Math.Clamp(cursorRow, 0, Lines.Count - 1);
        CursorCol = Math.Clamp(cursorCol, 0, Lines[CursorRow].Length);
        ScrollRow = Math.Max(0, scrollRow);
        MaxLines = maxLines;
        if (style is not null) Style = style.Value;
    }

    /// <summary>
    /// Show <paramref name="state"/>: its lines, cursor, selection and line limit, as a model holding
    /// a <see cref="TextAreaState"/> stores them.
    /// </summary>
    /// <param name="state">The text and cursor to show.</param>
    /// <param name="scrollRow">First visible line; the state does not hold one.</param>
    /// <param name="style">Optional visual style override.</param>
    public TextArea(TextAreaState state, int scrollRow = 0, Style? style = null)
        : this(state.Lines, state.CursorRow, state.CursorCol, scrollRow, state.MaxLines, style)
    {
        SelectionAnchor = state.SelectionAnchor;
    }

    // ── Key handling ─────────────────────────────────────────────────────────

    /// <inheritdoc/>
    public IFocusable WithFocus(string key, bool hasFocus) =>
        HasFocus == hasFocus && string.Equals(FocusKey, key, StringComparison.Ordinal)
            ? this
            : this with { FocusKey = key, HasFocus = hasFocus };

    /// <summary>
    /// Process a key event and return the edited widget. The model stores what this
    /// returns; nothing is dispatched.
    /// </summary>
    /// <remarks>
    /// The editing rules live in <see cref="TextAreaState"/>, which in turn defers
    /// single-line editing to <see cref="TextInputState"/>. A model that keeps its own
    /// <see cref="TextAreaState"/> and one that stores the widget behave identically.
    /// <para>
    /// <see cref="ScrollRow"/> is untouched here: the widget has no viewport until render
    /// time, so a model updates it with <see cref="ComputeScrollRow"/> after storing the
    /// result.
    /// </para>
    /// </remarks>
    public (IFocusable Next, ICmd? Cmd) Update(KeyMsg key)
    {
        // The widget holds the text, not a state, so there is no history for it to extend: keep
        // the reducer from recording steps nobody can reach. Models wanting undo hold the state.
        var before = new TextAreaState(Lines, CursorRow, CursorCol, MaxLines, SelectionAnchor) { MaxUndo = 0 };
        var after = before.HandleKey(key);
        if (ReferenceEquals(after, before)) return (this, null);

        return (this with
        {
            Lines = after.Lines,
            CursorRow = after.CursorRow,
            CursorCol = after.CursorCol,
            SelectionAnchor = after.SelectionAnchor,
        }, null);
    }

    // ── Scroll helper ─────────────────────────────────────────────────────────

    /// <summary>
    /// Compute a new <see cref="ScrollRow"/> that keeps <paramref name="cursorRow"/>
    /// within the visible viewport.
    /// Call this from your model's Update handler after storing the widget
    /// <see cref="Update"/> returned, and on <see cref="WindowResizeMsg"/>.
    /// </summary>
    /// <param name="cursorRow">The cursor row after the edit.</param>
    /// <param name="viewportHeight">
    /// Number of visible rows in the TextArea's region — <c>Region.Height</c> from the
    /// <see cref="Core.RegionChangedMsg"/> for its <see cref="FocusKey"/>.
    /// </param>
    /// <param name="currentScrollRow">Current scroll offset.</param>
    /// <returns>Adjusted scroll row ensuring cursor is visible.</returns>
    /// <remarks>
    /// Shares its arithmetic with <see cref="ListState"/>, which keeps a viewport of its
    /// own and so can hold the offset consistent rather than recomputing it on demand.
    /// </remarks>
    public static int ComputeScrollRow(int cursorRow, int viewportHeight, int currentScrollRow)
        => ListState.EnsureVisible(cursorRow, currentScrollRow, viewportHeight);

    // ── Where text is drawn ───────────────────────────────────────────────────

    /// <summary>
    /// The cell, relative to the area's top-left, where the character at
    /// (<paramref name="row"/>, <paramref name="col"/>) is drawn: what a popup anchored to
    /// a word needs, and what a model needs to put anything beside the text. It accounts
    /// for what <see cref="Render"/> does — <see cref="ScrollRow"/>, the
    /// <see cref="GutterWidth"/>, the sideways scroll that keeps the cursor in view
    /// (applied only while the area has focus, as it is drawn) and characters wider than
    /// one cell — and shares its arithmetic, so the two cannot drift.
    /// </summary>
    /// <param name="row">Zero-based line index; any line, not only the cursor's.</param>
    /// <param name="col">Zero-based UTF-16 index into that line. Past the end of the line
    /// it is the cell after the last character.</param>
    /// <param name="width">The area's width in columns, gutter included — <c>Width</c> of
    /// its region. The sideways scroll depends on it.</param>
    /// <returns>
    /// Column and row relative to the area's top-left. Outside the area when the text is
    /// scrolled out of view: the row is negative above <see cref="ScrollRow"/>, the column
    /// negative or at least <paramref name="width"/> when scrolled sideways.
    /// </returns>
    /// <remarks>
    /// Tabs and other control characters are measured as <c>TextUtils.VisualWidth</c>
    /// measures them, which is how <see cref="Render"/> places the text that follows them.
    /// </remarks>
    public (int Col, int Row) CellOf(int row, int col, int width)
    {
        int gutter = GutterWidth;

        int scroll = 0;
        if (HasFocus && CursorRow >= 0 && CursorRow < Lines.Count)
        {
            var cursorLine = Lines[CursorRow];
            int cursorCol = TextUtils.VisualWidth(cursorLine.AsSpan(0, Math.Clamp(CursorCol, 0, cursorLine.Length)));
            scroll = TextInput.HorizontalScroll(cursorCol, width - gutter);
        }

        int x = 0;
        if (row >= 0 && row < Lines.Count)
        {
            var line = Lines[row];
            x = TextUtils.VisualWidth(line.AsSpan(0, Math.Clamp(col, 0, line.Length)));
        }
        else if (col > 0)
            x = col; // a line that does not exist has no text to measure

        return (gutter + x - scroll, row - ScrollRow);
    }

    /// <inheritdoc/>
    (int Col, int Row) ITextLocator.LocateText(int row, int col, Region region) => CellOf(row, col, region.Width);

    // ── Render ───────────────────────────────────────────────────────────────

    // Clipping is the context's job once text is shifted sideways or selected.
    private const int Unbounded = 1 << 20;

    /// <summary>The styled text for line <paramref name="index"/>, or null when it is drawn plain.</summary>
    private StyledText? StyledFor(int index, string line) =>
        StyledLines is { } styled && index < styled.Count && styled[index] is { } text
            && string.Equals(text.PlainText, line, StringComparison.Ordinal)
            ? text
            : null;

    /// <summary>
    /// Writes characters <c>[from, to)</c> of one line, starting at cell <paramref name="x"/>,
    /// with <paramref name="overlay"/> laid over each span's style; returns the columns it
    /// took. Plain lines take the overlay over the base style.
    /// </summary>
    private static int WriteRun(
        IRenderContext clip, int x, int row, string line, StyledText? styled, int from, int to,
        Style baseStyle, Style overlay)
    {
        if (to <= from) return 0;
        int width = TextUtils.VisualWidth(line.AsSpan(from, to - from));
        if (styled is not null)
            StyledWriter.WriteLine(clip, x, row, styled, from, to, Unbounded, baseStyle, overlay, out _);
        else
            SubRenderContext.Write(clip, x, row, line, from, to, StyledWriter.Lay(overlay, baseStyle));
        return width;
    }

    /// <summary>
    /// One line that a selection, a match or a mark touches, drawn in runs: where the
    /// selection covers the line it is drawn, else where a match does, else where a mark
    /// does, else plain. Each run's overlay sets only a background (and a match's
    /// foreground, or whatever a mark sets), so a span keeps its colours. A line the
    /// selection runs past the end of also gets one selected blank, so a selected line
    /// break shows.
    /// </summary>
    /// <param name="clip">Where to write; cuts what runs past the box.</param>
    /// <param name="x">Cell of the line's first character (before any sideways scroll).</param>
    /// <param name="row">Row to draw on.</param>
    /// <param name="line">The line's text.</param>
    /// <param name="styled">Its styled text, or null for plain.</param>
    /// <param name="baseStyle">The line's style: the area's, with the cursor line's tint when it is the cursor's.</param>
    /// <param name="selStart">First selected character, or <paramref name="selEnd"/> when none.</param>
    /// <param name="selEnd">End of the selection on this line.</param>
    /// <param name="breakSelected">The selection continues past this line's end.</param>
    /// <param name="matches">All matches, ordered; this line's are <c>[first, last)</c>.</param>
    /// <param name="first">First match index of this line.</param>
    /// <param name="last">Index past this line's last match.</param>
    /// <param name="current">Index of the current match.</param>
    /// <param name="selection">The selection overlay.</param>
    /// <param name="match">The match overlay.</param>
    /// <param name="currentMatch">The current match's overlay.</param>
    /// <param name="marks">All marks, ordered; this line's are <c>[firstMark, lastMark)</c>.</param>
    /// <param name="firstMark">First mark index of this line.</param>
    /// <param name="lastMark">Index past this line's last mark.</param>
    /// <param name="profile">The colour profile, which a mark's style is resolved for.</param>
    private static void WriteHighlightedLine(
        IRenderContext clip, int x, int row, string line, StyledText? styled, Style baseStyle,
        int selStart, int selEnd, bool breakSelected,
        IReadOnlyList<TextHighlight>? matches, int first, int last, int current,
        Style selection, Style match, Style currentMatch,
        IReadOnlyList<TextMark>? marks, int firstMark, int lastMark, ColorProfile profile)
    {
        int pos = 0, cell = x, k = first, m = firstMark;
        while (pos < line.Length)
        {
            // Matches are ordered and do not overlap, so one that ended is never revisited;
            // nor is a mark.
            while (k < last && Math.Min(matches![k].EndCol, line.Length) <= pos) k++;
            while (m < lastMark && Math.Min(marks![m].EndCol, line.Length) <= pos) m++;

            int next = line.Length;
            Style overlay = default;
            if (selStart < selEnd && pos >= selStart && pos < selEnd)
            {
                overlay = selection;
                next = selEnd;
            }
            else
            {
                if (selStart < selEnd && selStart > pos) next = selStart;
                bool inMatch = false;
                if (k < last)
                {
                    int ms = Math.Max(matches![k].StartCol, 0), me = Math.Min(matches[k].EndCol, line.Length);
                    if (pos >= ms) { overlay = k == current ? currentMatch : match; next = Math.Min(next, me); inMatch = true; }
                    else next = Math.Min(next, ms);
                }
                // A mark draws under a match: it only fills what no match covers, up to
                // where the next match (bounded above) begins.
                if (!inMatch && m < lastMark)
                {
                    int ms = Math.Max(marks![m].StartCol, 0), me = Math.Min(marks[m].EndCol, line.Length);
                    if (pos >= ms) { overlay = Theme.ResolveMark(marks[m].Style, profile); next = Math.Min(next, me); }
                    else next = Math.Min(next, ms);
                }
            }
            next = Math.Min(Math.Max(next, pos + 1), line.Length); // a degenerate range never stalls the walk
            next = ClusterEnd(line, pos, next);
            cell += WriteRun(clip, cell, row, line, styled, pos, next, baseStyle, overlay);
            pos = next;
        }
        if (breakSelected)
            clip.Write(cell, row, " ", StyledWriter.Lay(selection, baseStyle));
    }

    /// <summary>
    /// <paramref name="end"/> moved on to the end of the grapheme cluster it falls inside, as
    /// <see cref="StyledWriter"/> does for a span: a flag or an emoji sequence drawn as two
    /// writes is not the glyph it was, so a cluster belongs to the run it starts in.
    /// </summary>
    private static int ClusterEnd(string line, int start, int end)
    {
        if (TextUtils.IsPrintableAscii(line.AsSpan(start, end - start)) && (end >= line.Length || line[end] < 0x80))
            return end;
        int i = start;
        while (i < end) i += TextUtils.NextCluster(line.AsSpan(i), out _);
        return Math.Min(i, line.Length);
    }

    /// <summary>Index of the first highlight whose row is at least <paramref name="row"/>.</summary>
    private static int FirstHighlightAtOrAfter(IReadOnlyList<TextHighlight> highlights, int row)
    {
        int lo = 0, hi = highlights.Count;
        while (lo < hi)
        {
            int mid = lo + ((hi - lo) >> 1);
            if (highlights[mid].Row < row) lo = mid + 1; else hi = mid;
        }
        return lo;
    }

    /// <summary>Index of the first mark whose row is at least <paramref name="row"/>.</summary>
    private static int FirstMarkAtOrAfter(IReadOnlyList<TextMark> marks, int row)
    {
        int lo = 0, hi = marks.Count;
        while (lo < hi)
        {
            int mid = lo + ((hi - lo) >> 1);
            if (marks[mid].Row < row) lo = mid + 1; else hi = mid;
        }
        return lo;
    }

    /// <summary>
    /// Renders visible lines into the allocated region.
    /// Lines outside <c>[ScrollRow, ScrollRow + height)</c> are not drawn.
    /// When focused, the cursor position is highlighted with reverse-video.
    /// </summary>
    public void Render(IRenderContext ctx)
    {
        var region = ctx.Region;
        if (region.Width <= 0 || region.Height <= 0) return;

        int gutter = GutterWidth;
        if (gutter == 0)
        {
            RenderText(ctx, region);
            return;
        }

        // The text lives in what the gutter leaves, laid out as if that were the whole
        // area; a gutter as wide as the area leaves no text at all.
        var gutterClip = gutter < region.Width ? ctx : new SubRenderContext(ctx, region);
        DrawGutter(gutterClip, region, gutter);
        if (gutter < region.Width)
            RenderText(ctx, new Region(region.Col + gutter, region.Row, region.Width - gutter, region.Height));
    }

    private void DrawGutter(IRenderContext ctx, Region region, int width)
    {
        var style = GutterStyle.Inherit(Style.Inherit(ctx.Theme.BaseStyle));
        int digits = LineNumbers ? NumberDigits : 0;
        int numberCol = region.Col + (GutterMarkers is null ? 0 : 1);
        var blank = TextUtils.Spaces(width);
        for (var rowOffset = 0; rowOffset < region.Height; rowOffset++)
        {
            var lineIdx = ScrollRow + rowOffset;
            var absRow = region.Row + rowOffset;
            // The cursor row's gutter takes the row's tint and loses its faintness, as Vim's
            // CursorLineNr does; the tint's underline (the colourless fallback) stays off it.
            var rowStyle = style;
            if (HasFocus && HighlightCursorLine && lineIdx == CursorRow)
                rowStyle = ctx.Theme.ResolveCursorLine(ctx.ColorProfile).UnsetUnderline().Faint(false).Inherit(style);
            ctx.Write(region.Col, absRow, blank, rowStyle);
            if (lineIdx < 0 || lineIdx >= Lines.Count) continue;

            if (LineNumbers)
                ctx.Write(numberCol, absRow, (lineIdx + 1).ToString(System.Globalization.CultureInfo.InvariantCulture).PadLeft(digits), rowStyle);
            if (GutterMarkers is { } markers && markers.TryGetValue(lineIdx, out var marker) && marker is not null)
                StyledWriter.WriteLine(ctx, region.Col, absRow, marker, 0, marker.PlainText.Length, 1, rowStyle, out _);
        }
    }

    private void RenderText(IRenderContext ctx, Region region)
    {
        var effectiveStyle = Style.Inherit(ctx.Theme.BaseStyle);
        var fill = TextUtils.Spaces(region.Width);

        // One sideways scroll for every line, as an editor does, chosen to keep the
        // cursor in view. CursorCol indexes UTF-16 units, but the terminal cursor is
        // placed in columns, so the offset is the visual width of the text before it.
        int cursorCol = 0, scroll = 0;
        if (HasFocus && CursorRow >= 0 && CursorRow < Lines.Count)
        {
            var cursorLine = Lines[CursorRow];
            cursorCol = TextUtils.VisualWidth(cursorLine.AsSpan(0, Math.Clamp(CursorCol, 0, cursorLine.Length)));
            scroll    = TextInput.HorizontalScroll(cursorCol, region.Width);
        }

        // Built only when there is an anchor: normalising the state walks the text, which a
        // focused area with no selection has no reason to pay for every frame.
        TextAreaState? selection = HasFocus && SelectionAnchor is not null
            ? new TextAreaState(Lines, SelectionEnd?.Row ?? CursorRow, SelectionEnd?.Col ?? CursorCol, MaxLines, SelectionAnchor)
            : null;
        bool selecting = selection is { HasSelection: true };
        var matches = Highlights is { Count: > 0 } ? Highlights : null;
        // Theme lookups and the first visible match, once per frame rather than per line.
        Style selectionStyle = default, matchStyle = default, currentStyle = default, tint = default;
        int nextMatch = 0;
        if (selecting) selectionStyle = ctx.Theme.ResolveSelection(ctx.ColorProfile);
        if (matches is not null)
        {
            matchStyle = ctx.Theme.ResolveSearchMatch(ctx.ColorProfile);
            currentStyle = ctx.Theme.ResolveCurrentSearchMatch(ctx.ColorProfile);
            nextMatch = FirstHighlightAtOrAfter(matches, ScrollRow);
        }
        var marks = Marks is { Count: > 0 } ? Marks : null;
        int nextMark = marks is null ? 0 : FirstMarkAtOrAfter(marks, ScrollRow);
        bool tintCursorLine = HasFocus && HighlightCursorLine;
        if (tintCursorLine) tint = ctx.Theme.ResolveCursorLine(ctx.ColorProfile);
        bool overlays = selecting || matches is not null || marks is not null;
        var clipped = scroll > 0 || overlays ? new SubRenderContext(ctx, region) : ctx;

        for (var rowOffset = 0; rowOffset < region.Height; rowOffset++)
        {
            var lineIdx = ScrollRow + rowOffset;
            var absRow = region.Row + rowOffset;

            var lineStyle = tintCursorLine && lineIdx == CursorRow
                ? tint.Inherit(effectiveStyle)
                : effectiveStyle;

            // Fill row background first
            ctx.Write(region.Col, absRow, fill, lineStyle);

            if (lineIdx >= Lines.Count) continue; // past end of document — blank row

            var line = Lines[lineIdx];

            // This line's matches are the run of entries with its row.
            int firstMatch = 0, lastMatch = 0;
            if (matches is not null)
            {
                while (nextMatch < matches.Count && matches[nextMatch].Row < lineIdx) nextMatch++;
                firstMatch = lastMatch = nextMatch;
                while (lastMatch < matches.Count && matches[lastMatch].Row == lineIdx) lastMatch++;
            }

            // And its marks, the same way. A mark that runs to the edge fills the row from
            // where it starts, past the text, before the text is drawn over it.
            int firstMark = 0, lastMark = 0;
            if (marks is not null)
            {
                while (nextMark < marks.Count && marks[nextMark].Row < lineIdx) nextMark++;
                firstMark = lastMark = nextMark;
                while (lastMark < marks.Count && marks[lastMark].Row == lineIdx) lastMark++;
                if (lastMark > firstMark && marks[lastMark - 1] is { FillsToEdge: true } edge)
                {
                    int from = Math.Clamp(edge.StartCol, 0, line.Length);
                    int start = Math.Max(region.Col, region.Col - scroll + TextUtils.VisualWidth(line.AsSpan(0, from)));
                    int width = region.Col + region.Width - start;
                    if (width > 0)
                        ctx.Write(start, absRow, TextUtils.Spaces(width),
                            StyledWriter.Lay(Theme.ResolveMark(edge.Style, ctx.ColorProfile), lineStyle));
                }
            }

            bool inSelection = selection is { HasSelection: true } sel0
                && lineIdx >= sel0.SelectionStart.Row && lineIdx <= sel0.SelectionEnd.Row;
            if (inSelection || lastMatch > firstMatch || lastMark > firstMark)
            {
                int selStart = 0, selEnd = 0;
                bool breakSelected = false;
                if (inSelection)
                {
                    var ((r1, c1), (r2, c2)) = (selection!.SelectionStart, selection.SelectionEnd);
                    selStart = lineIdx == r1 ? c1 : 0;
                    selEnd   = lineIdx == r2 ? c2 : line.Length;
                    breakSelected = lineIdx < r2;
                }
                WriteHighlightedLine(clipped, region.Col - scroll, absRow, line, StyledFor(lineIdx, line), lineStyle,
                    selStart, selEnd, breakSelected, matches, firstMatch, lastMatch, CurrentHighlight,
                    selectionStyle, matchStyle, currentStyle, marks, firstMark, lastMark, ctx.ColorProfile);
            }
            else if (line.Length > 0)
            {
                if (StyledFor(lineIdx, line) is { } styled)
                {
                    if (scroll == 0)
                        StyledWriter.WriteLine(ctx, region.Col, absRow, styled, 0, line.Length, region.Width, lineStyle, out _);
                    else
                        StyledWriter.WriteLine(clipped, region.Col - scroll, absRow, styled, 0, line.Length, Unbounded, lineStyle, out _);
                }
                else if (scroll == 0)
                    ctx.Write(region.Col, absRow, TextUtils.TruncateToWidth(line, region.Width), lineStyle);
                else
                    clipped.Write(region.Col - scroll, absRow, line, lineStyle);
            }

            if (HasFocus && lineIdx == CursorRow)
                ctx.SetCursorDescriptor(new(true, region.Col + cursorCol - scroll, absRow)
                {
                    Shape = CursorShape,
                    Blink = CursorBlink,
                });
        }
    }
}

/// <summary>
/// Was dispatched when a <see cref="TextArea"/> document or cursor position changed, back
/// when widgets emitted messages through a callback. Nothing raises it now —
/// <see cref="TextArea.Update"/> returns the edited widget directly.
/// </summary>
[Obsolete("Unused since widgets stopped emitting messages. TextArea.Update returns the next widget; store that instead.")]
public sealed record TextAreaChangedMsg(
    TextArea Source,
    IReadOnlyList<string> NewLines,
    int NewCursorRow,
    int NewCursorCol) : IMsg;