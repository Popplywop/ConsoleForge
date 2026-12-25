using ConsoleForge.Layout;
using Pos = (int Row, int Col);

namespace ConsoleForge.Core;

/// <summary>
/// Vim-style modal editing as a pure value over a <see cref="TextAreaState"/>: a mode, a
/// half-typed command, two registers and the last search, and one function from a
/// <see cref="KeyMsg"/> to the next state.
/// </summary>
/// <remarks>
/// <para>
/// It is a reducer like <see cref="TextAreaState"/>, not a widget: the text, the cursor, the
/// mode and the pending keys all live in your model, <see cref="HandleKey"/> is the only place
/// they change, and nothing calls back. Any app that has a <see cref="TextAreaState"/> can use
/// it; draw <see cref="DisplayText"/> with a <c>TextArea</c> (<c>SelectionEnd = Vim.HighlightEnd</c>) and read <see cref="Label"/>,
/// <see cref="PendingKeys"/> and <see cref="CommandLine"/> into a status line.
/// </para>
/// <code>
/// sealed record Model(VimState Vim) : IModel
/// {
///     public Step Update(IMsg msg)
///     {
///         if (msg is not KeyMsg k) return (this, null);
///         var r = Vim.HandleKey(k);
///         var next = this with { Vim = r.State };
///         return r.Ex is { Kind: VimExKind.Quit } ? (next, Cmd.Quit()) : (next, r.Cmd);
///     }
/// }
/// </code>
/// <para>
/// <b>What is in.</b> Modes: Normal, Insert, Visual (<c>v</c>), Visual line (<c>V</c>), the
/// <c>:</c> line and the <c>/</c> <c>?</c> search line. Motions <c>h j k l w b e W B E 0 ^ $ gg G % { }</c>,
/// <c>f F t T</c> with <c>;</c> and <c>,</c>, and <c>n N</c>, each with a count (<c>5G</c> is line 5,
/// <c>50%</c> halfway down). Operators <c>d c y &gt; &lt;</c> with a motion (<c>d2w</c>, <c>2dd</c>,
/// <c>cw</c>, <c>y$</c>, <c>d%</c>, <c>y}</c>), a text object, or doubled for lines, in Visual mode on the
/// selection, and the shortcuts <c>x X D C s S Y</c>. <b>Text objects</b> <c>iw aw iW aW</c>, <c>i( a( ib ab</c>,
/// <c>i{ a{ iB aB</c>, <c>i[ a[</c>, <c>i&lt; a&lt;</c>, <c>i" a" i' a' i` a`</c> and <c>ip ap</c>, with
/// counts, after an operator and in Visual mode. <c>p</c> and <c>P</c> paste characterwise or linewise
/// registers, and over a Visual selection replace it. <c>u</c> and Ctrl+R undo and redo, <c>.</c> repeats the
/// last change (<see cref="LastChange"/>), <c>i a I A o O</c> start insert and take a count (<c>3ix&lt;Esc&gt;</c>,
/// <c>2o</c>), <c>r</c> replaces characters, <c>J</c> joins lines. <c>3/foo</c> and <c>3n</c> take a count.
/// Arrow keys, Home, End and Delete work as <c>h j k l 0 $ x</c>. With <see cref="WithViewport"/> set:
/// Ctrl+D, U, F, B, E, Y (and PageUp, PageDown), <c>H M L</c> and <c>zz zt zb</c>.
/// </para>
/// <para>
/// <b>What is out</b> (for now): named registers, macros, ranges and regular expressions, marks, Visual
/// block, <c>~</c>, and operators with a search (<c>d/foo</c>; <c>dn</c> works). Unmapped keys are swallowed,
/// as Vim does. Simplified: text objects and <c>%</c> know nothing of strings or comments, so a bracket inside
/// a quoted string counts; <c>iw</c> and <c>aw</c> stay inside their line; Visual text objects do not extend
/// backwards; <c>.</c> does not repeat text arriving through <see cref="Paste"/>, and a Visual change repeats
/// over the same number of lines and characters, not the same words.
/// </para>
/// <para>
/// <b>Cursor.</b> In Normal and Visual mode the cursor sits <i>on</i> a character: never past the
/// end of a line, except on an empty one. <c>a</c> and <c>A</c> move it past the end for insert.
/// Up and down remember the column across short lines, in display columns, so a wide character
/// does not skew them. Columns are grapheme cluster starts throughout, using the same cluster
/// rule as <see cref="TextAreaState"/>, so an emoji is one <c>l</c> and one <c>x</c>.
/// </para>
/// <para>
/// <b>Undo.</b> Each Normal-mode command is one undo step, however many edits it makes (<c>J</c>,
/// <c>&gt;j</c>, <c>p</c>), and so is each stay in insert mode from <c>i</c> to Esc, including the
/// deletion in front of it for <c>cw</c> and the new line for <c>o</c>. This uses
/// <see cref="TextAreaState.BeginUndoGroup"/> and <see cref="TextAreaState.EndUndoGroup"/>.
/// In Insert mode Ctrl+Z and Ctrl+Y do nothing, so a group cannot be undone from inside.
/// </para>
/// <para>
/// <b>Repeat.</b> The last change is data in <see cref="LastChange"/>: the command keys, its count, the keys
/// typed in Insert mode and, for a Visual change, the size of the selection. <c>.</c> runs it through the same code
/// as typing it, in one undo step; a count before <c>.</c> replaces the original one and stays.
/// </para>
/// <para>
/// <b>Scrolling.</b> The state holds the one scroll position: <see cref="ScrollRow"/>, kept so the cursor is in
/// view, and moved by paging and <c>zz</c>. Give it the height with <see cref="WithViewport"/> (from the
/// <see cref="RegionChangedMsg"/> of a keyed <c>TextArea</c>) and draw
/// <c>new TextArea(Vim.DisplayText, Vim.ScrollRow)</c>. Without a height, paging does nothing.
/// </para>
/// <para>
/// <b>Search</b> is literal, wraps around the document, and is case-insensitive when the pattern
/// is all lowercase and case-sensitive when it has a capital (smartcase).
/// </para>
/// <para>
/// <b>Clipboard.</b> Registers are internal. With <see cref="SyncClipboard"/> on, each yank or
/// delete also returns a <see cref="Cmd.SetClipboard"/> in <see cref="VimResult.Cmd"/>. Getting
/// the system clipboard in is the app's: feed a <see cref="PasteMsg"/> to <see cref="Paste"/>.
/// </para>
/// <para>
/// <b>Cursor shape.</b> <see cref="CursorShape"/> says what the terminal cursor should be: a block
/// in Normal and Visual mode, a bar in Insert. Hand it to <c>TextArea.CursorShape</c>.
/// </para>
/// </remarks>
public sealed record VimState
{
    // Ctrl+D, U, F, B, E, Y as Vim names them: their control characters.
    private const char KeyHalfDown = '\u0004', KeyHalfUp = '\u0015', KeyPageDown = '\u0006',
        KeyPageUp = '\u0002', KeyScrollDown = '\u0005', KeyScrollUp = '\u0019';

    private const char KeyLeft = '', KeyRight = '', KeyUp = '', KeyDown = '',
        KeyHome = '', KeyEnd = '', KeyDelete = '', KeyBackspace = '';

    /// <summary>An editor over an empty document, in Normal mode.</summary>
    public VimState() { }

    /// <summary>An editor over <paramref name="text"/>, in Normal mode.</summary>
    /// <param name="text">The document and cursor to start from; null is an empty document.</param>
    public VimState(TextAreaState? text) => Text = text ?? new TextAreaState();

    /// <summary>
    /// The document, cursor and undo history. Edit it only through <see cref="HandleKey"/>; to
    /// load a file, set it with <c>with { Text = … }</c>. In Visual mode the selection is
    /// <see cref="VisualAnchor"/> to the cursor, not <see cref="TextAreaState.SelectionAnchor"/>.
    /// </summary>
    public TextAreaState Text { get; init; } = new();

    /// <summary>The mode, which decides what the next key means.</summary>
    public VimMode Mode { get; init; }

    /// <summary>
    /// The keys of a command typed so far and not yet complete, as typed: <c>"d2"</c> after
    /// <c>d</c> and <c>2</c>, <c>"\""</c> after a register prefix, <c>"2"</c> for a count. Empty
    /// when no command is open. For a status line, like Vim's showcmd.
    /// </summary>
    public string PendingKeys { get; init; } = "";

    /// <summary>
    /// The line being typed in <see cref="VimMode.CommandLine"/> or <see cref="VimMode.Search"/>,
    /// with its cursor and selection. Draw it with a <c>TextInput</c> after <see cref="Prompt"/>.
    /// </summary>
    public TextInputState CommandInput { get; init; } = new() { MaxUndo = 0 };

    /// <summary>The text typed after the prompt; empty outside the two line modes.</summary>
    public string CommandLine => CommandInput.Value;

    /// <summary>
    /// The character that opened the line being typed: <c>:</c>, <c>/</c> or <c>?</c>; null in the
    /// other modes.
    /// </summary>
    public char? Prompt => Mode switch
    {
        VimMode.CommandLine => ':',
        VimMode.Search => PromptForward ? '/' : '?',
        _ => null,
    };

    /// <summary>
    /// A line for the status bar about the last key: a search that wrapped, a pattern not found.
    /// Cleared by the next key. Empty when there is nothing to say.
    /// </summary>
    public string Message { get; init; } = "";

    /// <summary>The unnamed register: what the last delete, change or yank took, and what <c>p</c> puts.</summary>
    public VimRegister Register { get; init; } = VimRegister.Empty;

    /// <summary>
    /// The yank register (<c>"0</c>): what the last yank took, left alone by deletes, so
    /// <c>"0p</c> pastes it after a <c>dd</c> has replaced the unnamed register.
    /// </summary>
    public VimRegister YankRegister { get; init; } = VimRegister.Empty;

    /// <summary>The pattern <c>n</c> and <c>N</c> look for: the last one searched; null before the first search.</summary>
    public string? LastSearch { get; init; }

    /// <summary>True when the last search ran forward (<c>/</c>), so <c>n</c> goes on forward and <c>N</c> back.</summary>
    public bool SearchForward { get; init; } = true;

    /// <summary>
    /// The last change <c>.</c> would repeat, as data: the command, its count, the keys typed in
    /// Insert mode and the size of the Visual selection it was made on. Null before the first change.
    /// While an insert is still open (before Esc) this is the change before it.
    /// </summary>
    public VimChange? LastChange { get; init; }

    /// <summary>
    /// The first line a <c>TextArea</c> should draw, which the editor keeps so the cursor is in view
    /// and Ctrl+D, Ctrl+F, <c>zt</c> and the rest move. This is the one scroll position: draw with
    /// <c>new TextArea(Vim.DisplayText, Vim.ScrollRow)</c> and do not keep another. It follows the cursor
    /// only once <see cref="ViewportHeight"/> is known; until then it stays where it is set.
    /// </summary>
    public int ScrollRow { get; init; }

    /// <summary>
    /// How many lines the editor shows, 0 until <see cref="WithViewport"/> says. Paging (Ctrl+D, Ctrl+U,
    /// Ctrl+F, Ctrl+B, Ctrl+E, Ctrl+Y), <c>H M L</c> and <c>zz zt zb</c> need it and do nothing without.
    /// </summary>
    public int ViewportHeight { get; init; }

    /// <summary>
    /// Tell the editor how many lines it shows, from the <see cref="RegionChangedMsg"/> the framework
    /// sends for a keyed <c>TextArea</c> (<c>r.Region.Height</c>), and again whenever that changes. The
    /// scroll position is pulled back so the cursor is in view.
    /// </summary>
    /// <param name="visibleRows">The height of the text area in rows; zero or less means unknown.</param>
    public VimState WithViewport(int visibleRows) => (this with { ViewportHeight = Math.Max(0, visibleRows) }).KeepCursorInView();

    /// <summary>The fixed end of the Visual selection, in Visual and Visual line modes; null otherwise.</summary>
    public (int Row, int Col)? VisualAnchor { get; init; }

    /// <summary>
    /// What one <c>&gt;</c> adds in front of a line and one <c>&lt;</c> takes away: four spaces by
    /// default. Set it to <c>"\t"</c> for a tab, or any run of spaces.
    /// </summary>
    public string IndentUnit { get; init; } = "    ";

    /// <summary>
    /// When true, a new line made in Insert mode (Enter, and <c>o</c> and <c>O</c> from Normal mode)
    /// starts with the leading white space of the line it came from, as Vim's <c>autoindent</c>. A
    /// line that holds only that indent loses it again when you press Enter or Esc on it. Off by default.
    /// </summary>
    public bool AutoIndent { get; init; }

    /// <summary>
    /// What the Tab key types in Insert mode. When true (the default) and <see cref="IndentUnit"/> is a
    /// run of spaces: spaces up to the next multiple of its length, and Backspace takes spaces back to
    /// the previous one, as Vim's <c>expandtab</c> with <c>softtabstop</c>. When true with any other
    /// unit: that unit. When false: a tab character.
    /// </summary>
    public bool ExpandTab { get; init; } = true;

    /// <summary>Columns between the tab stops of Insert mode, or 0 when Tab does not type spaces.</summary>
    private int SoftTabWidth => ExpandTab && IndentUnit.AsSpan().TrimStart(' ').IsEmpty ? IndentUnit.Length : 0;

    /// <summary>
    /// When true, a yank or delete also returns a <see cref="Cmd.SetClipboard"/> in
    /// <see cref="VimResult.Cmd"/>, like Vim's <c>clipboard=unnamed</c>. Off by default: the
    /// registers are the editor's own and it asks nothing of the terminal.
    /// </summary>
    public bool SyncClipboard { get; init; }

    private bool PromptForward { get; init; } = true;
    private VimMode ReturnMode { get; init; }
    private int? Want { get; init; }
    private TextAreaState? Group { get; init; }
    private (char Char, bool Forward, bool Till)? LastFind { get; init; }

    /// <summary>The change being made by the insert session now open; it becomes <see cref="LastChange"/> at Esc.</summary>
    private VimChange? PendingChange { get; init; }

    /// <summary>The keys pressed in the insert session now open, for repeating it with a count and for <c>.</c>.</summary>
    private System.Collections.Immutable.ImmutableList<KeyMsg> TypedKeys { get; init; } = System.Collections.Immutable.ImmutableList<KeyMsg>.Empty;

    /// <summary>For <c>3ix</c>: how many times the insert session happens in all. 0 and 1 mean once.</summary>
    private int InsertRepeat { get; init; }

    /// <summary>True when the session was opened by <c>o</c> or <c>O</c>, so each repeat starts a new line.</summary>
    private bool InsertNewLines { get; init; }

    /// <summary>The count typed before <c>/</c> or <c>?</c>: which match the search lands on.</summary>
    private int SearchCount { get; init; } = 1;

    /// <summary>The row whose only content is an indent <see cref="AutoIndent"/> just added, or -1: Enter or Esc on it takes the indent away again.</summary>
    private int FreshIndentRow { get; init; } = -1;

    /// <summary>
    /// Set by a change (<c>c</c>, <c>s</c>) whose text was followed by something that now joins what was before it,
    /// such as a combining mark. The cursor cannot stand between the two, so the first text typed or pasted is put
    /// over <c>Selected</c>, the document with the changed text still in it and selected. Good only while
    /// <see cref="Text"/> is <c>Deleted</c>.
    /// </summary>
    private (TextAreaState Deleted, TextAreaState Selected)? Joined { get; init; }

    /// <summary>
    /// What the terminal cursor should look like: a block in Normal and Visual mode, a bar in
    /// Insert, and <see cref="Layout.CursorShape.Default"/> while a line is being typed (the
    /// cursor is then in <see cref="CommandInput"/>, not in the text).
    /// </summary>
    public CursorShape CursorShape => Mode switch
    {
        VimMode.Normal or VimMode.Visual or VimMode.VisualLine => CursorShape.Block,
        VimMode.Insert => CursorShape.Bar,
        _ => CursorShape.Default,
    };

    /// <summary>The mode as a status bar names it: <c>NORMAL</c>, <c>INSERT</c>, <c>VISUAL</c>, <c>VISUAL LINE</c>, <c>COMMAND</c>, <c>SEARCH</c>.</summary>
    public string Label => Mode switch
    {
        VimMode.Normal => "NORMAL",
        VimMode.Insert => "INSERT",
        VimMode.Visual => "VISUAL",
        VimMode.VisualLine => "VISUAL LINE",
        VimMode.CommandLine => "COMMAND",
        _ => "SEARCH",
    };

    /// <summary>
    /// <see cref="Text"/> as a <c>TextArea</c> should draw it. Outside Visual mode that is
    /// <see cref="Text"/> itself. In Visual mode it also carries one end of the selection, and
    /// <see cref="HighlightEnd"/> is the other: together they cover the characters from the anchor
    /// to the cursor <i>inclusive</i>, as in Vim, whichever end is first (and in Visual line mode whole
    /// lines), so the highlight does not rely on the terminal's block cursor to fill the last cell. The
    /// cursor in this state is always the real one, so the terminal cursor is drawn where Vim's is.
    /// Draw it as <c>new TextArea(Vim.DisplayText, Vim.ScrollRow) { SelectionEnd = Vim.HighlightEnd }</c>.
    /// </summary>
    public TextAreaState DisplayText => Highlight() is { } h ? Text with { SelectionAnchor = h.Anchor } : Text;

    /// <summary>
    /// The end of the Visual highlight that is not <see cref="DisplayText"/>'s selection anchor: pass it as
    /// <c>TextArea.SelectionEnd</c>. Null outside Visual and Visual line mode.
    /// </summary>
    public (int Row, int Col)? HighlightEnd => Highlight()?.End;

    /// <summary>The Visual highlight as a half-open range, written so that neither end lands on the real cursor.</summary>
    private (Pos Anchor, Pos End)? Highlight()
    {
        if (Mode is not (VimMode.Visual or VimMode.VisualLine) || VisualAnchor is null) return null;

        var lines = Text.Lines;
        Pos cursor = (Text.CursorRow, Text.CursorCol);
        var a = Clamp(VisualAnchor.Value, lines);
        bool forward = a.CompareTo(cursor) <= 0;

        // [lo, hi): the text drawn selected. The "anchor" handed to the widget is the end that is not at
        // the cursor's start: TextAreaState drops an anchor equal to its cursor, so a one-character
        // selection would vanish if the anchor were the cursor itself.
        Pos lo, hi;
        if (Mode == VimMode.VisualLine)
        {
            lo = forward ? (a.Row, 0) : (cursor.Row, 0);
            hi = forward ? (cursor.Row, lines[cursor.Row].Length) : (a.Row, lines[a.Row].Length);
        }
        else if (forward) (lo, hi) = (a, (cursor.Row, VimMotion.Next(lines[cursor.Row], cursor.Col)));
        else (lo, hi) = (cursor, (a.Row, VimMotion.Next(lines[a.Row], a.Col)));

        return (hi, lo);
    }

    // ── The reducer ───────────────────────────────────────────────────────────

    /// <summary>
    /// Apply one key press. Returns the next state, plus a clipboard command when
    /// <see cref="SyncClipboard"/> is on and text was taken, plus the ex command when Enter ended a
    /// <c>:</c> line. A key that means nothing in the current mode changes nothing but the
    /// half-typed command, which it cancels.
    /// </summary>
    /// <param name="key">The key event to interpret.</param>
    public VimResult HandleKey(KeyMsg key)
    {
        if (key is null) return new(this);
        var s = Message.Length > 0 ? this with { Message = "" } : this;
        var result = s.Mode switch
        {
            VimMode.Insert => new(s.InsertKey(key)),
            VimMode.CommandLine or VimMode.Search => s.LineKey(key),
            _ => s.CommandKey(key),
        };
        return ViewportHeight > 0 ? result with { State = result.State.KeepCursorInView() } : result;
    }

    /// <summary>Scroll the least that puts the cursor's line on screen, and keep the first line inside the document.</summary>
    private VimState KeepCursorInView()
    {
        if (ViewportHeight <= 0) return this;
        int row = Text.CursorRow;
        int top = Math.Clamp(ScrollRow, 0, Text.Lines.Count - 1);
        if (row < top) top = row;
        else if (row >= top + ViewportHeight) top = row - ViewportHeight + 1;
        return top == ScrollRow ? this : this with { ScrollRow = top };
    }

    /// <summary>
    /// Feed pasted text (a <see cref="PasteMsg"/>, or the clipboard) to the mode that can take it:
    /// inserted at the cursor in Insert mode, appended to the line in <see cref="VimMode.CommandLine"/>
    /// and <see cref="VimMode.Search"/> (first line only). In the other modes it is ignored, as a
    /// terminal paste would be typed as commands.
    /// </summary>
    /// <param name="text">The pasted text.</param>
    public VimState Paste(string text) => Mode switch
    {
        VimMode.Insert when Joined is { } j && ReferenceEquals(j.Deleted, Text) && !string.IsNullOrEmpty(text) =>
            this with { Text = j.Selected.Insert(text), Joined = null },
        VimMode.Insert => this with { Text = Text.Insert(text) },
        VimMode.CommandLine or VimMode.Search =>
            this with { CommandInput = CommandInput.Insert(text.Split('\n')[0].TrimEnd('\r')) },
        _ => this,
    };

    // ── Insert mode ───────────────────────────────────────────────────────────

    private VimState InsertKey(KeyMsg key)
    {
        if (Joined is { } joined)
        {
            var rest = this with { Joined = null };
            if (ReferenceEquals(joined.Deleted, Text) && !key.Ctrl
                && (key.Key is ConsoleKey.Enter or ConsoleKey.Tab || TextInputState.IsPrintable(key)))
            {
                // Nothing replaced (an Enter the line limit refuses, say) leaves the text deleted.
                var replaced = (rest with { Text = joined.Selected }).InsertKey(key);
                if (!ReferenceEquals(replaced.Text, joined.Selected)) return replaced;
            }
            return rest.InsertKey(key);
        }

        // A fresh auto-indent survives only until the next key; the key itself may make a new one.
        int fresh = FreshIndentRow;
        var s = fresh < 0 ? this : this with { FreshIndentRow = -1 };
        var next = s.InsertKeyCore(key, fresh);
        return next.Mode == VimMode.Insert && !ReferenceEquals(next, s) ? next with { TypedKeys = TypedKeys.Add(key) } : next;
    }

    private VimState InsertKeyCore(KeyMsg key, int fresh)
    {
        if (key.Key == ConsoleKey.Escape)
        {
            // 3ix<Esc> types its text twice more before leaving, which is also what a repeated insert does for ".".
            var typed = TypedKeys;
            var settled = InsertRepeat > 1 ? RepeatTyped(fresh) : this;
            if (settled.FreshIndentRow >= 0) fresh = settled.FreshIndentRow;

            var t = settled.Text.HasSelection ? settled.Text with { SelectionAnchor = null } : settled.Text;
            if (fresh == t.CursorRow) t = StripIndent(t);
            // Insert put the cursor between characters; Normal wants it on the one before.
            if (t.CursorCol > 0) t = Place(t, t.CursorRow, VimMotion.Prev(t.CurrentLine, t.CursorCol));
            return (settled with
            {
                Mode = VimMode.Normal, Text = t.EndUndoGroup(Group), Group = null, Want = null, FreshIndentRow = -1,
                LastChange = PendingChange is { } pending ? pending with { Typed = typed } : LastChange,
                PendingChange = null, TypedKeys = System.Collections.Immutable.ImmutableList<KeyMsg>.Empty,
                InsertRepeat = 0, InsertNewLines = false,
            }).Settle();
        }

        // Undoing from inside the session would cut across the group it will close.
        if (key.Ctrl && key.Key is ConsoleKey.Z or ConsoleKey.Y) return this;

        if (key is { Key: ConsoleKey.Tab, Ctrl: false, Alt: false, Shift: false })
            return this with { Text = SoftTabWidth > 0 ? Text.InsertTab(SoftTabWidth) : Text.Insert(ExpandTab ? IndentUnit : "\t"), Want = null };

        if (SoftTabWidth > 0 && key is { Key: ConsoleKey.Backspace, Ctrl: false, Alt: false })
            return this with { Text = Text.Backspace(SoftTabWidth), Want = null };

        if (AutoIndent && key is { Key: ConsoleKey.Enter, Ctrl: false, Alt: false })
        {
            // A selection is left for Enter itself to replace; only a line it leaves blank is emptied first.
            var t = Text;
            var (row, col) = t.SelectionStart;
            string indent = t.Lines[row][..Math.Min(IndentEnd(t.Lines[row]), col)];
            if (fresh == row && t.DeleteSelection() is var bare && IndentEnd(bare.CurrentLine) == bare.CurrentLine.Length)
                t = StripIndent(bare);
            var split = t.HasSelection ? t.HandleKey(key) : t.SplitLine();
            // An Enter the line limit refuses must not leave half of itself done: the selection and the blank
            // line's indent stay, and Esc can still take that indent away.
            if (ReferenceEquals(split, t)) return this with { FreshIndentRow = fresh, Want = null };

            if (indent.Length > 0) split = split.Insert(indent);
            return this with { Text = split, Want = null, FreshIndentRow = indent.Length > 0 ? split.CursorRow : -1 };
        }
        return this with { Text = Text.HandleKey(key), Want = null };
    }

    /// <summary>The rest of a counted insert: the keys typed, again, <see cref="InsertRepeat"/> - 1 times, each on a new line after <c>o</c> and <c>O</c>.</summary>
    private VimState RepeatTyped(int fresh)
    {
        var typed = TypedKeys;
        var s = this with { InsertRepeat = 0, FreshIndentRow = fresh };
        for (int i = 1; i < Math.Min(InsertRepeat, 10_000); i++)
        {
            if (InsertNewLines)
            {
                var t = Place(s.Text, s.Text.CursorRow, s.Text.CurrentLine.Length);
                var split = t.SplitLine();
                if (ReferenceEquals(split, t)) break; // no room for another line, and the text belongs on its own
                s = WithAutoIndent(s with { Text = split, FreshIndentRow = -1 }, t.CurrentLine);
            }
            foreach (var key in typed) s = s.InsertKey(key);
        }
        return s with { TypedKeys = typed };
    }

    /// <summary>A line of nothing but white space, with the cursor in it, emptied.</summary>
    private static TextAreaState StripIndent(TextAreaState t)
    {
        string line = t.CurrentLine;
        return line.Length == 0 || IndentEnd(line) < line.Length
            ? t
            : DeleteSpan(t, (t.CursorRow, 0), (t.CursorRow, line.Length));
    }

    // ── The : / ? line ────────────────────────────────────────────────────────

    private VimResult LineKey(KeyMsg key)
    {
        if (key.Key == ConsoleKey.Escape || key.Key == ConsoleKey.Backspace && CommandInput.Value.Length == 0)
            return new(Leave());

        if (key.Key != ConsoleKey.Enter) return new(this with { CommandInput = CommandInput.HandleKey(key) });

        string line = CommandInput.Value;
        if (Mode == VimMode.CommandLine) return RunEx(line);
        return new(RunSearch(line));
    }

    private VimState Leave() =>
        this with { Mode = ReturnMode, CommandInput = new() { MaxUndo = 0 }, SearchCount = 1 };

    private VimResult RunEx(string line)
    {
        var s = Leave();
        var lines = Text.Lines;
        string trimmed = line.Trim();

        // A bare number or $ is a line to go to; the state handles it, the app never hears of it.
        if (trimmed == "$" || int.TryParse(trimmed, out _))
        {
            int row = trimmed == "$" ? lines.Count - 1 : Math.Clamp(int.Parse(trimmed) - 1, 0, lines.Count - 1);
            return new((s with { Text = Place(Text, row, VimMotion.FirstNonBlank(lines[row])), Want = null }).Settle());
        }

        return new(s, null, VimExCommand.Parse(line));
    }

    private VimState RunSearch(string pattern)
    {
        var s = Leave() with { SearchForward = PromptForward };
        if (pattern.Length == 0) pattern = LastSearch ?? "";
        if (pattern.Length == 0) return s with { Message = "E35: No previous regular expression" };

        s = s with { LastSearch = pattern };
        return s.SearchStep(PromptForward, SearchCount, pattern);
    }

    private VimState SearchStep(bool forward, int count, string pattern)
    {
        Pos at = (Text.CursorRow, Text.CursorCol);
        string message = "";
        for (int i = 0; i < count; i++)
        {
            if (VimMotion.Search(Text.Lines, at, pattern, forward, out bool wrapped) is not { } hit)
                return this with { Message = $"E486: Pattern not found: {pattern}" };
            at = hit;
            if (wrapped) message = forward ? "search hit BOTTOM, continuing at TOP" : "search hit TOP, continuing at BOTTOM";
        }
        return (this with { Text = Place(Text, at.Row, at.Col), Want = null, Message = message }).Settle();
    }

    // ── Normal and Visual mode: parsing ──────────────────────────────────────

    private enum Parse { Incomplete, Invalid, Complete }

    /// <summary>One whole command: <c>"0 3 d 2 w</c> is register <c>0</c>, count 6, operator <c>d</c>, keys <c>w</c>.</summary>
    private readonly record struct Cmd1(char Register, int Count, bool HasCount, char Op, string Keys);

    private static char? Token(KeyMsg key)
    {
        if (key.Alt) return null;
        if (key.Ctrl)
            return key.Key switch
            {
                ConsoleKey.R => '\u0012',
                ConsoleKey.D => KeyHalfDown, ConsoleKey.U => KeyHalfUp,
                ConsoleKey.F => KeyPageDown, ConsoleKey.B => KeyPageUp,
                ConsoleKey.E => KeyScrollDown, ConsoleKey.Y => KeyScrollUp,
                _ => null,
            };
        if (key.Character is char c && !char.IsControl(c)) return c;
        return key.Key switch
        {
            ConsoleKey.LeftArrow => KeyLeft,
            ConsoleKey.RightArrow => KeyRight,
            ConsoleKey.UpArrow => KeyUp,
            ConsoleKey.DownArrow => KeyDown,
            ConsoleKey.Home => KeyHome,
            ConsoleKey.End => KeyEnd,
            ConsoleKey.Delete => KeyDelete,
            ConsoleKey.Backspace => KeyBackspace,
            ConsoleKey.PageDown => KeyPageDown,
            ConsoleKey.PageUp => KeyPageUp,
            _ => null,
        };
    }

    /// <summary>The key a navigation key stands for; anything else as it is.</summary>
    private static string Canon(string keys) => keys.Length != 1 ? keys : keys[0] switch
    {
        KeyLeft or KeyBackspace => "h",
        KeyRight => "l",
        KeyUp => "k",
        KeyDown => "j",
        KeyHome => "0",
        KeyEnd => "$",
        KeyDelete => "x",
        _ => keys,
    };

    private static bool IsTarget(char c) => !char.IsControl(c) && (c < '' || c > '');

    private static int ReadCount(string s, ref int i, out bool has)
    {
        int value = 0;
        has = false;
        while (i < s.Length && char.IsAsciiDigit(s[i]) && (value > 0 || s[i] != '0'))
        {
            value = Math.Min(value * 10 + (s[i] - '0'), 1_000_000);
            i++;
            has = true;
        }
        return has ? value : 1;
    }

    /// <summary>
    /// Read the keys typed so far as one command. Re-reading the whole string each time keeps the
    /// pending state a plain string, which is also what a status line shows.
    /// </summary>
    private static Parse ParseKeys(string s, bool visual, out Cmd1 cmd)
    {
        cmd = default;
        int i = 0;
        char reg = '\0';
        if (s[0] == '"')
        {
            if (s.Length < 2) return Parse.Incomplete;
            if (s[1] is not ('"' or '0')) return Parse.Invalid;
            reg = s[1];
            i = 2;
        }

        int count = ReadCount(s, ref i, out bool has);
        if (i >= s.Length) return Parse.Incomplete;

        char c = s[i++];
        char op = '\0';
        if (!visual && c is 'd' or 'c' or 'y' or '>' or '<')
        {
            op = c;
            int count2 = ReadCount(s, ref i, out bool has2);
            count *= count2;
            has |= has2;
            if (i >= s.Length) return Parse.Incomplete;
            c = s[i++];
        }

        string keys;
        if (op != '\0' && c == op) keys = c.ToString();
        else if ((op != '\0' || visual) && c is 'i' or 'a')
        {
            // A text object: i or a, then what it is an object of.
            if (i >= s.Length) return Parse.Incomplete;
            if (!VimTextObject.IsObjectChar(s[i])) return Parse.Invalid;
            keys = string.Concat(c.ToString(), s[i].ToString());
        }
        else if (c == 'g')
        {
            if (i >= s.Length) return Parse.Incomplete;
            if (s[i] != 'g') return Parse.Invalid;
            keys = "gg";
        }
        else if (c == 'z')
        {
            if (op != '\0') return Parse.Invalid; // zz, zt and zb scroll; they are not motions
            if (i >= s.Length) return Parse.Incomplete;
            if (s[i] is not ('z' or 't' or 'b')) return Parse.Invalid;
            keys = string.Concat("z", s[i].ToString());
        }
        else if (c is 'f' or 'F' or 't' or 'T' or 'r')
        {
            if (i >= s.Length) return Parse.Incomplete;
            if (!IsTarget(s[i])) return Parse.Invalid;
            keys = string.Concat(c.ToString(), s[i].ToString());
        }
        else keys = c.ToString();

        cmd = new Cmd1(reg, Math.Min(count, 1_000_000), has, op, Canon(keys));
        return Parse.Complete;
    }

    // ── Normal and Visual mode: running ──────────────────────────────────────

    private VimResult CommandKey(KeyMsg key)
    {
        var s = Settle();
        bool visual = s.Mode != VimMode.Normal;

        if (key.Key == ConsoleKey.Escape)
        {
            if (visual) return new(s with { Mode = VimMode.Normal, VisualAnchor = null, PendingKeys = "" });
            return s.PendingKeys.Length == 0 ? new(s) : new(s with { PendingKeys = "" });
        }

        if (Token(key) is not { } token) return new(s);
        string pending = s.PendingKeys + token;

        switch (ParseKeys(pending, visual, out var cmd))
        {
            case Parse.Incomplete: return new(s with { PendingKeys = pending });
            case Parse.Invalid: return new(s with { PendingKeys = "" });
        }

        // One command, one undo step: whatever it edits, in as many pieces as it likes, is folded
        // into a single step when it ends. A command that opens insert mode hands the group on
        // and Esc closes it.
        var start = s.Text.BeginUndoGroup();

        // Undo puts the cursor where the group began. A Visual command begins with the cursor at the far
        // end of the selection it was made from, so for undo it is the selection's start that counts.
        var undoFrom = start;
        if (visual && s.VisualAnchor is { } anchor)
        {
            var from = Clamp(anchor, start.Lines);
            if (from.CompareTo((start.CursorRow, start.CursorCol)) < 0) undoFrom = Place(start, from.Row, from.Col);
        }
        var region = visual ? s.RegionOfSelection() : null;
        var r = (visual ? (s with { Text = start, PendingKeys = "" }).Visual(cmd)
                        : (s with { Text = start, PendingKeys = "" }).Normal(cmd));
        var next = r.State;

        // What "." will repeat: the command, as data, once it has really changed something (or opened an insert).
        VimChange? change = null;
        if (IsChange(cmd, visual) && (next.Mode == VimMode.Insert || !ReferenceEquals(next.Text.Lines, s.Text.Lines)))
            change = new VimChange(cmd.Op == '\0' ? cmd.Keys : cmd.Op + cmd.Keys, cmd.Count, cmd.HasCount, cmd.Register, [], region);

        if (next.Mode == VimMode.Insert)
            next = next with { Group = start, PendingChange = change, TypedKeys = System.Collections.Immutable.ImmutableList<KeyMsg>.Empty };
        else
        {
            if (change is not null) next = next with { LastChange = change };
            next = next.Settle();
            next = next with { Text = next.Text.EndUndoGroup(undoFrom) };
        }
        return r with { State = next };
    }

    private static bool IsChange(Cmd1 p, bool visual) => visual
        ? p.Keys is "d" or "x" or "X" or "D" or "c" or "s" or "S" or "C" or "J" or ">" or "<" or "p" or "P"
        : p.Op is 'd' or 'c' or '>' or '<'
          || p.Keys is "x" or "X" or "D" or "C" or "s" or "S" or "p" or "P" or "J" or "i" or "a" or "I" or "A" or "o" or "O"
          || p.Keys.Length == 2 && p.Keys[0] == 'r';

    /// <summary>How big the Visual selection is, in the terms <c>.</c> repeats it by: lines, and characters on the last (or only) one.</summary>
    private VimRegion? RegionOfSelection()
    {
        if (VisualAnchor is not { } anchor) return null;
        var lines = Text.Lines;
        var a = Clamp(anchor, lines);
        Pos cursor = (Text.CursorRow, Text.CursorCol);
        Pos lo = a.CompareTo(cursor) <= 0 ? a : cursor, hi = a.CompareTo(cursor) <= 0 ? cursor : a;
        int rows = hi.Row - lo.Row + 1;

        // Clusters from where the selection starts on its last line up to and including the end.
        int from = rows == 1 ? lo.Col : 0, cols = 1;
        string line = lines[hi.Row];
        for (int c = from; c < hi.Col && c < line.Length; c = VimMotion.Next(line, c)) cols++;
        return new VimRegion(rows, cols, Mode == VimMode.VisualLine);
    }

    /// <summary>For <c>.</c> on a Visual change: select the same amount of text as before, starting at the cursor.</summary>
    private VimState SelectRegion(VimRegion region)
    {
        var lines = Text.Lines;
        int row = Text.CursorRow, col = Text.CursorCol;
        int toRow = Math.Min(row + region.Rows - 1, lines.Count - 1);
        string line = lines[toRow];

        int toCol = region.Linewise ? VimMotion.OnChar(line, col) : region.Rows == 1 ? col : 0;
        if (!region.Linewise)
            for (int i = 1; i < region.Cols && VimMotion.Next(line, toCol) < line.Length; i++) toCol = VimMotion.Next(line, toCol);

        return this with
        {
            Mode = region.Linewise ? VimMode.VisualLine : VimMode.Visual,
            VisualAnchor = (row, col),
            Text = Place(Text, toRow, VimMotion.OnChar(line, toCol)),
            Want = null,
        };
    }

    /// <summary>
    /// <c>.</c>: make the last change again where the cursor is. The command goes through the same code
    /// as when it was typed, then the keys typed in Insert mode, then Esc, all inside the one undo group
    /// the <c>.</c> itself opened. A count before <c>.</c> replaces the original one, and is kept.
    /// </summary>
    private VimResult DotRepeat(Cmd1 dot)
    {
        if (LastChange is not { } change) return new(this);

        int count = dot.HasCount ? dot.Count : change.Count;
        bool hasCount = dot.HasCount || change.HasCount;
        string text = (change.Register != '\0' ? "\"" + change.Register : "") + (hasCount ? count.ToString() : "") + change.Keys;
        if (ParseKeys(text, change.Region is not null, out var cmd) != Parse.Complete) return new(this);

        var group = Text;
        var result = change.Region is { } region ? SelectRegion(region).Visual(cmd) : Normal(cmd);
        var next = result.State;
        if (next.Mode == VimMode.Insert)
        {
            next = next with { Group = group, TypedKeys = System.Collections.Immutable.ImmutableList<KeyMsg>.Empty };
            foreach (var key in change.Typed) next = next.InsertKey(key);
            next = next.InsertKey(new KeyMsg(ConsoleKey.Escape, null));
        }
        if (dot.HasCount) next = next with { LastChange = change with { Count = count, HasCount = true } };
        return result with { State = next };
    }

    /// <summary>Move the cursor onto a valid Normal-mode spot: on a character, no selection, anchor in range.</summary>
    private VimState Settle()
    {
        if (Mode is not (VimMode.Normal or VimMode.Visual or VimMode.VisualLine)) return this;

        var t = Text;
        var line = t.CurrentLine;
        bool bad = t.HasSelection || (t.CursorCol >= line.Length && line.Length > 0);
        var s = this;
        if (bad) s = s with { Text = Place(t, t.CursorRow, VimMotion.OnChar(line, t.CursorCol)) };
        if (VisualAnchor is { } a && Clamp(a, s.Text.Lines) != a) s = s with { VisualAnchor = Clamp(a, s.Text.Lines) };
        return s;
    }

    private enum Kind { Exclusive, Inclusive, Linewise }

    private readonly record struct Motion(
        Pos Target, Kind Kind, bool Vertical = false, int? Want = null,
        (char Char, bool Forward, bool Till)? Find = null, string? Message = null, int? Scroll = null);

    /// <summary>A span to operate on: <c>[Start, End)</c> for characters, whole rows <c>Start.Row..End.Row</c> when linewise.</summary>
    private readonly record struct Span(Pos Start, Pos End, bool Linewise);

    private VimResult Normal(Cmd1 p)
    {
        int n = p.Count;
        var lines = Text.Lines;
        int row = Text.CursorRow, col = Text.CursorCol;
        string line = lines[row];

        if (p.Op != '\0') return Operate(p);

        switch (p.Keys)
        {
            case "x": return OperateOn(p, 'd', "l");
            case "X": return OperateOn(p, 'd', "h");
            case "D": return OperateOn(p, 'd', "$");
            case "C": return OperateOn(p, 'c', "$");
            case "Y": return OperateOn(p, 'y', "y");
            case "S": return OperateOn(p, 'c', "c");
            case "s":
                if (line.Length == 0) return new(this with { Mode = VimMode.Insert });
                return OperateOn(p, 'c', "l");

            case "i": return new(this with { Mode = VimMode.Insert, InsertRepeat = n });
            case "a":
                return new(this with { Mode = VimMode.Insert, InsertRepeat = n, Text = Place(Text, row, VimMotion.Next(line, col)) });
            case "I": return new(this with { Mode = VimMode.Insert, InsertRepeat = n, Text = Place(Text, row, IndentEnd(line)) });
            case "A": return new(this with { Mode = VimMode.Insert, InsertRepeat = n, Text = Place(Text, row, line.Length) });
            case "o":
            {
                var end = Place(Text, row, line.Length);
                var t = end.SplitLine();
                var s = this with { Mode = VimMode.Insert, InsertRepeat = n, InsertNewLines = true, Text = t };
                // At the line limit there is no new line, and the one that is there has its indent.
                return new(ReferenceEquals(t, end) ? s : WithAutoIndent(s, line));
            }
            case "O":
            {
                var start = Place(Text, row, 0);
                var t = start.SplitLine();
                bool refused = ReferenceEquals(t, start);
                var s = this with
                {
                    Mode = VimMode.Insert, InsertRepeat = n, InsertNewLines = true,
                    Text = refused ? t : Place(t, row, 0),
                };
                return new(refused ? s : WithAutoIndent(s, line));
            }

            case "v": return new(this with { Mode = VimMode.Visual, VisualAnchor = (row, col) });
            case "V": return new(this with { Mode = VimMode.VisualLine, VisualAnchor = (row, col) });
            case ":": return new(OpenLine(VimMode.CommandLine, true));
            case "/": return new(OpenLine(VimMode.Search, true, n));
            case "?": return new(OpenLine(VimMode.Search, false, n));

            case "p": case "P": return Put(p, after: p.Keys == "p");
            case ".": return DotRepeat(p);
            case "u": return new(Undo(n));
            case "\u0012": return new(Redo(n));
            case "J": return new(JoinFrom(row, Math.Max(1, n - 1)));
        }

        if (p.Keys[0] == 'r' && p.Keys.Length == 2) return new(Replace(p.Keys[1], n));

        return Eval(p.Keys, n, p.HasCount, forOp: false, out string? msg) is { } m
            ? new(MoveTo(m, msg))
            : new(msg is null ? this : this with { Message = msg });
    }

    /// <summary>For <c>o</c> and <c>O</c>: the new line (where the cursor is) takes <paramref name="from"/>'s indent when <see cref="AutoIndent"/> is on.</summary>
    private static VimState WithAutoIndent(VimState s, string from)
    {
        if (!s.AutoIndent) return s;
        string indent = from[..IndentEnd(from)];
        if (indent.Length == 0) return s;
        return s with { Text = s.Text.Insert(indent), FreshIndentRow = s.Text.CursorRow };
    }

    private VimState OpenLine(VimMode mode, bool forward, int count = 1) =>
        this with { ReturnMode = Mode, Mode = mode, PromptForward = forward, CommandInput = new() { MaxUndo = 0 }, SearchCount = count };

    private VimState Undo(int n)
    {
        var t = Text;
        for (int i = 0; i < n && t.CanUndo; i++) t = t.Undo();
        return ReferenceEquals(t, Text) ? this with { Message = "Already at oldest change" } : this with { Text = t, Want = null };
    }

    private VimState Redo(int n)
    {
        var t = Text;
        for (int i = 0; i < n && t.CanRedo; i++) t = t.Redo();
        return ReferenceEquals(t, Text) ? this with { Message = "Already at newest change" } : this with { Text = t, Want = null };
    }

    private VimState Replace(char ch, int n)
    {
        var line = Text.CurrentLine;
        int end = Text.CursorCol;
        for (int i = 0; i < n; i++)
        {
            if (end >= line.Length) return this; // fewer than n characters: Vim does nothing
            end = VimMotion.Next(line, end);
        }
        if (char.IsControl(ch)) return this;

        var t = Select(Text, (Text.CursorRow, Text.CursorCol), (Text.CursorRow, end)).Insert(new string(ch, n));
        return this with { Text = Place(t, t.CursorRow, VimMotion.Prev(t.CurrentLine, t.CursorCol)), Want = null };
    }

    /// <summary>Join <paramref name="joins"/> lines onto <paramref name="row"/>, as <c>J</c> does.</summary>
    private VimState JoinFrom(int row, int joins)
    {
        var t = Text;
        var joined = new System.Text.StringBuilder(t.Lines[row]);
        int at = -1, done = 0;
        for (int i = 0; i < joins && row + done < t.Lines.Count - 1; i++)
        {
            string next = t.Lines[row + done + 1];
            int lead = IndentEnd(next);

            bool space = joined.Length > 0 && !char.IsWhiteSpace(joined[^1]) && lead < next.Length && next[lead] != ')';
            at = joined.Length;
            if (space) joined.Append(' ');
            joined.Append(next, lead, next.Length - lead);
            done++;
        }
        if (at < 0) return this;

        // One edit however many lines: joining through TextAreaState one line at a time copies the document each time.
        t = t.ReplaceLines(row, row + done, [joined.ToString()]);
        return this with { Text = Place(t, row, at), Want = null };
    }

    // ── Put ───────────────────────────────────────────────────────────────────

    private VimResult Put(Cmd1 p, bool after)
    {
        var reg = p.Register == '0' ? YankRegister : Register;
        if (reg.Text.Length == 0 && !reg.Linewise) return new(this);

        string text = reg.Text;
        int row = Text.CursorRow, col = Text.CursorCol;
        string line = Text.CurrentLine;

        if (reg.Linewise)
        {
            string block = string.Join("\n", Enumerable.Repeat(text, p.Count));
            var t = after
                ? Place(Text, row, line.Length).Insert("\n" + block)
                : Place(Text, row, 0).Insert(block + "\n");
            int first = after ? row + 1 : row;
            return new(this with { Text = PlaceOnFirstNonBlank(t, first), Want = null });
        }

        string repeated = string.Concat(Enumerable.Repeat(text, p.Count));
        int at = after && line.Length > 0 ? VimMotion.Next(line, col) : col;
        var put = Place(Text, row, at).Insert(repeated);

        // Single-line text leaves the cursor on its last character; a multi-line paste, where it began.
        var landed = repeated.Contains('\n')
            ? Place(put, row, at)
            : Place(put, put.CursorRow, VimMotion.Prev(put.CurrentLine, put.CursorCol));
        return new(this with { Text = landed, Want = null });
    }

    // ── Operators ─────────────────────────────────────────────────────────────

    private VimResult OperateOn(Cmd1 p, char op, string keys) => Operate(p with { Op = op, Keys = keys });

    private VimResult Operate(Cmd1 p)
    {
        var lines = Text.Lines;
        int row = Text.CursorRow, col = Text.CursorCol;
        string line = lines[row];

        Span span;
        if (p.Keys.Length == 1 && p.Keys[0] == p.Op)
        {
            int last = Math.Min(lines.Count - 1, row + p.Count - 1);
            span = new((row, 0), (last, lines[last].Length), true);
        }
        else if (p.Keys.Length == 2 && p.Keys[0] is 'i' or 'a')
        {
            if (VimTextObject.Find(lines, (row, col), p.Keys[1], p.Keys[0] == 'i', p.Count) is not { } obj) return new(this);
            if (obj.IsEmpty)
                return p.Op == 'c' ? new(this with { Mode = VimMode.Insert, Text = Place(Text, obj.Start.Row, obj.Start.Col) }) : new(this);
            span = new(obj.Start, obj.End, obj.Linewise);
        }
        else
        {
            Motion? motion;
            string? msg = null;

            // cw on an empty line has no word to change; it just starts typing, as Vim's does.
            if (p.Op == 'c' && p.Keys is "w" or "W" && line.Length == 0) return new(this with { Mode = VimMode.Insert });

            // cw is ce, as in Vim: it changes the word, not the white space after it.
            if (p.Op == 'c' && p.Keys is "w" or "W" && !VimMotion.IsBlank(line, col) && col < line.Length)
            {
                bool big = p.Keys == "W";
                Pos end = (row, VimMotion.EndOfRun(line, col, big));
                for (int i = 1; i < p.Count; i++) end = VimMotion.WordEnd(lines, end, big);
                motion = new Motion(end, Kind.Inclusive);
            }
            else motion = Eval(p.Keys, p.Count, p.HasCount, forOp: true, out msg);

            if (motion is not { } m) return new(msg is null ? this : this with { Message = msg });
            if (SpanOf(m, row, col) is not { } sp) return new(this);
            span = sp;
        }

        return Apply(p, span);
    }

    private Span? SpanOf(Motion m, int row, int col)
    {
        var lines = Text.Lines;
        Pos cursor = (row, col), target = m.Target;
        Pos a = target.CompareTo(cursor) < 0 ? target : cursor;
        Pos b = target.CompareTo(cursor) < 0 ? cursor : target;

        switch (m.Kind)
        {
            case Kind.Linewise:
                return new((a.Row, 0), (b.Row, lines[b.Row].Length), true);

            case Kind.Inclusive:
                b = (b.Row, VimMotion.Next(lines[b.Row], b.Col));
                break;

            case Kind.Exclusive when b.Col == 0 && b.Row > a.Row:
                // An exclusive motion that ends in column 0 stops at the end of the line before, and when it
                // began at or before the first non-blank it takes the whole lines (Vim's "o_v" rule).
                b = (b.Row - 1, lines[b.Row - 1].Length);
                if (a.Col <= IndentEnd(lines[a.Row])) return new((a.Row, 0), (b.Row, b.Col), true);
                break;
        }
        return a.CompareTo(b) >= 0 ? null : new Span(a, b, false);
    }

    private VimResult Apply(Cmd1 p, Span span)
    {
        var lines = Text.Lines;
        var (a, b, linewise) = (span.Start, span.End, span.Linewise);
        char op = p.Op;

        if (op is '>' or '<')
            return new(Indent(a.Row, b.Row, op == '>', 1));

        string taken = linewise ? RowsText(lines, a.Row, b.Row) : Select(Text, a, b).SelectedText;
        var reg = new VimRegister(taken, linewise);
        var s = this with { Register = reg, YankRegister = op == 'y' ? reg : YankRegister, Want = null };
        ICmd? cmd = SyncClipboard ? Cmd.SetClipboard(reg.ClipboardText) : null;

        if (op == 'y')
        {
            if (!linewise) return new(s with { Text = Place(Text, a.Row, a.Col) }, cmd);
            int col = Text.CursorRow == a.Row ? Text.CursorCol : VimMotion.OnChar(lines[a.Row], Text.CursorCol);
            return new(s with { Text = Place(Text, a.Row, col) }, cmd);
        }

        if (op == 'c')
        {
            var t = linewise ? DeleteSpan(Text, (a.Row, 0), (b.Row, lines[b.Row].Length)) : DeleteSpan(Text, a, b);
            t = Place(t, a.Row, linewise ? 0 : a.Col);
            return new(s with
            {
                Mode = VimMode.Insert, Text = t,
                Joined = linewise || t.CursorCol == a.Col ? null : (t, Select(Text, a, b)),
            }, cmd);
        }

        return new(s with { Text = linewise ? DeleteRows(Text, a.Row, b.Row) : DeleteSpan(Text, a, b) }, cmd);
    }

    private static TextAreaState DeleteRows(TextAreaState t, int r1, int r2)
    {
        var lines = t.Lines;
        if (r2 < lines.Count - 1)
        {
            t = DeleteSpan(t, (r1, 0), (r2 + 1, 0));
            return Place(t, r1, VimMotion.FirstNonBlank(t.Lines[r1]));
        }
        if (r1 > 0)
        {
            t = DeleteSpan(t, (r1 - 1, lines[r1 - 1].Length), (r2, lines[r2].Length));
            return Place(t, r1 - 1, VimMotion.FirstNonBlank(t.Lines[r1 - 1]));
        }
        return Place(DeleteSpan(t, (0, 0), (r2, lines[r2].Length)), 0, 0);
    }

    private VimState Indent(int r1, int r2, bool right, int times)
    {
        var t = Text;
        var changed = new string[r2 - r1 + 1];
        bool any = false;
        for (int row = r1; row <= r2; row++)
        {
            string line = t.Lines[row], was = line;
            for (int i = 0; i < times; i++)
            {
                if (right)
                {
                    if (line.Length > 0) line = IndentUnit + line;
                    continue;
                }

                int k = 0;
                if (line.StartsWith(IndentUnit, StringComparison.Ordinal)) k = IndentUnit.Length;
                else if (line.StartsWith('\t')) k = 1;
                else while (k < IndentUnit.Length && k < line.Length && line[k] == ' ') k++;
                line = line[k..];
            }
            changed[row - r1] = line;
            any |= !ReferenceEquals(line, was) && line != was;
        }

        // One edit for the whole range, not one per line: that copied the document once per line.
        if (any) t = t.ReplaceLines(r1, r2, changed);
        return this with { Text = Place(t, r1, VimMotion.FirstNonBlank(t.Lines[r1])), Want = null };
    }

    private static string RowsText(IReadOnlyList<string> lines, int r1, int r2)
    {
        if (r1 == r2) return lines[r1];
        var sb = new System.Text.StringBuilder(lines[r1]);
        for (int r = r1 + 1; r <= r2; r++) sb.Append('\n').Append(lines[r]);
        return sb.ToString();
    }

    // ── Motions ───────────────────────────────────────────────────────────────

    /// <summary>Where the keys would send the cursor, or null when they cannot (and <paramref name="message"/> says why, if it matters).</summary>
    private Motion? Eval(string keys, int n, bool hasCount, bool forOp, out string? message)
    {
        message = null;
        var lines = Text.Lines;
        int row = Text.CursorRow, col = Text.CursorCol;
        string line = lines[row];
        int last = lines.Count - 1;
        Pos here = (row, col);

        switch (keys)
        {
            case "h":
            {
                int t = col;
                for (int i = 0; i < n && t > 0; i++) t = VimMotion.Prev(line, t);
                return t == col ? null : new Motion((row, t), Kind.Exclusive);
            }
            case "l":
            {
                int t = col, limit = forOp ? line.Length : VimMotion.Last(line);
                for (int i = 0; i < n && t < limit; i++) t = VimMotion.Next(line, t);
                return t == col ? null : new Motion((row, t), Kind.Exclusive);
            }
            case "j":
            case "k":
            {
                int to = Math.Clamp(keys == "j" ? row + n : row - n, 0, last);
                if (to == row) return null;
                int want = Want ?? VimMotion.Width(line, col);
                return new Motion((to, VimMotion.ColAtWidth(lines[to], want)), Kind.Linewise, Vertical: true);
            }
            case "0": return new Motion((row, 0), Kind.Exclusive);
            case "^": return new Motion((row, VimMotion.FirstNonBlank(line)), Kind.Exclusive);
            case "$":
            {
                int to = row + n - 1;
                if (to > last) return null;
                return new Motion((to, VimMotion.Last(lines[to])), Kind.Inclusive, Want: int.MaxValue);
            }
            case "gg":
            case "G":
            {
                int to = hasCount ? Math.Clamp(n - 1, 0, last) : keys == "gg" ? 0 : last;
                return new Motion((to, VimMotion.FirstNonBlank(lines[to])), Kind.Linewise);
            }

            case "w": case "W": case "b": case "B": case "e": case "E":
            {
                bool big = keys is "W" or "B" or "E";
                Pos pos = here, before = here;
                for (int i = 0; i < n; i++)
                {
                    before = pos;
                    Pos moved = keys switch
                    {
                        "w" or "W" => VimMotion.WordForward(lines, pos, big),
                        "b" or "B" => VimMotion.WordBackward(lines, pos, big),
                        _ => VimMotion.WordEnd(lines, pos, big),
                    };
                    if (moved == pos) break;
                    pos = moved;
                }

                // dw on the last word of a line stops at the end of that line instead of eating the break.
                if (forOp && keys is "w" or "W" && pos.Row > before.Row)
                    pos = (before.Row, lines[before.Row].Length);

                if (!forOp) pos = (pos.Row, VimMotion.OnChar(lines[pos.Row], pos.Col));
                if (pos == here) return null;
                return new Motion(pos, keys is "e" or "E" ? Kind.Inclusive : Kind.Exclusive);
            }

            case "H": case "M": case "L":
            {
                if (ViewportHeight <= 0) return null;
                int top = Math.Clamp(ScrollRow, 0, last), bottom = Math.Min(last, top + ViewportHeight - 1);
                int to = keys switch
                {
                    "H" => Math.Min(top + n - 1, bottom),
                    "L" => Math.Max(bottom - (n - 1), top),
                    _ => top + (bottom - top) / 2,
                };
                return new Motion((to, VimMotion.FirstNonBlank(lines[to])), Kind.Linewise);
            }

            case "\u0004": case "\u0015": case "\u0006": case "\u0002": case "\u0005": case "\u0019":
            case "zz": case "zt": case "zb":
                return forOp || ViewportHeight <= 0 ? null : Scroll(keys[0] == 'z' ? keys : keys[0].ToString(), n, hasCount);

            case "%":
            {
                if (hasCount)
                {
                    // N% is the line N percent of the way down the file, not a bracket.
                    if (n > 100) return null;
                    int to = Math.Clamp((n * lines.Count + 99) / 100 - 1, 0, last);
                    return new Motion((to, VimMotion.FirstNonBlank(lines[to])), Kind.Linewise);
                }
                return VimTextObject.MatchBracket(lines, here) is { } m ? new Motion(m, Kind.Inclusive) : null;
            }

            case "}":
            {
                int r = row;
                for (int i = 0; i < n; i++)
                {
                    // Out of the blank lines it is on, then on to the next one.
                    while (r < last && lines[r].Length == 0) r++;
                    while (r < last && lines[r].Length != 0) r++;
                }
                Pos to = lines[r].Length == 0 ? (r, 0) : (r, forOp ? lines[r].Length : VimMotion.Last(lines[r]));
                return to == here ? null : new Motion(to, Kind.Exclusive);
            }

            case "{":
            {
                int r = row;
                for (int i = 0; i < n; i++)
                {
                    while (r > 0 && lines[r].Length == 0) r--;
                    while (r > 0 && lines[r].Length != 0) r--;
                }
                return (r, 0) == here ? null : new Motion((r, 0), Kind.Exclusive);
            }

            case ";":
            case ",":
            {
                if (LastFind is not { } f) return null;
                bool forward = keys == ";" ? f.Forward : !f.Forward;
                int at = VimMotion.Find(line, col, f.Char, forward, f.Till, n, repeat: true);
                return at < 0 ? null : new Motion((row, at), forward ? Kind.Inclusive : Kind.Exclusive);
            }

            case "n":
            case "N":
            {
                if (LastSearch is not { } pattern) { message = "E35: No previous regular expression"; return null; }
                bool forward = (keys == "n") == SearchForward;
                Pos at = here;
                for (int i = 0; i < n; i++)
                {
                    if (VimMotion.Search(lines, at, pattern, forward, out bool wrapped) is not { } hit)
                    {
                        message = $"E486: Pattern not found: {pattern}";
                        return null;
                    }
                    at = hit;
                    if (wrapped) message = forward ? "search hit BOTTOM, continuing at TOP" : "search hit TOP, continuing at BOTTOM";
                }
                return new Motion(at, Kind.Exclusive, Message: message);
            }
        }

        if (keys.Length == 2 && keys[0] is 'f' or 'F' or 't' or 'T')
        {
            bool forward = keys[0] is 'f' or 't', till = keys[0] is 't' or 'T';
            int at = VimMotion.Find(line, col, keys[1], forward, till, n, repeat: false);
            return at < 0 ? null : new Motion((row, at), forward ? Kind.Inclusive : Kind.Exclusive,
                Find: (keys[1], forward, till));
        }
        return null;
    }

    /// <summary>
    /// Paging and scrolling, which move the window and the cursor together by Vim's rules: Ctrl+D and Ctrl+U
    /// half a window (a count is how many lines, once), Ctrl+F and Ctrl+B a window less two lines of overlap,
    /// Ctrl+E and Ctrl+Y one line, and <c>zz zt zb</c> put the cursor's line in the middle, at the top or at the
    /// bottom. The window never scrolls so far that fewer than a full window of the document is lost off its
    /// end (Ctrl+D) or past its start (Ctrl+U); the cursor goes the whole distance regardless. Null when
    /// nothing would move.
    /// </summary>
    private Motion? Scroll(string key, int n, bool hasCount)
    {
        var lines = Text.Lines;
        int last = lines.Count - 1, row = Text.CursorRow, h = ViewportHeight;
        int top = Math.Clamp(ScrollRow, 0, last);
        int newTop = top, newRow = row;

        switch (key)
        {
            case "\u0004":
                if (row >= last) return null;
                int down = hasCount ? n : Math.Max(1, h / 2);
                newTop = Math.Clamp(top + down, top, Math.Max(top, last - h + 1));
                newRow = Math.Min(last, row + down);
                break;
            case "\u0015":
                if (row == 0) return null;
                int up = hasCount ? n : Math.Max(1, h / 2);
                newTop = Math.Max(0, top - up);
                newRow = Math.Max(0, row - up);
                break;
            case "\u0006":
                newTop = Math.Min(last, top + n * Math.Max(1, h - 2));
                newRow = Math.Max(row, newTop);
                break;
            case "\u0002":
                newTop = Math.Max(0, top - n * Math.Max(1, h - 2));
                newRow = Math.Min(row, newTop + h - 1);
                break;
            case "\u0005":
                newTop = Math.Min(last, top + n);
                newRow = Math.Max(row, newTop);
                break;
            case "\u0019":
                newTop = Math.Max(0, top - n);
                newRow = Math.Min(row, newTop + h - 1);
                break;
            case "zz": newTop = Math.Max(0, row - h / 2); break;
            case "zt": newTop = row; break;
            case "zb": newTop = Math.Max(0, row - h + 1); break;
        }
        if (newTop == top && newRow == row) return null;

        if (key[0] == 'z') return new Motion((row, Text.CursorCol), Kind.Exclusive, Scroll: newTop);

        // Ctrl+E and Ctrl+Y keep the column, as j and k do; the page keys go to the first character, as Vim's default does.
        if (key is "\u0005" or "\u0019")
        {
            int want = Want ?? VimMotion.Width(lines[row], Text.CursorCol);
            return new Motion((newRow, VimMotion.ColAtWidth(lines[newRow], want)), Kind.Linewise, Vertical: true, Scroll: newTop);
        }
        return new Motion((newRow, VimMotion.FirstNonBlank(lines[newRow])), Kind.Linewise, Scroll: newTop);
    }

    private VimState MoveTo(Motion m, string? message)
    {
        var lines = Text.Lines;
        int row = Math.Clamp(m.Target.Row, 0, lines.Count - 1);
        int col = VimMotion.OnChar(lines[row], m.Target.Col);
        int? want = m.Want ?? (m.Vertical ? Want ?? VimMotion.Width(Text.CurrentLine, Text.CursorCol) : null);
        return this with
        {
            Text = Place(Text, row, col),
            Want = want,
            LastFind = m.Find ?? LastFind,
            ScrollRow = m.Scroll ?? ScrollRow,
            Message = message ?? m.Message ?? "",
        };
    }

    // ── Visual mode ───────────────────────────────────────────────────────────

    private VimResult Visual(Cmd1 p)
    {
        var lines = Text.Lines;
        int n = p.Count;
        string keys = p.Keys;
        bool line = Mode == VimMode.VisualLine;

        switch (keys)
        {
            case "v": return new(Mode == VimMode.Visual ? ExitVisual() : this with { Mode = VimMode.Visual });
            case "V": return new(Mode == VimMode.VisualLine ? ExitVisual() : this with { Mode = VimMode.VisualLine });
            case "o":
            {
                if (VisualAnchor is not { } a) return new(this);
                a = Clamp(a, lines);
                return new(this with { VisualAnchor = (Text.CursorRow, Text.CursorCol), Text = Place(Text, a.Row, a.Col), Want = null });
            }
            case ":": return new(ExitVisual().OpenLine(VimMode.CommandLine, true));
            case "/": return new(OpenLine(VimMode.Search, true, n));
            case "?": return new(OpenLine(VimMode.Search, false, n));

            case "iw": case "aw": case "iW": case "aW": case "ip": case "ap":
            case "i(": case "a(": case "i)": case "a)": case "ib": case "ab":
            case "i{": case "a{": case "i}": case "a}": case "iB": case "aB":
            case "i[": case "a[": case "i]": case "a]": case "i<": case "a<": case "i>": case "a>":
            case "i\"": case "a\"": case "i'": case "a'": case "i`": case "a`":
                return new(VisualObject(keys[1], keys[0] == 'i', n));

            case "p": case "P": return VisualPut(p, keepRegister: keys == "P");

            case "d": case "x": case "y": case "c": case "s":
            case "X": case "D": case "Y": case "C": case "S": case ">": case "<": case "J":
                return VisualOperate(p, keys[0], line);
        }

        return Eval(keys, n, p.HasCount, forOp: false, out string? msg) is { } m
            ? new(MoveTo(m, msg))
            : new(msg is null ? this : this with { Message = msg });
    }

    /// <summary>
    /// A text object in Visual mode: with nothing but one character selected, the object replaces the
    /// selection. With more, a word or paragraph object grows it forward by one more, and a bracket
    /// object takes the next enclosing pair that is bigger than the selection, as Vim does. A linewise
    /// object (<c>ip</c>, or a block's lines) turns characterwise Visual into Visual line.
    /// </summary>
    private VimState VisualObject(char obj, bool inner, int count)
    {
        var lines = Text.Lines;
        Pos cursor = (Text.CursorRow, Text.CursorCol);
        var anchor = Clamp(VisualAnchor ?? cursor, lines);
        Pos lo = anchor.CompareTo(cursor) <= 0 ? anchor : cursor, hi = anchor.CompareTo(cursor) <= 0 ? cursor : anchor;
        bool grow = anchor != cursor;

        VimTextObject.Result? found = null;
        if (grow && obj is 'w' or 'W' && anchor.CompareTo(cursor) < 0)
        {
            string line = lines[cursor.Row];
            int next = VimMotion.Next(line, cursor.Col);
            if (next < line.Length && VimTextObject.Find(lines, (cursor.Row, next), obj, inner, count) is { } w)
                found = w with { Start = anchor };
        }
        else if (grow && obj == 'p' && anchor.CompareTo(cursor) < 0)
        {
            if (cursor.Row + 1 < lines.Count && VimTextObject.Find(lines, (cursor.Row + 1, 0), obj, inner, count) is { } q)
                found = q with { Start = (anchor.Row, 0) };
        }
        else if (grow && obj is not ('w' or 'W' or 'p' or '"' or '\'' or '`'))
        {
            // The first pair that holds the whole selection and more.
            for (int k = Math.Max(1, count); k <= Math.Max(1, count) + 32; k++)
            {
                if (VimTextObject.Find(lines, lo, obj, inner, k) is not { } cand) break;
                var last = cand.Linewise ? (cand.End.Row, int.MaxValue) : (cand.End.Row, cand.End.Col - 1);
                var first = cand.Linewise ? (cand.Start.Row, 0) : cand.Start;
                if (first.CompareTo(lo) <= 0 && last.CompareTo(hi) >= 0 && (first != lo || last != hi)) { found = cand; break; }
            }
        }
        else found = VimTextObject.Find(lines, cursor, obj, inner, count);

        if (found is not { } r || r.IsEmpty) return this;

        if (r.Linewise)
            return this with
            {
                Mode = VimMode.VisualLine,
                VisualAnchor = (r.Start.Row, 0),
                Text = Place(Text, r.End.Row, VimMotion.OnChar(lines[r.End.Row], Math.Min(Text.CursorCol, lines[r.End.Row].Length))),
                Want = null,
            };

        // The selection is inclusive: its end is the last character of the span, which may be the line break
        // before column 0 of the row the span ends on.
        Pos endPos = r.End.Col > 0 ? (r.End.Row, VimMotion.Prev(lines[r.End.Row], r.End.Col))
            : r.End.Row > r.Start.Row ? (r.End.Row - 1, VimMotion.Last(lines[r.End.Row - 1])) : r.Start;
        return this with { VisualAnchor = r.Start, Text = Place(Text, endPos.Row, endPos.Col), Want = null };
    }

    private VimState ExitVisual() => this with { Mode = VimMode.Normal, VisualAnchor = null };

    /// <summary>The Visual selection as a span to act on, ordered, and its two ends.</summary>
    private (Span Span, Pos Lo, Pos Hi) SelectionSpan(bool linewise)
    {
        var lines = Text.Lines;
        var anchor = Clamp(VisualAnchor ?? (Text.CursorRow, Text.CursorCol), lines);
        Pos cursor = (Text.CursorRow, Text.CursorCol);
        Pos a = anchor.CompareTo(cursor) <= 0 ? anchor : cursor;
        Pos b = anchor.CompareTo(cursor) <= 0 ? cursor : anchor;

        if (linewise) return (new Span((a.Row, 0), (b.Row, lines[b.Row].Length), true), a, b);

        // Inclusive of the character under the cursor; on an empty line that includes its line break.
        Pos end = (b.Row, VimMotion.Next(lines[b.Row], b.Col));
        if (lines[b.Row].Length == 0 && b.Row < lines.Count - 1) end = (b.Row + 1, 0);
        return (new Span(a, end, false), a, b);
    }

    private VimResult VisualOperate(Cmd1 p, char key, bool lineMode)
    {
        // Capital letters (and J, >, <) always take whole lines.
        bool linewise = lineMode || key is 'X' or 'D' or 'Y' or 'C' or 'S' or '>' or '<' or 'J';
        var (span, a, b) = SelectionSpan(linewise);

        var s = ExitVisual();
        if (key == 'J') return new(s.JoinFrom(a.Row, Math.Max(1, b.Row - a.Row)));
        if (key is '>' or '<') return new(s.Indent(a.Row, b.Row, key == '>', p.Count));

        char op = key switch { 'd' or 'x' or 'X' or 'D' => 'd', 'y' or 'Y' => 'y', _ => 'c' };
        return s.Apply(p with { Op = op }, span);
    }

    /// <summary>
    /// <c>p</c> over a selection: the register's text takes the selection's place. The text that was
    /// there goes to the unnamed register, as in Vim, so a second <c>p</c> pastes what the first replaced;
    /// <c>"0p</c> still pastes the last yank, which this leaves alone. <c>P</c> does not touch the register.
    /// A linewise register over a characterwise selection splits the line around it, and a characterwise one
    /// over whole lines takes a line of its own.
    /// </summary>
    private VimResult VisualPut(Cmd1 p, bool keepRegister)
    {
        var reg = p.Register == '0' ? YankRegister : Register;
        if (reg.Text.Length == 0 && !reg.Linewise)
            return new(ExitVisual() with { Message = $"E353: Nothing in register {(p.Register == '0' ? "0" : "\"")}" });

        bool lineMode = Mode == VimMode.VisualLine;
        var lines = Text.Lines;
        var (span, a, _) = SelectionSpan(lineMode);
        string taken = lineMode ? RowsText(lines, span.Start.Row, span.End.Row) : Select(Text, span.Start, span.End).SelectedText;
        var replaced = new VimRegister(taken, lineMode);

        string block = reg.Linewise
            ? string.Join("\n", Enumerable.Repeat(reg.Text, p.Count))
            : string.Concat(Enumerable.Repeat(reg.Text, p.Count));
        var s = ExitVisual();

        TextAreaState t;
        if (reg.Linewise && !lineMode)
        {
            // Whole lines inside a line: it is split, the lines go between the halves.
            t = Select(Text, span.Start, span.End).Insert("\n" + block + "\n");
            t = PlaceOnFirstNonBlank(t, a.Row + 1);
        }
        else if (reg.Linewise)
        {
            t = Select(Text, span.Start, span.End).Insert(block);
            t = PlaceOnFirstNonBlank(t, a.Row);
        }
        else
        {
            t = Select(Text, span.Start, span.End).Insert(block);
            t = block.Contains('\n')
                ? Place(t, a.Row, a.Col)
                : Place(t, t.CursorRow, VimMotion.Prev(t.CurrentLine, t.CursorCol));
        }

        ICmd? cmd = SyncClipboard && !keepRegister ? Cmd.SetClipboard(replaced.ClipboardText) : null;
        return new(s with { Text = t, Want = null, Register = keepRegister ? Register : replaced }, cmd);
    }

    // ── Helpers over TextAreaState ────────────────────────────────────────────

    private static Pos Clamp(Pos p, IReadOnlyList<string> lines)
    {
        int row = Math.Clamp(p.Row, 0, lines.Count - 1);
        return (row, Math.Min(p.Col, lines[row].Length));
    }

    private static int IndentEnd(string line)
    {
        int c = 0;
        while (c < line.Length && char.IsWhiteSpace(line[c])) c++;
        return c;
    }

    /// <summary>The cursor at <paramref name="row"/>, <paramref name="col"/>, nothing selected; history and text untouched.</summary>
    private static TextAreaState Place(TextAreaState t, int row, int col) =>
        t.HasSelection
            ? t with { SelectionAnchor = null, CursorRow = row, CursorCol = col }
            : t with { CursorRow = row, CursorCol = col };

    /// <summary>
    /// The cursor where a linewise put leaves it: on the first character of the first line put, or of the last
    /// line there is when <see cref="TextAreaState.MaxLines"/> cut the paste off before that one.
    /// </summary>
    private static TextAreaState PlaceOnFirstNonBlank(TextAreaState t, int row)
    {
        row = Math.Min(row, t.Lines.Count - 1);
        return Place(t, row, VimMotion.FirstNonBlank(t.Lines[row]));
    }

    /// <summary>Select <c>[a, b)</c> with the cursor at <paramref name="b"/>: how a span is read or removed through <see cref="TextAreaState"/>.</summary>
    private static TextAreaState Select(TextAreaState t, Pos a, Pos b) =>
        Place(t, b.Row, b.Col) with { SelectionAnchor = a };

    private static TextAreaState DeleteSpan(TextAreaState t, Pos a, Pos b) =>
        a.CompareTo(b) >= 0 ? Place(t, a.Row, a.Col) : Select(t, a, b).DeleteSelection();
}
