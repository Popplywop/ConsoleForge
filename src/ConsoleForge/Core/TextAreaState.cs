using System.Runtime.InteropServices;
using ConsoleForge.Layout;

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
/// <b>Undo and redo</b> are part of the state, as in <see cref="TextInputState"/>: Ctrl+Z is
/// <see cref="Undo"/>, Ctrl+Y and Ctrl+Shift+Z (which needs a terminal that reports modifiers,
/// such as one speaking the Kitty protocol) are <see cref="Redo"/>. Each edit through
/// <see cref="HandleKey"/>, <see cref="SplitLine"/>, <see cref="JoinWithPrevious"/>,
/// <see cref="JoinWithNext"/>, <see cref="Insert"/>, <see cref="DeleteSelection"/> and
/// <see cref="Cut"/> is a step holding only the lines it removed and inserted plus the cursor and
/// selection before and after, so <see cref="Undo"/> restores both and memory depends on the
/// size of the edits, not of the document: a 3000-line document costs the same per step as a
/// one-line one. Consecutive typed characters, consecutive Backspaces and consecutive Deletes
/// each form one step; a cursor move, Enter, a paste, a cut, a replaced selection or a switch
/// between those kinds ends the run. There is no clock: a pause does not end a run. At most
/// <see cref="MaxUndo"/> steps are kept; a new edit after an undo discards what could be redone.
/// Replacing the document with <c>with { Lines = … }</c> or a constructor, and
/// <see cref="Clear"/>, are not edits and start with empty history; call
/// <see cref="ClearHistory"/> after loading text that Ctrl+Z should not unwind. History is not
/// part of equality.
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

    // Undo bookkeeping. Not readonly: Attach stamps it onto a state this reducer just built.
    private UndoHistory<TextAreaEdit>? _history;
    private int _maxUndo = DefaultMaxUndo;

    /// <summary>The default for <see cref="MaxUndo"/>: 100 steps.</summary>
    public const int DefaultMaxUndo = 100;

    /// <summary>
    /// The document, one string per logical line. Never null and never empty — an empty
    /// document is a single empty line. Contains no newline characters.
    /// </summary>
    /// <remarks>
    /// A list given to a constructor or set here is kept, not copied, and is checked for null entries
    /// once, at that moment. Do not change it afterwards: until the first edit or move along a line,
    /// it is this state's document too. From then on states share a list of the reducer's own.
    /// </remarks>
    public IReadOnlyList<string> Lines
    {
        get => _lines;
        init
        {
            // Replacing the document invalidates every recorded step, which describe edits to
            // the old one; applying one to the new would corrupt it.
            _history = null;
            (_lines, _cursorRow, _cursorCol, _anchor) = Normalize(value, _cursorRow, _cursorCol, _anchor);
        }
    }

    /// <summary>Cursor line, always within <c>[0, Lines.Count - 1]</c>.</summary>
    public int CursorRow
    {
        get => _cursorRow;
        init
        {
            (_lines, _cursorRow, _cursorCol, _anchor) = Normalize(_lines, value, _cursorCol, _anchor, linesChecked: true);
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
            (_lines, _cursorRow, _cursorCol, _anchor) = Normalize(_lines, _cursorRow, value, _anchor, linesChecked: true);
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
            (_lines, _cursorRow, _cursorCol, _anchor) = Normalize(_lines, _cursorRow, _cursorCol, value, linesChecked: true);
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

    /// <summary>
    /// The most undo steps kept, 100 by default; the oldest is dropped past it. 0 turns history
    /// off: nothing is recorded, <see cref="Undo"/> does nothing, and any history is discarded.
    /// A step costs the lines it removed and inserted plus a few dozen bytes, whatever the
    /// size of the document — though one step can be large when one edit is, such as pasting or
    /// cutting a whole file.
    /// </summary>
    public int MaxUndo
    {
        get => _maxUndo;
        init
        {
            _maxUndo = Math.Max(0, value);
            _history = _history?.Limit(_maxUndo);
        }
    }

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
        : this(Normalize(lines, cursorRow, cursorCol, selectionAnchor), maxLines) { }

    private TextAreaState(
        (IReadOnlyList<string> Lines, int Row, int Col, (int Row, int Col)? Anchor) normalized, int maxLines)
    {
        (_lines, _cursorRow, _cursorCol, _anchor) = normalized;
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
        if (UndoKeys.IsUndo(key)) return Undo();
        if (UndoKeys.IsRedo(key)) return Redo();
        return Track(HandleKeyCore(key), UndoKeys.Classify(key, HasSelection));
    }

    private TextAreaState HandleKeyCore(KeyMsg key)
    {
        if (key is null) return this;

        // Movement first: Shift turns it into selecting, and no Shift drops the selection.
        // The cursor goes where the key sends it with no selection in play, then the anchor
        // is put back (or started at the old cursor, or dropped).
        if (IsMovement(key))
        {
            var bare = _anchor is null ? this : Own(_lines, _cursorRow, _cursorCol, MaxLines);
            var moved = bare.MoveCursor(key with { Shift = false });
            (int Row, int Col)? anchor = key.Shift ? _anchor ?? (_cursorRow, _cursorCol) : null;
            if (anchor == (moved._cursorRow, moved._cursorCol)) anchor = null;

            var next = Own(moved._lines, moved._cursorRow, moved._cursorCol, MaxLines, anchor);
            return next == this ? this : next;
        }

        // A selection is what Backspace, Delete and the word deletions remove, and what
        // typing and Enter replace; the rules below only apply with nothing selected.
        if (HasSelection)
        {
            if (key.Key is ConsoleKey.Backspace or ConsoleKey.Delete || (key.Ctrl && key.Key == ConsoleKey.W))
                return DeleteSelectionCore();

            if (key.Key == ConsoleKey.Enter)
            {
                // A split the line limit refuses must not leave the deletion half done.
                var ((r1, c1), (r2, c2)) = (SelectionStart, SelectionEnd);
                if (MaxLines > 0 && _lines.Count - (r2 - r1) >= MaxLines) return this;

                // In one go for the reason InsertCore gives.
                var next = TextAreaEdit.ReplaceRows(_lines, r1, r2, [_lines[r1][..c1], _lines[r2][c2..]]);
                return Own(next, r1 + 1, 0, MaxLines);
            }

            if (TextInputState.IsPrintable(key)) return InsertCore(key.Character!.Value.ToString());
        }

        switch (key.Key)
        {
            case ConsoleKey.Enter:
                return SplitLineCore();

            case ConsoleKey.Backspace when _cursorCol == 0:
                return JoinWithPreviousCore();

            case ConsoleKey.Delete when _cursorCol == CurrentLine.Length:
                return JoinWithNextCore();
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
                    : Own(_lines, _cursorRow - 1, _lines[_cursorRow - 1].Length, MaxLines);

            case ConsoleKey.RightArrow when _cursorCol == CurrentLine.Length && !key.Ctrl:
                // Off the right edge: start of the next line.
                return _cursorRow >= _lines.Count - 1
                    ? this
                    : Own(_lines, _cursorRow + 1, 0, MaxLines);
        }

        return EditLine(key);
    }

    /// <summary>Everything else is editing within one line, which TextInputState already does.</summary>
    private TextAreaState EditLine(KeyMsg key)
    {
        var before = new TextInputState(CurrentLine, _cursorCol);
        var after = before.HandleKeyCore(key);
        if (ReferenceEquals(after, before)) return this;

        // The cursor moved along the line: the document is the same one, not a copy of it. An app's own
        // list is copied, once, so that an app which refills it from this state's Lines does not empty both.
        if (ReferenceEquals(after.Value, before.Value))
        {
            if (after.Cursor == before.Cursor) return this;
            return Own(_lines is OwnLines ? _lines : new OwnLines(_lines), _cursorRow, after.Cursor, MaxLines);
        }
        return Own(ReplaceLine(_cursorRow, after.Value), _cursorRow, after.Cursor, MaxLines);
    }

    // ── Explicit edits ────────────────────────────────────────────────────────

    /// <summary>
    /// Split the current line at the cursor, moving the tail onto a new line below and
    /// putting the cursor at its start. A no-op at <see cref="MaxLines"/>.
    /// </summary>
    public TextAreaState SplitLine() => Track(SplitLineCore(), EditKind.Other);

    private TextAreaState SplitLineCore()
    {
        if (MaxLines > 0 && _lines.Count >= MaxLines) return this;

        var line = CurrentLine;
        var next = TextAreaEdit.ReplaceRows(_lines, _cursorRow, _cursorRow, [line[.._cursorCol], line[_cursorCol..]]);
        return Own(next, _cursorRow + 1, 0, MaxLines);
    }

    /// <summary>
    /// Append the current line to the previous one and remove it, leaving the cursor at
    /// the join. A no-op on the first line.
    /// </summary>
    public TextAreaState JoinWithPrevious() => Track(JoinWithPreviousCore(), EditKind.Other);

    private TextAreaState JoinWithPreviousCore()
    {
        if (_cursorRow == 0) return this;

        var previous = _lines[_cursorRow - 1];
        var next = TextAreaEdit.ReplaceRows(_lines, _cursorRow - 1, _cursorRow, [previous + CurrentLine]);
        return Own(next, _cursorRow - 1, previous.Length, MaxLines);
    }

    /// <summary>
    /// Append the next line to the current one and remove it, leaving the cursor where it
    /// was. A no-op on the last line.
    /// </summary>
    public TextAreaState JoinWithNext() => Track(JoinWithNextCore(), EditKind.Other);

    private TextAreaState JoinWithNextCore()
    {
        if (_cursorRow >= _lines.Count - 1) return this;

        var next = TextAreaEdit.ReplaceRows(_lines, _cursorRow, _cursorRow + 1, [CurrentLine + _lines[_cursorRow + 1]]);
        return Own(next, _cursorRow, _cursorCol, MaxLines);
    }

    /// <summary>
    /// Insert <paramref name="text"/> at the cursor, splitting into new lines on every
    /// line feed; a selection is replaced by it. Use this for paste, where text arrives as a block rather than as keys.
    /// </summary>
    /// <param name="text">Text to insert. Null or empty leaves the state unchanged.</param>
    public TextAreaState Insert(string text) => Track(InsertCore(text), EditKind.Other);

    private TextAreaState InsertCore(string text)
    {
        if (string.IsNullOrEmpty(text)) return this;

        var parts = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        if (parts.Length == 1 && !HasSelection)
        {
            var edited = new TextInputState(CurrentLine, _cursorCol).InsertCore(text);
            return Own(ReplaceLine(_cursorRow, edited.Value), _cursorRow, edited.Cursor, MaxLines);
        }

        // A selection is replaced in one go, not deleted first: without it, what was on either side can join
        // into one cluster, and the cursor, and the new text with it, would move to the start of that.
        var ((r1, c1), (r2, c2)) = (SelectionStart, SelectionEnd);
        parts[0] = _lines[r1][..c1] + parts[0];
        int row = r1 + parts.Length - 1, landing = parts[^1].Length;
        parts[^1] += _lines[r2][c2..];
        landing = TextInputState.Landing(parts[^1], landing);
        var next = TextAreaEdit.ReplaceRows(_lines, r1, r2, parts);

        // MaxLines caps a paste rather than rejecting it: the document keeps what fits.
        if (parts.Length > 1 && MaxLines > 0 && next.Count > MaxLines) next.RemoveRange(MaxLines, next.Count - MaxLines);

        return Own(next, row, landing, MaxLines);
    }

    /// <summary>
    /// Delete the selected text, across lines if it spans them, and put the cursor where it
    /// started. Returns this instance when nothing is selected.
    /// </summary>
    public TextAreaState DeleteSelection() => Track(DeleteSelectionCore(), EditKind.Other);

    private TextAreaState DeleteSelectionCore()
    {
        if (!HasSelection) return this;

        var ((r1, c1), (r2, c2)) = (SelectionStart, SelectionEnd);
        var next = TextAreaEdit.ReplaceRows(_lines, r1, r2, [_lines[r1][..c1] + _lines[r2][c2..]]);
        return Own(next, r1, c1, MaxLines);
    }

    /// <summary>
    /// What Tab does in an editor that indents with spaces: insert spaces up to the next tab stop, a
    /// column that is a multiple of <paramref name="tabWidth"/>. A selection is replaced by them.
    /// </summary>
    /// <param name="tabWidth">Columns between tab stops. Below 1 leaves the state unchanged.</param>
    public TextAreaState InsertTab(int tabWidth)
    {
        if (tabWidth < 1) return this;
        // Where the text will go: a selection is deleted first, so its start is what counts.
        var (row, col) = HasSelection ? SelectionStart : (_cursorRow, _cursorCol);
        int column = TextUtils.VisualWidth(_lines[row].AsSpan(0, col));
        return Insert(new string(' ', tabWidth - column % tabWidth));
    }

    /// <summary>
    /// What Backspace does in an editor whose Tab key is <see cref="InsertTab"/>: delete the spaces before
    /// the cursor back to the previous tab stop, so it takes back what Tab put in. It stops at the first
    /// character that is not a space. With no space before the cursor, or with text selected, this is
    /// Backspace as <see cref="HandleKey"/> does it. Like that key, presses in a row are one undo step.
    /// </summary>
    /// <param name="tabWidth">Columns between tab stops. At 1 or below this deletes no more than Backspace.</param>
    public TextAreaState Backspace(int tabWidth)
    {
        var before = CurrentLine.AsSpan(0, _cursorCol);
        int spaces = before.Length - before.TrimEnd(' ').Length;
        if (HasSelection || tabWidth <= 1 || spaces < 2) return HandleKey(new KeyMsg(ConsoleKey.Backspace, null));

        int past = TextUtils.VisualWidth(before) % tabWidth;
        int count = Math.Min(spaces, past == 0 ? tabWidth : past);
        int start = _cursorCol - count;
        return Track(
            Own(ReplaceLine(_cursorRow, CurrentLine.Remove(start, count)), _cursorRow, start, MaxLines),
            EditKind.Backspace);
    }

    /// <summary>
    /// Replace whole lines <paramref name="first"/> to <paramref name="last"/> (inclusive) with
    /// <paramref name="replacement"/>, as one edit and one undo step, with the cursor at the start
    /// of the first replaced line and nothing selected. This is the bulk form of the line edits above:
    /// indenting or joining a thousand lines through <see cref="Insert"/> copies the line list once
    /// per line, this copies it once. An empty replacement removes the lines (a document is never left
    /// with none: it becomes one empty line). Lines may not contain line feeds. A range outside the
    /// document, or a result over <see cref="MaxLines"/>, returns this state unchanged.
    /// </summary>
    /// <param name="first">The first line to replace.</param>
    /// <param name="last">The last line to replace; not before <paramref name="first"/>.</param>
    /// <param name="replacement">The lines that take their place; null is none.</param>
    public TextAreaState ReplaceLines(int first, int last, IReadOnlyList<string>? replacement) =>
        Track(ReplaceLinesCore(first, last, replacement ?? []), EditKind.Other);

    private TextAreaState ReplaceLinesCore(int first, int last, IReadOnlyList<string> replacement)
    {
        if (first < 0 || last < first || last >= _lines.Count) return this;

        int count = _lines.Count - (last - first + 1) + replacement.Count;
        if (MaxLines > 0 && count > MaxLines) return this;

        // The replacement comes from the caller, so its null entries become empty lines here, as in Normalize.
        var rows = new List<string>(replacement.Count);
        foreach (var line in replacement) rows.Add(line ?? "");
        if (count == 0) rows.Add("");
        var next = TextAreaEdit.ReplaceRows(_lines, first, last, CollectionsMarshal.AsSpan(rows));

        var result = Own(next, Math.Min(first, next.Count - 1), 0, MaxLines);
        return result == this ? this : result;
    }

    /// <summary>Select the whole document, with the cursor at the end. A no-op on an empty one.</summary>
    public TextAreaState SelectAll() => Track(SelectAllCore(), EditKind.Other);

    private TextAreaState SelectAllCore()
    {
        if (IsEmpty) return this;

        int last = _lines.Count - 1;
        var all = Own(_lines, last, _lines[last].Length, MaxLines, (0, 0));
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

    /// <summary>
    /// Empty the document and reset the cursor. This replaces the document rather than editing
    /// it, so it is not an undo step and it drops the history — Ctrl+Z after a submitted
    /// message is cleared must not bring it back. To clear as an edit that can be undone, use
    /// <c>SelectAll().DeleteSelection()</c>.
    /// </summary>
    public TextAreaState Clear() =>
        IsEmpty && _cursorRow == 0 && _cursorCol == 0
            ? ClearHistory()
            : new TextAreaState(null, 0, 0, MaxLines) { _maxUndo = _maxUndo };

    // ── Undo and redo ─────────────────────────────────────────────────────────

    /// <summary>True when <see cref="Undo"/> would change something.</summary>
    public bool CanUndo => _history is { UndoDepth: > 0 };

    /// <summary>True when <see cref="Redo"/> would change something.</summary>
    public bool CanRedo => _history is { RedoDepth: > 0 };

    /// <summary>How many steps <see cref="Undo"/> can still take back.</summary>
    public int UndoDepth => _history?.UndoDepth ?? 0;

    /// <summary>How many undone steps <see cref="Redo"/> can still bring back.</summary>
    public int RedoDepth => _history?.RedoDepth ?? 0;

    /// <summary>
    /// Take back the newest step: the text, the cursor and the selection return to what they
    /// were before it. Returns this instance when there is nothing to undo. Bound to Ctrl+Z by
    /// <see cref="HandleKey"/>.
    /// </summary>
    public TextAreaState Undo()
    {
        if (_history?.Top is not { } e) return this;

        var lines = TextAreaEdit.Splice(_lines, e.Start, TextAreaEdit.EndOf(e.Start, e.Inserted), e.Removed);
        if (lines is null) return ClearHistory(); // the document is not what the step recorded; refuse rather than corrupt it

        var next = Own(lines, e.CursorBefore.Row, e.CursorBefore.Col, MaxLines, e.AnchorBefore);
        next._maxUndo = _maxUndo;
        next._history = _history.Undone();
        return next;
    }

    /// <summary>
    /// Bring back the step most recently undone. Returns this instance when there is nothing to
    /// redo. Bound to Ctrl+Y and Ctrl+Shift+Z by <see cref="HandleKey"/>.
    /// </summary>
    public TextAreaState Redo()
    {
        if (_history?.RedoTop is not { } e) return this;

        var lines = TextAreaEdit.Splice(_lines, e.Start, TextAreaEdit.EndOf(e.Start, e.Removed), e.Inserted);
        if (lines is null) return ClearHistory();

        var next = Own(lines, e.CursorAfter.Row, e.CursorAfter.Col, MaxLines, e.AnchorAfter);
        next._maxUndo = _maxUndo;
        next._history = _history.Redone();
        return next;
    }

    /// <summary>
    /// Start a group of edits that <see cref="EndUndoGroup"/> will turn into one undo step: end
    /// any typing run, so the first edit of the group cannot be folded into an earlier step, and
    /// return the state to keep. Edit the returned state as usual, then pass it to
    /// <see cref="EndUndoGroup"/> together with the state you ended up with. This is how a
    /// reducer built on this one (such as <see cref="VimState"/>) makes a whole command, or a
    /// whole stay in insert mode, undo as one.
    /// </summary>
    /// <returns>This instance when no run is open, as it is until the first edit.</returns>
    public TextAreaState BeginUndoGroup() =>
        _history is { Open: not EditKind.Other } h ? Attach(h.Closed(), _maxUndo) : this;

    /// <summary>
    /// Fold every step recorded since <paramref name="begun"/> (the state <see cref="BeginUndoGroup"/>
    /// returned) into one: <see cref="Undo"/> takes back the whole group, restoring the text, cursor
    /// and selection <paramref name="begun"/> had, and <see cref="Redo"/> brings it back. Edits that
    /// cancel out leave no step. Returns this instance when nothing was recorded or history is off.
    /// </summary>
    /// <remarks>
    /// The step costs what a single edit does, the changed span and not the document, though finding
    /// that span compares every line by reference once. Undoing inside a group is allowed but only
    /// the net number of steps added is merged, so undo and redo belong outside one. A group that
    /// records more steps than <see cref="MaxUndo"/> has already pushed the oldest out by the time it
    /// ends, so it leaves one step and no older history.
    /// </remarks>
    /// <param name="begun">The value <see cref="BeginUndoGroup"/> returned, or a later state of the same document.</param>
    public TextAreaState EndUndoGroup(TextAreaState? begun)
    {
        if (begun is null || _history is not { } h || _maxUndo == 0) return this;

        int added = Math.Min(h.Logical - (begun._history?.Logical ?? 0), h.UndoDepth);
        if (added <= 0) return this;

        // No cap on where the diff starts: the group's own cursor and selection are explicit,
        // so an ambiguous span only has to be a correct one.
        var edit = TextAreaEdit.Diff(
            begun._lines, _lines, (int.MaxValue, int.MaxValue), (begun._cursorRow, begun._cursorCol),
            begun._anchor, (_cursorRow, _cursorCol), _anchor);
        return Attach(h.Collapse(added, edit), _maxUndo);
    }

    /// <summary>
    /// Forget every undo and redo step, keeping the text. Call it after loading text that
    /// Ctrl+Z should not unwind. Returns this instance when there is no history.
    /// </summary>
    public TextAreaState ClearHistory() => _history is null ? this : Attach(null, _maxUndo);

    /// <summary>
    /// Equality of the lines (by reference, as for any list), cursor, selection and
    /// <see cref="MaxLines"/>. The undo history and <see cref="MaxUndo"/> are bookkeeping, not
    /// content, and are left out.
    /// </summary>
    public bool Equals(TextAreaState? other) =>
        other is not null
        && EqualityComparer<IReadOnlyList<string>>.Default.Equals(_lines, other._lines)
        && _cursorRow == other._cursorRow && _cursorCol == other._cursorCol
        && _anchor == other._anchor && MaxLines == other.MaxLines;

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(_lines, _cursorRow, _cursorCol, _anchor, MaxLines);

    /// <summary>A copy of this state with the given history; used on states a reducer has just built.</summary>
    private TextAreaState Attach(UndoHistory<TextAreaEdit>? history, int maxUndo)
    {
        var copy = this with { };
        copy._history = history;
        copy._maxUndo = maxUndo;
        return copy;
    }

    /// <summary>
    /// Fold the result of one reducer step into the history. <paramref name="result"/> was
    /// built by the history-free rules, so it starts with none: this gives it this state's,
    /// extended with the step.
    /// </summary>
    private TextAreaState Track(TextAreaState result, EditKind kind)
    {
        if (ReferenceEquals(result, this)) return this;

        // A cursor or selection move: no step, but it ends any run. Movement hands the same
        // list on, so a reference check is the whole test.
        if (_maxUndo == 0 || ReferenceEquals(result._lines, _lines))
            return result.Attach(_maxUndo == 0 ? null : _history?.Closed(), _maxUndo);

        var edit = TextAreaEdit.Diff(
            _lines, result._lines, Min(SelectionStart, (result._cursorRow, result._cursorCol)),
            (_cursorRow, _cursorCol), _anchor, (result._cursorRow, result._cursorCol), result._anchor);
        if (edit is null) return result.Attach(_history?.Closed(), _maxUndo);

        var history = _history ?? UndoHistory<TextAreaEdit>.Empty;
        bool joins = kind != EditKind.Other && history.Open == kind && history.Top is { } top
            && top.CursorAfter == (_cursorRow, _cursorCol) && top.AnchorAfter == _anchor;
        var merged = joins ? TextAreaEdit.TryMerge(history.Top!, edit, kind) : null;
        return result.Attach(merged is null ? history.Push(edit, kind, _maxUndo) : history.Replace(merged, kind), _maxUndo);
    }

    private static (int Row, int Col) Min((int Row, int Col) a, (int Row, int Col) b) => a.CompareTo(b) <= 0 ? a : b;

    /// <inheritdoc/>
    public override string ToString() => Text();

    // ── Internals ─────────────────────────────────────────────────────────────

    /// <summary>
    /// Move to <paramref name="row"/>, keeping the column where it can sit on that line.
    /// The column is re-snapped to a cluster boundary by the constructor, so landing
    /// inside an emoji on a shorter line is not possible.
    /// </summary>
    private TextAreaState MoveToRow(int row) =>
        Own(_lines, row, Math.Min(_cursorCol, _lines[row].Length), MaxLines);

    private OwnLines ReplaceLine(int row, string text)
    {
        var next = new OwnLines(_lines)
        {
            [row] = text
        };
        return next;
    }

    /// <summary>
    /// A state of this reducer's own making, over lines that are this state's or were built from them.
    /// Those were checked for null entries when they came in, and checking them again on every key press
    /// was most of what moving the cursor in a long document cost.
    /// </summary>
    private static TextAreaState Own(
        IReadOnlyList<string> lines, int row, int col, int maxLines, (int Row, int Col)? anchor = null) =>
        new(Normalize(lines, row, col, anchor, linesChecked: true), maxLines);

    /// <summary>
    /// Reconciles the document and the cursor together. Every constructor and every init
    /// accessor funnels through here, so no combination of them can produce a cursor off
    /// the end of the document, past the end of its line, or inside a grapheme cluster.
    /// <paramref name="linesChecked"/> says the lines have been through here before, and skips
    /// the one part that looks at all of them.
    /// </summary>
    private static (IReadOnlyList<string> Lines, int Row, int Col, (int Row, int Col)? Anchor) Normalize(
        IReadOnlyList<string>? lines, int row, int col, (int Row, int Col)? anchor, bool linesChecked = false)
    {
        // A document always has a line to put the cursor on.
        IReadOnlyList<string> safe = lines is { Count: > 0 } ? lines : [""];

        // A null entry would crash the first indexer that touched it; treat it as empty.
        if (!linesChecked && TextAreaEdit.HasNullEntry(safe))
        {
            var patched = new OwnLines(safe);
            for (int i = 0; i < patched.Count; i++) patched[i] ??= "";
            safe = patched;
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