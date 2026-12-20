namespace ConsoleForge.Core;

/// <summary>
/// Multi-line text editing as a pure value: a list of lines, a cursor row and column,
/// and one function from a <see cref="KeyMsg"/> to the next state.
/// </summary>
/// <remarks>
/// <para>
/// Intra-line editing is <see cref="TextInputState"/>'s, not a second copy of it: for any
/// key that stays on one line, this builds a <see cref="TextInputState"/> over the current
/// line, hands it the key, and splices the result back. Grapheme clusters, word jumps and
/// kill-to-edge therefore behave identically in both, and an emoji moves as one unit here
/// too. What this owns is the part that crosses lines — Up and Down, Enter splitting a
/// line, Backspace at column 0 joining to the previous line, Delete at end-of-line pulling
/// the next one up.
/// </para>
/// <code>
/// sealed record Model(TextAreaState Body) : IModel
/// {
///     public Step Update(IMsg msg) => msg switch
///     {
///         KeyMsg k => (this with { Body = Body.HandleKey(k) }, null),
///         _        => (this, null),
///     };
/// }
/// </code>
/// <para>
/// <see cref="CursorCol"/> is an index into the current line in UTF-16 code units, kept on
/// a grapheme cluster boundary, and <see cref="CursorRow"/> is always a real line. Both are
/// normalised on construction and on every <c>with</c>, so no copy lands out of range or
/// mid-cluster. There is always at least one line: an empty document is one empty line.
/// </para>
/// <para>
/// <b>Selection</b> works as in <see cref="TextInputState"/>, across lines: an anchor
/// <c>(row, column)</c> beside the cursor, Shift with Left, Right, Up, Down, Home, End,
/// Ctrl+Left, Ctrl+Right, Ctrl+A or Ctrl+E extending it, plain movement dropping it, and
/// typing, Enter, <see cref="Insert"/> (paste), Backspace, Delete and the word deletions
/// acting on it first. Both ends sit on grapheme cluster boundaries. Ctrl+C, Ctrl+X and
/// Ctrl+V are not handled by <see cref="HandleKey"/>; bind them to <see cref="Copy"/>,
/// <see cref="Cut"/> and <see cref="Insert"/>, and Ctrl+A to <see cref="SelectAll"/> if you
/// want it to select rather than jump to the line start.
/// </para>
/// <para>
/// Scrolling is not here. It needs a viewport height, which is a layout result — see
/// <see cref="ListState"/>, which carries one, or <c>TextArea.ComputeScrollRow</c>.
/// </para>
/// </remarks>
public sealed record TextAreaState
{
    private readonly IReadOnlyList<string> _lines = [""];
    private readonly int _cursorRow;
    private readonly int _cursorCol;
    private readonly (int Row, int Col)? _anchor;

    /// <summary>
    /// The document, one string per logical line. Never null and never empty — an empty
    /// document is a single empty line. Contains no newline characters.
    /// </summary>
    public IReadOnlyList<string> Lines
    {
        get => _lines;
        init
        {
            (_lines, _cursorRow, _cursorCol, _anchor) = Normalize(value, _cursorRow, _cursorCol, _anchor);
        }
    }

    /// <summary>Cursor line, always within <c>[0, Lines.Count - 1]</c>.</summary>
    public int CursorRow
    {
        get => _cursorRow;
        init
        {
            (_lines, _cursorRow, _cursorCol, _anchor) = Normalize(_lines, value, _cursorCol, _anchor);
        }
    }

    /// <summary>
    /// Cursor column as an index into <c>Lines[CursorRow]</c>, on a grapheme cluster
    /// boundary and within <c>[0, line.Length]</c>.
    /// </summary>
    public int CursorCol
    {
        get => _cursorCol;
        init
        {
            (_lines, _cursorRow, _cursorCol, _anchor) = Normalize(_lines, _cursorRow, value, _anchor);
        }
    }

    /// <summary>
    /// The end of the selection that stays put while the cursor moves, as a row and a column
    /// into that row's line, on a grapheme cluster boundary; null when nothing is selected
    /// (an anchor equal to the cursor selects nothing and is stored as null).
    /// </summary>
    public (int Row, int Col)? SelectionAnchor
    {
        get => _anchor;
        init
        {
            (_lines, _cursorRow, _cursorCol, _anchor) = Normalize(_lines, _cursorRow, _cursorCol, value);
        }
    }

    /// <summary>True when the anchor and the cursor differ, so some text is selected.</summary>
    public bool HasSelection => _anchor is not null;

    /// <summary>Start of the selection, the earlier of anchor and cursor; the cursor when nothing is selected.</summary>
    public (int Row, int Col) SelectionStart =>
        _anchor is { } a && a.CompareTo((_cursorRow, _cursorCol)) < 0 ? a : (_cursorRow, _cursorCol);

    /// <summary>End of the selection (exclusive), the later of anchor and cursor; the cursor when nothing is selected.</summary>
    public (int Row, int Col) SelectionEnd =>
        _anchor is { } a && a.CompareTo((_cursorRow, _cursorCol)) > 0 ? a : (_cursorRow, _cursorCol);

    /// <summary>
    /// The selected text with lines joined by a line feed; an empty string when nothing is
    /// selected. This is what <see cref="Copy"/> puts on the clipboard.
    /// </summary>
    public string SelectedText
    {
        get
        {
            var ((r1, c1), (r2, c2)) = (SelectionStart, SelectionEnd);
            if (r1 == r2) return _lines[r1][c1..c2];

            var sb = new System.Text.StringBuilder(_lines[r1][c1..]);
            for (int r = r1 + 1; r < r2; r++) sb.Append('\n').Append(_lines[r]);
            return sb.Append('\n').Append(_lines[r2][..c2]).ToString();
        }
    }

    /// <summary>
    /// Maximum number of lines. 0 means unlimited. At the limit, Enter does nothing.
    /// </summary>
    public int MaxLines { get; init; }

    /// <summary>An empty document: one empty line, cursor at the start.</summary>
    public TextAreaState() { }

    /// <summary>
    /// A document holding <paramref name="lines"/>, with the cursor clamped into range and
    /// snapped to a cluster boundary.
    /// </summary>
    /// <param name="lines">Initial lines. Null or empty becomes a single empty line.</param>
    /// <param name="cursorRow">Initial cursor line.</param>
    /// <param name="cursorCol">Initial cursor column.</param>
    /// <param name="maxLines">Line limit; 0 is unlimited.</param>
    /// <param name="selectionAnchor">
    /// The fixed end of a selection, clamped and snapped like the cursor; null, or equal to the
    /// cursor, selects nothing.
    /// </param>
    public TextAreaState(
        IReadOnlyList<string>? lines,
        int cursorRow = 0,
        int cursorCol = 0,
        int maxLines = 0,
        (int Row, int Col)? selectionAnchor = null)
    {
        (_lines, _cursorRow, _cursorCol, _anchor) = Normalize(lines, cursorRow, cursorCol, selectionAnchor);
        MaxLines = Math.Max(0, maxLines);
    }

    /// <summary>True when the document is a single empty line.</summary>
    public bool IsEmpty => _lines.Count == 1 && _lines[0].Length == 0;

    /// <summary>The line the cursor is on.</summary>
    public string CurrentLine => _lines[_cursorRow];

    /// <summary>The document as one string, lines joined with <paramref name="newline"/>.</summary>
    /// <param name="newline">Separator to join with. Defaults to a line feed.</param>
    public string Text(string newline = "\n") => string.Join(newline, _lines);

    // ── The reducer ───────────────────────────────────────────────────────────

    /// <summary>
    /// Apply one key press. Returns this same instance when the key is not an editing key
    /// or the edit would be a no-op, so a caller can compare by reference to detect
    /// "nothing happened".
    /// </summary>
    /// <param name="key">The key event to interpret.</param>
    public TextAreaState HandleKey(KeyMsg key)
    {
        if (key is null) return this;

        // Movement first: Shift turns it into selecting, and no Shift drops the selection.
        // The cursor goes where the key sends it with no selection in play, then the anchor
        // is put back (or started at the old cursor, or dropped).
        if (IsMovement(key))
        {
            var bare = _anchor is null ? this : new TextAreaState(_lines, _cursorRow, _cursorCol, MaxLines);
            var moved = bare.MoveCursor(key with { Shift = false });
            (int Row, int Col)? anchor = key.Shift ? _anchor ?? (_cursorRow, _cursorCol) : null;
            if (anchor == (moved._cursorRow, moved._cursorCol)) anchor = null;

            var next = new TextAreaState(moved._lines, moved._cursorRow, moved._cursorCol, MaxLines, anchor);
            return next == this ? this : next;
        }

        // A selection is what Backspace, Delete and the word deletions remove, and what
        // typing and Enter replace; the rules below only apply with nothing selected.
        if (HasSelection)
        {
            if (key.Key is ConsoleKey.Backspace or ConsoleKey.Delete || (key.Ctrl && key.Key == ConsoleKey.W))
                return DeleteSelection();

            if (key.Key == ConsoleKey.Enter)
            {
                // A split the line limit refuses must not leave the deletion half done.
                var cleared = DeleteSelection();
                var split = cleared.SplitLine();
                return ReferenceEquals(split, cleared) ? this : split;
            }

            if (TextInputState.IsPrintable(key)) return DeleteSelection().HandleKey(key);
        }

        switch (key.Key)
        {
            case ConsoleKey.Enter:
                return SplitLine();

            case ConsoleKey.Backspace when _cursorCol == 0:
                return JoinWithPrevious();

            case ConsoleKey.Delete when _cursorCol == CurrentLine.Length:
                return JoinWithNext();
        }

        return EditLine(key);
    }

    /// <summary>Whether <paramref name="key"/> moves the cursor, and so selects with Shift.</summary>
    private static bool IsMovement(KeyMsg key) =>
        key.Key is ConsoleKey.LeftArrow or ConsoleKey.RightArrow or ConsoleKey.UpArrow
            or ConsoleKey.DownArrow or ConsoleKey.Home or ConsoleKey.End
        || (key.Ctrl && key.Key is ConsoleKey.A or ConsoleKey.E);

    /// <summary>One movement key applied to this state, which has no selection of its own to consider.</summary>
    private TextAreaState MoveCursor(KeyMsg key)
    {
        switch (key.Key)
        {
            case ConsoleKey.UpArrow:
                return _cursorRow == 0 ? this : MoveToRow(_cursorRow - 1);

            case ConsoleKey.DownArrow:
                return _cursorRow >= _lines.Count - 1 ? this : MoveToRow(_cursorRow + 1);

            case ConsoleKey.LeftArrow when _cursorCol == 0 && !key.Ctrl:
                // Off the left edge: end of the previous line.
                return _cursorRow == 0
                    ? this
                    : new TextAreaState(_lines, _cursorRow - 1, _lines[_cursorRow - 1].Length, MaxLines);

            case ConsoleKey.RightArrow when _cursorCol == CurrentLine.Length && !key.Ctrl:
                // Off the right edge: start of the next line.
                return _cursorRow >= _lines.Count - 1
                    ? this
                    : new TextAreaState(_lines, _cursorRow + 1, 0, MaxLines);
        }

        return EditLine(key);
    }

    /// <summary>Everything else is editing within one line, which TextInputState already does.</summary>
    private TextAreaState EditLine(KeyMsg key)
    {
        var before = new TextInputState(CurrentLine, _cursorCol);
        var after = before.HandleKey(key);
        if (ReferenceEquals(after, before)) return this;

        return new TextAreaState(ReplaceLine(_cursorRow, after.Value), _cursorRow, after.Cursor, MaxLines);
    }

    // ── Explicit edits ────────────────────────────────────────────────────────

    /// <summary>
    /// Split the current line at the cursor, moving the tail onto a new line below and
    /// putting the cursor at its start. A no-op at <see cref="MaxLines"/>.
    /// </summary>
    public TextAreaState SplitLine()
    {
        if (MaxLines > 0 && _lines.Count >= MaxLines) return this;

        var line = CurrentLine;
        var next = new List<string>(_lines.Count + 1);
        for (int i = 0; i < _lines.Count; i++)
        {
            if (i != _cursorRow) { next.Add(_lines[i]); continue; }
            next.Add(line[.._cursorCol]);
            next.Add(line[_cursorCol..]);
        }
        return new TextAreaState(next, _cursorRow + 1, 0, MaxLines);
    }

    /// <summary>
    /// Append the current line to the previous one and remove it, leaving the cursor at
    /// the join. A no-op on the first line.
    /// </summary>
    public TextAreaState JoinWithPrevious()
    {
        if (_cursorRow == 0) return this;

        int landing = _lines[_cursorRow - 1].Length;
        var next = new List<string>(_lines);
        next[_cursorRow - 1] += next[_cursorRow];
        next.RemoveAt(_cursorRow);
        return new TextAreaState(next, _cursorRow - 1, landing, MaxLines);
    }

    /// <summary>
    /// Append the next line to the current one and remove it, leaving the cursor where it
    /// was. A no-op on the last line.
    /// </summary>
    public TextAreaState JoinWithNext()
    {
        if (_cursorRow >= _lines.Count - 1) return this;

        var next = new List<string>(_lines);
        next[_cursorRow] += next[_cursorRow + 1];
        next.RemoveAt(_cursorRow + 1);
        return new TextAreaState(next, _cursorRow, _cursorCol, MaxLines);
    }

    /// <summary>
    /// Insert <paramref name="text"/> at the cursor, splitting into new lines on every
    /// line feed; a selection is replaced by it. Use this for paste, where text arrives as a block rather than as keys.
    /// </summary>
    /// <param name="text">Text to insert. Null or empty leaves the state unchanged.</param>
    public TextAreaState Insert(string text)
    {
        if (string.IsNullOrEmpty(text)) return this;
        if (HasSelection) return DeleteSelection().Insert(text);

        var parts = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        if (parts.Length == 1)
        {
            var edited = new TextInputState(CurrentLine, _cursorCol).Insert(text);
            return new TextAreaState(ReplaceLine(_cursorRow, edited.Value), _cursorRow, edited.Cursor, MaxLines);
        }

        var line = CurrentLine;
        string head = line[.._cursorCol], tail = line[_cursorCol..];

        var next = new List<string>(_lines.Count + parts.Length);
        for (int i = 0; i < _cursorRow; i++) next.Add(_lines[i]);
        next.Add(head + parts[0]);
        for (int i = 1; i < parts.Length - 1; i++) next.Add(parts[i]);
        next.Add(parts[^1] + tail);
        for (int i = _cursorRow + 1; i < _lines.Count; i++) next.Add(_lines[i]);

        // MaxLines caps a paste rather than rejecting it: the document keeps what fits.
        if (MaxLines > 0 && next.Count > MaxLines) next.RemoveRange(MaxLines, next.Count - MaxLines);

        return new TextAreaState(next, _cursorRow + parts.Length - 1, parts[^1].Length, MaxLines);
    }

    /// <summary>
    /// Delete the selected text, across lines if it spans them, and put the cursor where it
    /// started. Returns this instance when nothing is selected.
    /// </summary>
    public TextAreaState DeleteSelection()
    {
        if (!HasSelection) return this;

        var ((r1, c1), (r2, c2)) = (SelectionStart, SelectionEnd);
        var next = new List<string>(_lines.Count - (r2 - r1));
        for (int i = 0; i < r1; i++) next.Add(_lines[i]);
        next.Add(_lines[r1][..c1] + _lines[r2][c2..]);
        for (int i = r2 + 1; i < _lines.Count; i++) next.Add(_lines[i]);
        return new TextAreaState(next, r1, c1, MaxLines);
    }

    /// <summary>Select the whole document, with the cursor at the end. A no-op on an empty one.</summary>
    public TextAreaState SelectAll()
    {
        if (IsEmpty) return this;

        int last = _lines.Count - 1;
        var all = new TextAreaState(_lines, last, _lines[last].Length, MaxLines, (0, 0));
        return all == this ? this : all;
    }

    /// <summary>
    /// Copy the selection. The state comes back unchanged, with a <see cref="Cmd.SetClipboard"/>
    /// for <see cref="SelectedText"/> (lines joined by a line feed); with nothing selected the
    /// command is null — an empty copy would wipe the clipboard.
    /// </summary>
    public (TextAreaState State, ICmd? Cmd) Copy() =>
        HasSelection ? (this, Cmd.SetClipboard(SelectedText)) : (this, null);

    /// <summary>
    /// Cut the selection: the state without it (the cursor at its start), and a
    /// <see cref="Cmd.SetClipboard"/> for the text removed. With nothing selected nothing is
    /// removed and the command is null.
    /// </summary>
    public (TextAreaState State, ICmd? Cmd) Cut() =>
        HasSelection ? (DeleteSelection(), Cmd.SetClipboard(SelectedText)) : (this, null);

    /// <summary>Empty the document and reset the cursor.</summary>
    public TextAreaState Clear() =>
        IsEmpty && _cursorRow == 0 && _cursorCol == 0 ? this : new TextAreaState(null, 0, 0, MaxLines);

    /// <inheritdoc/>
    public override string ToString() => Text();

    // ── Internals ─────────────────────────────────────────────────────────────

    /// <summary>
    /// Move to <paramref name="row"/>, keeping the column where it can sit on that line.
    /// The column is re-snapped to a cluster boundary by the constructor, so landing
    /// inside an emoji on a shorter line is not possible.
    /// </summary>
    private TextAreaState MoveToRow(int row) =>
        new(_lines, row, Math.Min(_cursorCol, _lines[row].Length), MaxLines);

    private List<string> ReplaceLine(int row, string text)
    {
        var next = new List<string>(_lines)
        {
            [row] = text
        };
        return next;
    }

    /// <summary>
    /// Reconciles the document and the cursor together. Every constructor and every init
    /// accessor funnels through here, so no combination of them can produce a cursor off
    /// the end of the document, past the end of its line, or inside a grapheme cluster.
    /// </summary>
    private static (IReadOnlyList<string> Lines, int Row, int Col, (int Row, int Col)? Anchor) Normalize(
        IReadOnlyList<string>? lines, int row, int col, (int Row, int Col)? anchor)
    {
        // A document always has a line to put the cursor on.
        IReadOnlyList<string> safe = lines is { Count: > 0 } ? lines : [""];

        // A null entry would crash the first indexer that touched it; treat it as empty.
        for (int i = 0; i < safe.Count; i++)
        {
            if (safe[i] is not null) continue;
            var patched = new List<string>(safe);
            for (int j = 0; j < patched.Count; j++) patched[j] ??= "";
            safe = patched;
            break;
        }

        row = Math.Clamp(row, 0, safe.Count - 1);

        // Reuse TextInputState's cluster-boundary snapping rather than repeating it: the
        // column means the same thing there, on the line it belongs to.
        col = new TextInputState(safe[row], col).Cursor;

        // An anchor is normalised the same way, and one that lands on the cursor selects
        // nothing, so it is stored as null: two states that differ only in that would
        // otherwise compare unequal.
        (int Row, int Col)? settled = null;
        if (anchor is var (ar, ac))
        {
            ar = Math.Clamp(ar, 0, safe.Count - 1);
            settled = (ar, new TextInputState(safe[ar], ac).Cursor);
            if (settled == (row, col)) settled = null;
        }

        return (safe, row, col, settled);
    }
}