using System.Globalization;

namespace ConsoleForge.Core;

/// <summary>
/// Single-line text editing as a pure value: a string, a cursor, and one function
/// from a <see cref="KeyMsg"/> to the next state.
/// </summary>
/// <remarks>
/// <para>
/// The editing rules — insert, delete, cursor movement, word jumps — are written once
/// here instead of in every model that owns an input. Bubble Tea solves the same problem
/// by making the input a stateful sub-program with its own update loop; that state would
/// live outside the model, so ConsoleForge takes the Elm-native route: the state is part
/// of your model, and <see cref="HandleKey"/> is a pure function over it.
/// </para>
/// <code>
/// sealed record Model(TextInputState Filter) : IModel
/// {
///     public Step Update(IMsg msg) => msg switch
///     {
///         KeyMsg k => (this with { Filter = Filter.HandleKey(k) }, null),
///         _        => (this, null),
///     };
///
///     public IWidget View() => new TextInput(Filter);
/// }
/// </code>
/// <para>
/// <see cref="Cursor"/> is an index into <see cref="Value"/> in UTF-16 code units, kept on
/// a grapheme cluster boundary: an emoji or an accented letter moves and deletes as one
/// unit, never leaving half a surrogate pair behind. It is not a column — a wide glyph
/// occupies two columns but one cursor step. Out-of-range or mid-cluster values are
/// normalised on construction, so <c>with</c> expressions cannot produce a broken state.
/// </para>
/// <para>Bindings handled by <see cref="HandleKey"/>:</para>
/// <list type="table">
///   <item><term>Left / Right</term><description>move one grapheme cluster</description></item>
///   <item><term>Ctrl+Left / Ctrl+Right</term><description>move one word</description></item>
///   <item><term>Home / Ctrl+A, End / Ctrl+E</term><description>start, end</description></item>
///   <item><term>Backspace, Delete</term><description>delete the cluster before / after the cursor</description></item>
///   <item><term>Ctrl+Backspace / Ctrl+W, Ctrl+Delete</term><description>delete the word before / after the cursor</description></item>
///   <item><term>Ctrl+U, Ctrl+K</term><description>delete to the start / end of the line</description></item>
///   <item><term>any printable character</term><description>insert at the cursor, replacing the selection</description></item>
///   <item><term>Shift + any movement key</term><description>select: extend the selection from where the cursor started</description></item>
///   <item><term>Ctrl+Z</term><description><see cref="Undo"/></description></item>
///   <item><term>Ctrl+Y, Ctrl+Shift+Z</term><description><see cref="Redo"/> (Ctrl+Shift+Z needs a terminal that reports modifiers, such as one speaking the Kitty protocol)</description></item>
/// </list>
/// <para>
/// <b>Selection</b> is an anchor beside the cursor: the selected text is the stretch between
/// them (<see cref="SelectionStart"/> to <see cref="SelectionEnd"/>), whichever comes first.
/// Shift with Left, Right, Home, End, Ctrl+Left, Ctrl+Right, Ctrl+A or Ctrl+E moves the cursor
/// and leaves the anchor behind; the same key without Shift moves the cursor and drops the
/// anchor. Typing, <see cref="Insert"/> (so paste), Backspace, Delete and the word deletions
/// act on the selection first. Like the cursor, the anchor sits on a grapheme cluster
/// boundary, so a selection never cuts an emoji in half.
/// </para>
/// <para>
/// <b>Undo and redo</b> are part of the state. Each edit through <see cref="HandleKey"/>,
/// <see cref="Insert"/>, <see cref="DeleteSelection"/>, <see cref="Cut"/> and the word deletions
/// is recorded as a step holding only the text it removed and inserted plus the cursor and
/// selection before and after, so <see cref="Undo"/> restores both. A run of typed characters,
/// or of Backspaces, or of Deletes, is one step; a cursor move, a paste, a cut, or
/// a change of kind ends the run. There is no clock in this: a pause does not end a run.
/// At most <see cref="MaxUndo"/> steps are kept (the oldest are dropped), so memory is bounded by
/// the text of those steps and never by the length of <see cref="Value"/>. A new edit after an
/// undo discards what could be redone. Replacing the text with <c>with { Value = … }</c> or a
/// constructor, and <see cref="Clear"/>, are not edits: they start with empty history. Call
/// <see cref="ClearHistory"/> after loading text you do not want Ctrl+Z to unwind. History is
/// not part of equality: two states with the same text, cursor and selection are equal.
/// </para>
/// <para>
/// Clipboard keys are not bound here: <see cref="HandleKey"/> ignores Ctrl+C, Ctrl+X and
/// Ctrl+V, because which keys an app uses for them is its choice. Bind them to
/// <see cref="Copy"/>, <see cref="Cut"/> and <see cref="SelectAll"/>:
/// </para>
/// <code>
/// KeyMsg { Ctrl: true, Key: ConsoleKey.C } => Apply(Filter.Copy()),
/// KeyMsg { Ctrl: true, Key: ConsoleKey.X } => Apply(Filter.Cut()),
/// // ...
/// (Model, ICmd?) Apply((TextInputState State, ICmd? Cmd) r) => (this with { Filter = r.State }, r.Cmd);
/// </code>
/// </remarks>
public sealed record TextInputState
{
    private readonly string _value  = "";
    private readonly int    _cursor;
    private readonly int?   _anchor;

    // Undo bookkeeping. Not readonly: Attach stamps it onto a state this reducer just built.
    private UndoHistory<TextInputEdit>? _history;
    private int _maxUndo = DefaultMaxUndo;

    /// <summary>The default for <see cref="MaxUndo"/>: 100 steps.</summary>
    public const int DefaultMaxUndo = 100;

    /// <summary>The edited text. Never null; setting null stores an empty string.</summary>
    public string Value
    {
        get => _value;
        init
        {
            _value  = value ?? "";
            // Replacing the text invalidates every recorded step, which describe edits to the
            // old text; applying one to the new would corrupt it.
            _history = null;
            // Re-normalise: the cursor and anchor that came with the copy may be past the
            // end of this text, or inside one of its clusters.
            (_cursor, _anchor) = Settle(_value, _cursor, _anchor);
        }
    }

    /// <summary>
    /// Insertion point as an index into <see cref="Value"/>, always on a grapheme cluster
    /// boundary and within <c>[0, Value.Length]</c>.
    /// </summary>
    public int Cursor
    {
        get => _cursor;
        init => (_cursor, _anchor) = Settle(_value, value, _anchor);
    }

    /// <summary>
    /// The end of the selection that stays put while the cursor moves, as an index into
    /// <see cref="Value"/> on a grapheme cluster boundary; null when nothing is selected
    /// (an anchor equal to <see cref="Cursor"/> selects nothing and is stored as null).
    /// </summary>
    public int? SelectionAnchor
    {
        get => _anchor;
        init => (_cursor, _anchor) = Settle(_value, _cursor, value);
    }

    /// <summary>True when the anchor and the cursor differ, so some text is selected.</summary>
    public bool HasSelection => _anchor is not null;

    /// <summary>Start of the selection, the lower of anchor and cursor; <see cref="Cursor"/> when nothing is selected.</summary>
    public int SelectionStart => _anchor is int a ? Math.Min(a, _cursor) : _cursor;

    /// <summary>End of the selection (exclusive), the higher of anchor and cursor; <see cref="Cursor"/> when nothing is selected.</summary>
    public int SelectionEnd => _anchor is int a ? Math.Max(a, _cursor) : _cursor;

    /// <summary>The selected text; an empty string when nothing is selected.</summary>
    public string SelectedText => _value[SelectionStart..SelectionEnd];

    /// <summary>An empty input with the cursor at the start.</summary>
    public TextInputState() { }

    /// <summary>
    /// An input holding <paramref name="value"/>, with the cursor at
    /// <paramref name="cursor"/> — clamped into range and snapped back to a cluster
    /// boundary. Defaults to the end of the text, where typing continues.
    /// </summary>
    /// <param name="value">Initial text. Null is treated as empty.</param>
    /// <param name="cursor">Initial cursor index; defaults to the end of <paramref name="value"/>.</param>
    /// <param name="anchor">
    /// The fixed end of a selection, clamped and snapped like the cursor; null, or equal to the
    /// cursor, selects nothing.
    /// </param>
    public TextInputState(string value, int? cursor = null, int? anchor = null)
    {
        _value = value ?? "";
        (_cursor, _anchor) = Settle(_value, cursor ?? _value.Length, anchor);
    }

    /// <summary>True when there is no text to edit.</summary>
    public bool IsEmpty => _value.Length == 0;

    // ── The reducer ───────────────────────────────────────────────────────────

    /// <summary>
    /// Apply one key press. Returns the next state, or this same instance when the key
    /// is not an editing key or the edit would be a no-op (Backspace at the start, for
    /// instance), so a model can compare by reference to detect "nothing happened".
    /// </summary>
    /// <param name="key">The key event to interpret.</param>
    public TextInputState HandleKey(KeyMsg key)
    {
        if (key is null) return this;
        if (UndoKeys.IsUndo(key)) return Undo();
        if (UndoKeys.IsRedo(key)) return Redo();
        return Track(HandleKeyCore(key), UndoKeys.Classify(key, HasSelection));
    }

    /// <summary>The key rules with no history: what <see cref="TextAreaState"/> borrows for a single line.</summary>
    internal TextInputState HandleKeyCore(KeyMsg key)
    {
        if (key is null) return this;

        // Movement first: Shift turns any of it into selecting, and no Shift drops the
        // selection, so one place decides both.
        if (MovementTarget(key) is int target) return MoveTo(target, key.Shift);

        // A selection is what Backspace, Delete and the word deletions remove, and what
        // typing replaces; the rules below only apply with nothing selected.
        if (HasSelection)
        {
            if (IsDeletion(key)) return DeleteSelectionCore();
            if (IsPrintable(key)) return InsertCore(key.Character!.Value.ToString());
        }

        if (key.Ctrl)
        {
            switch (key.Key)
            {
                case ConsoleKey.U:          return _cursor == 0 ? this : Replace(0, _cursor, "", 0);
                case ConsoleKey.K:          return _cursor == _value.Length ? this : Replace(_cursor, _value.Length, "", _cursor);
                case ConsoleKey.W:
                case ConsoleKey.Backspace:  return DeleteWordBackwardCore();
                case ConsoleKey.Delete:     return DeleteWordForwardCore();
            }
        }

        switch (key.Key)
        {
            case ConsoleKey.Backspace:
            {
                int start = PrevBoundary(_value, _cursor);
                return start == _cursor ? this : Replace(start, _cursor, "", start);
            }

            case ConsoleKey.Delete:
            {
                int end = NextBoundary(_value, _cursor);
                return end == _cursor ? this : Replace(_cursor, end, "", _cursor);
            }
        }

        // Printable input. Alt-chorded keys are shortcuts, not text.
        if (IsPrintable(key)) return InsertCore(key.Character!.Value.ToString());

        return this;
    }

    /// <summary>
    /// Where a movement key sends the cursor, or null when the key does not move it. Ctrl
    /// keys arrive with a control character in Character, which the printable case must not
    /// see, so they are decided before it.
    /// </summary>
    private int? MovementTarget(KeyMsg key)
    {
        if (key.Ctrl)
        {
            switch (key.Key)
            {
                case ConsoleKey.LeftArrow:  return PrevWord(_value, _cursor);
                case ConsoleKey.RightArrow: return NextWord(_value, _cursor);
                case ConsoleKey.A:          return 0;
                case ConsoleKey.E:          return _value.Length;
            }
        }

        return key.Key switch
        {
            ConsoleKey.LeftArrow  => PrevBoundary(_value, _cursor),
            ConsoleKey.RightArrow => NextBoundary(_value, _cursor),
            ConsoleKey.Home       => 0,
            ConsoleKey.End        => _value.Length,
            _                     => null,
        };
    }

    /// <summary>Backspace, Delete and the word deletions: the keys that remove a selection.</summary>
    private static bool IsDeletion(KeyMsg key) =>
        key.Key is ConsoleKey.Backspace or ConsoleKey.Delete || (key.Ctrl && key.Key == ConsoleKey.W);

    /// <summary>Whether <paramref name="key"/> types a character: printable, and not an Alt shortcut.</summary>
    internal static bool IsPrintable(KeyMsg key) =>
        !key.Alt && key.Character is char c && !char.IsControl(c);

    // ── Explicit edits ────────────────────────────────────────────────────────

    /// <summary>
    /// Insert <paramref name="text"/> at the cursor and place the cursor after it; a selection
    /// is replaced by it. Use this for paste, where the text arrives as a block rather than
    /// as key events.
    /// </summary>
    /// <param name="text">Text to insert. Null or empty leaves the state unchanged.</param>
    public TextInputState Insert(string text) => Track(InsertCore(text), EditKind.Other);

    internal TextInputState InsertCore(string text)
    {
        if (string.IsNullOrEmpty(text)) return this;

        int start = SelectionStart, end = SelectionEnd;

        // An emoji can arrive as two keys, one per surrogate. When a combining mark follows, the first half
        // is one cluster with it and the cursor is past both, but the second half belongs right after the first.
        if (!HasSelection && char.IsLowSurrogate(text[0]) && start > 1)
        {
            int cluster = PrevBoundary(_value, start);
            if (cluster + 1 < start && char.IsHighSurrogate(_value[cluster]) && !char.IsLowSurrogate(_value[cluster + 1]))
                start = end = cluster + 1;
        }

        int after = start + text.Length;
        var next = Replace(start, end, text, after);
        return next._cursor == after ? next : new TextInputState(next._value, Landing(next._value, after));
    }

    /// <summary>
    /// Where the cursor goes after text that was inserted up to <paramref name="index"/>: there, or past the
    /// cluster it is inside when what follows joins the inserted text, as a combining mark does. The usual snap
    /// back would put the cursor before what was just typed, and the next character with it.
    /// </summary>
    internal static int Landing(string value, int index)
    {
        int at = Normalize(value, index);
        return at == index ? at : NextBoundary(value, at);
    }

    /// <summary>
    /// Delete the selected text and put the cursor where it was. Returns this instance when
    /// nothing is selected.
    /// </summary>
    public TextInputState DeleteSelection() => Track(DeleteSelectionCore(), EditKind.Other);

    private TextInputState DeleteSelectionCore() =>
        HasSelection ? Replace(SelectionStart, SelectionEnd, "", SelectionStart) : this;

    /// <summary>Select the whole text, with the cursor at the end. A no-op on empty text.</summary>
    public TextInputState SelectAll() => Track(SelectAllCore(), EditKind.Other);

    private TextInputState SelectAllCore() =>
        _value.Length == 0 || (_anchor == 0 && _cursor == _value.Length)
            ? this
            : new TextInputState(_value, _value.Length, 0);

    /// <summary>
    /// Copy the selection. The state comes back unchanged, with a <see cref="Cmd.SetClipboard"/>
    /// for <see cref="SelectedText"/>; with nothing selected the command is null — an empty
    /// copy would wipe the clipboard — so bind a key to it as
    /// <c>var (state, cmd) = Filter.Copy();</c> and return <c>cmd</c> from <c>Update</c>.
    /// </summary>
    public (TextInputState State, ICmd? Cmd) Copy() =>
        HasSelection ? (this, Cmd.SetClipboard(SelectedText)) : (this, null);

    /// <summary>
    /// Cut the selection: the state without it (the cursor where it was), and a
    /// <see cref="Cmd.SetClipboard"/> for the text removed. With nothing selected nothing is
    /// removed and the command is null.
    /// </summary>
    public (TextInputState State, ICmd? Cmd) Cut() =>
        HasSelection ? (DeleteSelection(), Cmd.SetClipboard(SelectedText)) : (this, null);

    /// <summary>Delete the word before the cursor, along with any whitespace run before it.</summary>
    public TextInputState DeleteWordBackward() => Track(DeleteWordBackwardCore(), EditKind.Other);

    private TextInputState DeleteWordBackwardCore()
    {
        int start = PrevWord(_value, _cursor);
        return start == _cursor ? this : Replace(start, _cursor, "", start);
    }

    /// <summary>Delete from the cursor to the start of the next word.</summary>
    public TextInputState DeleteWordForward() => Track(DeleteWordForwardCore(), EditKind.Other);

    private TextInputState DeleteWordForwardCore()
    {
        int end = NextWord(_value, _cursor);
        return end == _cursor ? this : Replace(_cursor, end, "", _cursor);
    }

    /// <summary>
    /// Empty the text and reset the cursor. This replaces the text rather than editing it, so
    /// it is not an undo step and it drops the history — Ctrl+Z after a submitted input is
    /// cleared must not bring the submitted text back. To clear as an edit that can be undone,
    /// use <c>SelectAll().DeleteSelection()</c>.
    /// </summary>
    public TextInputState Clear() =>
        IsEmpty && _cursor == 0 ? ClearHistory() : new TextInputState { _maxUndo = _maxUndo };

    // ── Undo and redo ─────────────────────────────────────────────────────────

    /// <summary>
    /// The most undo steps kept, 100 by default; the oldest is dropped past it. 0 turns history
    /// off: nothing is recorded, <see cref="Undo"/> does nothing, and any history is discarded.
    /// Each step costs the text it removed and inserted plus a few dozen bytes, whatever the
    /// length of <see cref="Value"/>.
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
    public TextInputState Undo()
    {
        if (_history?.Top is not { } e) return this;

        int end = e.Start + e.Inserted.Length;
        if (end > _value.Length || !_value.AsSpan(e.Start, e.Inserted.Length).SequenceEqual(e.Inserted))
            return ClearHistory(); // the text is not what the step recorded; refuse rather than corrupt it

        var next = new TextInputState(string.Concat(_value.AsSpan(0, e.Start), e.Removed, _value.AsSpan(end)), e.CursorBefore, e.AnchorBefore);
        next._maxUndo = _maxUndo;
        next._history = _history.Undone();
        return next;
    }

    /// <summary>
    /// Bring back the step most recently undone. Returns this instance when there is nothing to
    /// redo. Bound to Ctrl+Y and Ctrl+Shift+Z by <see cref="HandleKey"/>.
    /// </summary>
    public TextInputState Redo()
    {
        if (_history?.RedoTop is not { } e) return this;

        int end = e.Start + e.Removed.Length;
        if (end > _value.Length || !_value.AsSpan(e.Start, e.Removed.Length).SequenceEqual(e.Removed))
            return ClearHistory();

        var next = new TextInputState(string.Concat(_value.AsSpan(0, e.Start), e.Inserted, _value.AsSpan(end)), e.CursorAfter, e.AnchorAfter);
        next._maxUndo = _maxUndo;
        next._history = _history.Redone();
        return next;
    }

    /// <summary>
    /// Forget every undo and redo step, keeping the text. Call it after loading text that
    /// Ctrl+Z should not unwind. Returns this instance when there is no history.
    /// </summary>
    public TextInputState ClearHistory() => _history is null ? this : Attach(null, _maxUndo);

    /// <summary>
    /// Equality of the text, cursor and selection. The undo history and <see cref="MaxUndo"/>
    /// are bookkeeping, not content, and are left out so that a model comparing states to
    /// detect change does not see typing-then-undoing as a difference.
    /// </summary>
    public bool Equals(TextInputState? other) =>
        other is not null && _value == other._value && _cursor == other._cursor && _anchor == other._anchor;

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(_value, _cursor, _anchor);

    /// <summary>A copy of this state with the given history; used on states a reducer has just built.</summary>
    private TextInputState Attach(UndoHistory<TextInputEdit>? history, int maxUndo)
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
    private TextInputState Track(TextInputState result, EditKind kind)
    {
        if (ReferenceEquals(result, this)) return this;

        // A cursor or selection move: no step, but it ends any run, so typing after a Left
        // and a Right is a new step.
        if (_maxUndo == 0 || string.Equals(_value, result._value))
            return result.Attach(_maxUndo == 0 ? null : _history?.Closed(), _maxUndo);

        // Where the change starts can be ambiguous when the text repeats ("aab" → "aaab"),
        // so the diff may not start left of the cursor or the selection: that is where the
        // key's edit really began.
        int cap = Math.Min(SelectionStart, result._cursor);
        int p = 0, limit = Math.Min(cap, Math.Min(_value.Length, result._value.Length));
        while (p < limit && _value[p] == result._value[p]) p++;
        int s = 0;
        limit = Math.Min(_value.Length, result._value.Length) - p;
        while (s < limit && _value[^(s + 1)] == result._value[^(s + 1)]) s++;

        var edit = new TextInputEdit(
            p, _value[p..^s], result._value[p..^s], _cursor, _anchor, result._cursor, result._anchor);
        var history = _history ?? UndoHistory<TextInputEdit>.Empty;
        bool joins = kind != EditKind.Other && history.Open == kind && history.Top is { } top
            && top.CursorAfter == _cursor && top.AnchorAfter == _anchor;
        var merged = joins ? TextInputEdit.TryMerge(history.Top!, edit, kind) : null;
        return result.Attach(merged is null ? history.Push(edit, kind, _maxUndo) : history.Replace(merged, kind), _maxUndo);
    }

    /// <inheritdoc/>
    public override string ToString() => _value;

    // ── Internals ─────────────────────────────────────────────────────────────

    /// <summary>
    /// Move the cursor, keeping the anchor where it was (or starting one at the old cursor)
    /// when <paramref name="select"/>, dropping it otherwise. Returns this instance when
    /// that changes nothing.
    /// </summary>
    private TextInputState MoveTo(int cursor, bool select)
    {
        int? anchor = select ? _anchor ?? _cursor : null;
        if (anchor == cursor) anchor = null;
        return cursor == _cursor && anchor == _anchor ? this : new TextInputState(_value, cursor, anchor);
    }

    /// <summary>Splice <paramref name="text"/> over <c>[start, end)</c> and land the cursor at <paramref name="cursor"/>.</summary>
    private TextInputState Replace(int start, int end, string text, int cursor) =>
        new(string.Concat(_value.AsSpan(0, start), text, _value.AsSpan(end)), cursor);

    /// <summary>
    /// Normalise the cursor and the anchor together. An anchor that lands on the cursor
    /// selects nothing, so it is stored as null: two states that differ only in that would
    /// otherwise compare unequal.
    /// </summary>
    private static (int Cursor, int? Anchor) Settle(string value, int cursor, int? anchor)
    {
        cursor = Normalize(value, cursor);
        int? a = anchor is int raw ? Normalize(value, raw) : null;
        return (cursor, a == cursor ? null : a);
    }

    /// <summary>Clamp into range, then snap back to the start of the cluster the index landed in.</summary>
    private static int Normalize(string value, int cursor)
    {
        if (cursor <= 0) return 0;
        if (cursor >= value.Length) return value.Length;

        int pos = 0;
        while (pos < cursor)
        {
            int next = NextBoundary(value, pos);
            if (next > cursor) return pos;  // the index fell inside this cluster
            pos = next;
        }
        return pos;
    }

    private static int NextBoundary(string value, int index) =>
        index >= value.Length
            ? value.Length
            : index + StringInfo.GetNextTextElementLength(value.AsSpan(index));

    /// <summary>
    /// Start of the cluster ending at <paramref name="index"/>. There is no
    /// walk-backwards API for text elements, so this walks forward from the start —
    /// single-line inputs are short enough for that to be free.
    /// </summary>
    private static int PrevBoundary(string value, int index)
    {
        if (index <= 0) return 0;

        int pos = 0;
        while (true)
        {
            int next = NextBoundary(value, pos);
            if (next >= index) return pos;
            pos = next;
        }
    }

    // Word scanning runs over chars rather than clusters: whitespace never appears
    // inside a cluster in single-line text, so any position it stops at is a boundary.
    private static int PrevWord(string value, int index)
    {
        int p = Math.Clamp(index, 0, value.Length);
        while (p > 0 && char.IsWhiteSpace(value[p - 1])) p--;
        while (p > 0 && !char.IsWhiteSpace(value[p - 1])) p--;
        return p;
    }

    private static int NextWord(string value, int index)
    {
        int p = Math.Clamp(index, 0, value.Length);
        while (p < value.Length && !char.IsWhiteSpace(value[p])) p++;
        while (p < value.Length && char.IsWhiteSpace(value[p])) p++;
        return p;
    }
}
