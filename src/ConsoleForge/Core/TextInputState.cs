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

    /// <summary>The edited text. Never null; setting null stores an empty string.</summary>
    public string Value
    {
        get => _value;
        init
        {
            _value  = value ?? "";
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

        // Movement first: Shift turns any of it into selecting, and no Shift drops the
        // selection, so one place decides both.
        if (MovementTarget(key) is int target) return MoveTo(target, key.Shift);

        // A selection is what Backspace, Delete and the word deletions remove, and what
        // typing replaces; the rules below only apply with nothing selected.
        if (HasSelection)
        {
            if (IsDeletion(key)) return DeleteSelection();
            if (IsPrintable(key)) return Insert(key.Character!.Value.ToString());
        }

        if (key.Ctrl)
        {
            switch (key.Key)
            {
                case ConsoleKey.U:          return _cursor == 0 ? this : Replace(0, _cursor, "", 0);
                case ConsoleKey.K:          return _cursor == _value.Length ? this : Replace(_cursor, _value.Length, "", _cursor);
                case ConsoleKey.W:
                case ConsoleKey.Backspace:  return DeleteWordBackward();
                case ConsoleKey.Delete:     return DeleteWordForward();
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
        if (IsPrintable(key)) return Insert(key.Character!.Value.ToString());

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
    public TextInputState Insert(string text) =>
        string.IsNullOrEmpty(text)
            ? this
            : Replace(SelectionStart, SelectionEnd, text, SelectionStart + text.Length);

    /// <summary>
    /// Delete the selected text and put the cursor where it was. Returns this instance when
    /// nothing is selected.
    /// </summary>
    public TextInputState DeleteSelection() =>
        HasSelection ? Replace(SelectionStart, SelectionEnd, "", SelectionStart) : this;

    /// <summary>Select the whole text, with the cursor at the end. A no-op on empty text.</summary>
    public TextInputState SelectAll() =>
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
    public TextInputState DeleteWordBackward()
    {
        int start = PrevWord(_value, _cursor);
        return start == _cursor ? this : Replace(start, _cursor, "", start);
    }

    /// <summary>Delete from the cursor to the start of the next word.</summary>
    public TextInputState DeleteWordForward()
    {
        int end = NextWord(_value, _cursor);
        return end == _cursor ? this : Replace(_cursor, end, "", _cursor);
    }

    /// <summary>Empty the text and reset the cursor.</summary>
    public TextInputState Clear() => IsEmpty && _cursor == 0 ? this : new TextInputState();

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
