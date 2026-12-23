# State reducers

Editing and selection are the two places a terminal UI usually grows hidden state: a text
box that owns its cursor, a list that owns its scroll position. ConsoleForge puts both in
your model instead, as plain values.

Six reducers live in `ConsoleForge.Core`:

| Reducer | Owns |
|---|---|
| <xref:ConsoleForge.Core.TextInputState> | One line of text and a cursor. |
| <xref:ConsoleForge.Core.TextAreaState> | Many lines, a cursor row and column. |
| <xref:ConsoleForge.Core.VimState> | Vim-style modal editing over a `TextAreaState`: mode, pending keys, registers, last search. |
| <xref:ConsoleForge.Core.ListState> | A count, a selected index, a scroll offset, a viewport. |
| <xref:ConsoleForge.Core.TableState> | `ListState` for rows, plus a selected column, a first visible column and the column widths. |
| <xref:ConsoleForge.Core.TreeState> | The open nodes of a tree, the selected node's id, a scroll offset, a viewport. |

Each is an immutable record. Every method returns a new one. The matching widget renders
what you pass it and delegates its key handling to the same reducer, so the widget and the
state cannot drift apart.

## TextInputState

Store it in your model, fold keys into it, and read it back out in `View()`:

```csharp
sealed record Model(TextInputState Filter) : IModel
{
    public Step Update(IMsg msg) => msg switch
    {
        KeyMsg k => (this with { Filter = Filter.HandleKey(k) }, null),
        _        => (this, null),
    };

    public IWidget View() => new TextInput(Filter);
}
```

`HandleKey` covers the usual bindings: arrows, Home and End, Backspace and Delete, and word-
wise deletion. `Insert`, `DeleteWordBackward`, `DeleteWordForward` and `Clear` are there when
you want to drive it yourself.

`Cursor` is an index into `Value` in UTF-16 code units, always kept on a grapheme cluster
boundary. An emoji or an accented letter moves and deletes as one unit, never leaving half a
surrogate pair behind. It is **not** a column: a wide glyph occupies two columns but one
cursor step.

Out-of-range or mid-cluster values are normalised on construction, so a `with` expression
cannot produce a broken state — `Filter with { Value = shorterText }` pulls the cursor back
into range for you rather than leaving it dangling.

**Selection.** Hold Shift with Left, Right, Home, End, `Ctrl+←`/`Ctrl+→` (or `Ctrl+A`/`Ctrl+E`)
to select: the selection runs from where the cursor started (`SelectionAnchor`) to where it
is now, whichever comes first — `SelectionStart`, `SelectionEnd`, `HasSelection` and
`SelectedText` read it back. The same key without Shift drops the selection. Typing,
`Insert` (so a paste), Backspace, Delete and the word deletions replace or delete it first.
Both ends sit on grapheme cluster boundaries, so a selection never cuts an emoji in half.

`SelectAll()`, `Copy()` and `Cut()` are methods rather than key bindings, because which keys
an app gives them is its choice — `HandleKey` ignores Ctrl+C, Ctrl+X and Ctrl+V. `Copy()` and
`Cut()` return the next state and a `Cmd.SetClipboard` for the selected text; with nothing
selected the command is `null` (an empty copy would wipe the clipboard) and the state comes
back unchanged. Copy leaves the state as it was; Cut removes the selection.

```csharp
public Step Update(IMsg msg) => msg switch
{
    KeyMsg { Ctrl: true, Key: ConsoleKey.C } => Wrap(Filter.Copy()),
    KeyMsg { Ctrl: true, Key: ConsoleKey.X } => Wrap(Filter.Cut()),
    KeyMsg { Ctrl: true, Key: ConsoleKey.L } => (this with { Filter = Filter.SelectAll() }, null),
    PasteMsg p                               => (this with { Filter = Filter.Insert(p.Text) }, null),
    KeyMsg k                                 => (this with { Filter = Filter.HandleKey(k) }, null),
    _                                        => (this, null),
};

Step Wrap((TextInputState State, ICmd? Cmd) r) => (this with { Filter = r.State }, r.Cmd);
```

`TextInput` draws the selection in reverse video while it has focus. Reading the clipboard
back for paste is `Cmd.RequestClipboard`, which most terminals refuse; a terminal's own
paste arrives as `PasteMsg`.

## TextAreaState

The same shape across `Lines`, with `CursorRow` and `CursorCol`. `Text()` joins the lines
back together, taking the newline you want:

```csharp
var body = Draft.Text();            // "\n"
var crlf = Draft.Text("\r\n");
```

`SplitLine`, `JoinWithPrevious` and `JoinWithNext` are the Enter and Backspace cases spelled
out, and `MaxLines` caps growth. `CurrentLine` and `IsEmpty` save you indexing by hand.
`ReplaceLines(first, last, lines)` replaces a range of whole lines as one edit and one undo step: reach
for it instead of a loop of `Insert` calls, which copies the line list once per line.

Selection works as in `TextInputState`, across lines: the anchor is a `(Row, Col)`, Shift with
Up and Down extends it as well, and `SelectionStart`/`SelectionEnd` are `(Row, Col)` pairs.
`SelectedText` joins the lines with `\n`; `Cut()` across lines joins what is left of the
first and last line. `Insert` replaces a selection, and Enter replaces it with a line break
(and does nothing at `MaxLines` when that would leave the selection half removed). `Copy()`,
`Cut()` and `SelectAll()` behave as in `TextInputState`.

## Undo and redo

`TextInputState` and `TextAreaState` keep their own undo history, so Ctrl+Z needs no extra
code: `HandleKey` binds Ctrl+Z to `Undo()` and Ctrl+Y or Ctrl+Shift+Z to `Redo()`. (A terminal
only reports Ctrl+Shift+Z when it speaks the Kitty keyboard protocol or something like it;
Ctrl+Y works everywhere.) The history lives inside the state record, so it is part of your model
and a copy of the model has its own.

```csharp
KeyMsg k => (this with { Body = Body.HandleKey(k) }, null),   // Ctrl+Z, Ctrl+Y included

Body.CanUndo   Body.CanRedo   Body.UndoDepth   Body.RedoDepth
Body = Body.Undo();   Body = Body.Redo();     // same instance when there is nothing to do
Body = Body.ClearHistory();                   // after loading a file
```

**What is one step.** A run of typed characters, a run of Backspaces and a run of Deletes are
one step each. A cursor or selection move, Enter, a paste (`Insert`), a cut, an edit that
replaces a selection, a word or line deletion, or a switch from one of those kinds to another
ends the run and starts a new step. No clock is involved, so a pause does not end a run and
tests need no timing. `Undo()` restores the text and the cursor and selection as they were
before the step; `Redo()` restores them as the step left them. A new edit after an undo discards
what could have been redone.

**What is not an edit.** Replacing the text wholesale starts over with no history:
`state with { Value = … }`, `state with { Lines = … }`, a constructor, and `Clear()` (which
empties the text and drops the history, so Ctrl+Z after a submitted message does not bring it
back). Use `SelectAll().DeleteSelection()` for a clear that can be undone. Moving the cursor
with `with { Cursor = … }` keeps the history and ends nothing by itself. Equality ignores the
history and `MaxUndo`: two states with the same text, cursor and selection are equal.

**Memory.** A step stores the text it removed and the text it inserted, with their position and
four cursor values: not the document. Typing into a 3000-line `TextAreaState` costs the same per
step as into a one-line one, and a run of 500 keystrokes is one step holding 500 characters.
At most `MaxUndo` steps are kept (default 100; set `MaxUndo = 0` to turn history off), the oldest
dropped first. One large edit is one large step: pasting or cutting a whole file keeps that
text until it ages out or `ClearHistory()` is called.

The `TextInput` and `TextArea` widgets hold the text and cursor, not a state, so they have no
history of their own; to get undo, keep the state in your model and build the widget from it
(`new TextArea(Body)`).

## Vim editing

`VimState` is modal editing as a reducer over a `TextAreaState`: Normal, Insert, Visual (`v`),
Visual line (`V`), the `:` line and the `/` `?` search line. The text, the mode, the half-typed
command, two registers and the last search all live in the record; `HandleKey` is the only place
they change. It is not a widget, so any app that has a `TextAreaState` can have Vim keys, and the
editor you draw is still a plain `TextArea`.

<!-- doccheck: snippet -->
```csharp
sealed record Editor(VimState Vim, string? Status = null) : IModel
{
    public Step Update(IMsg msg)
    {
        // The editor's height is a layout result: the framework reports it for a keyed widget. Paging
        // (Ctrl+D, H, zz) and keeping the cursor in view need it.
        if (msg is RegionChangedMsg { FocusKey: "editor" } region)
            return (this with { Vim = Vim.WithViewport(region.Region.Height) }, null);

        if (msg is not KeyMsg key) return (this, null);

        // Everything that happens to the text is in the state; the result only carries what the
        // app has to do: a command for the clipboard, and an ex command to carry out.
        var (vim, cmd, ex) = Vim.HandleKey(key);
        var next = this with { Vim = vim };

        return ex switch
        {
            { Kind: VimExKind.Quit }      => (next, Cmd.Quit()),
            { Kind: VimExKind.Write }     => (next with { Status = "written" }, cmd),
            { Kind: VimExKind.WriteQuit } => (next, Cmd.Quit()),
            { Name: "set" }               => (next with { Status = $"set {ex.Args}" }, cmd),
            _                             => (next, cmd),
        };
    }

    public IWidget View() => new Container(Axis.Vertical,
    [
        // DisplayText is the text with the Visual selection drawn in; CursorShape is a block in
        // Normal mode and a bar in Insert.
        // ScrollRow is the state's: it keeps the cursor in view and moves with Ctrl+D and zz.
        new TextArea(Vim.DisplayText, Vim.ScrollRow)
        {
            HasFocus = true, FocusKey = "editor", CursorShape = Vim.CursorShape, SelectionEnd = Vim.HighlightEnd,
        },
        new TextBlock(StatusLine) { Height = SizeConstraint.Fixed(1) },
    ]);

    // The mode, then what is half typed: "d2" mid-command, ":wq" on the command line.
    string StatusLine => Vim.Prompt is { } prompt
        ? $"{prompt}{Vim.CommandLine}"
        : $"-- {Vim.Label} --  {Vim.PendingKeys}  {Vim.Message}{Status}";
}
```

**The result.** `HandleKey` returns a `VimResult(State, Cmd, Ex)`. `State` is the next state.
`Cmd` is a `Cmd.SetClipboard` for text a yank or delete just took, and only when you set
`SyncClipboard = true` (like Vim's `clipboard=unnamed`); by default it is always null and the
registers stay inside the state. `Ex` is the command line the user ran with Enter on a `:` line:
a `VimExCommand` with a `Kind` (`Write` for `:w`, `Quit` for `:q`, `WriteQuit` for `:wq` and
`:x`, `Unknown` for anything else), the `Name` and `Args` as typed, `Force` for a trailing `!`
(`:q!`) and the whole `Text`. Saving and quitting are yours, because you own the file and the
program; an unknown `:foo bar` arrives as `Name = "foo"`, `Args = "bar"` so an app defines its
own commands. `:42` and `:$` move the cursor and are not reported. Getting the clipboard *in* is
also the app's: hand a `PasteMsg` to `vim.Paste(text)`, which inserts in Insert mode and appends
to the command line in the two line modes.

**What is in.**

| | |
|---|---|
| Motions | `h j k l`, `w b e`, `W B E`, `0 ^ $`, `gg G` (`5G` is line 5), `f F t T` with `;` `,`, `n N`, `%` (the matching `( ) [ ] { }`, across lines; `50%` is halfway down the file), `{` `}` (blank lines); arrows, Home, End and Delete work too. Every motion takes a count. |
| Operators | `d c y > <` with a motion (`d2w`, `cw`, `y$`, `>j`, `d%`, `y}`), a text object, doubled for lines (`dd`, `2yy`, `cc`, `>>`), and on a Visual selection. `x X D C s S Y` are the usual shortcuts. |
| Text objects | `iw aw iW aW`, `i( a( ib ab` (`)` too), `i{ a{ iB aB` (`}`), `i[ a[`, `i< a<`, `i" a" i' a'`, ``i` a` ``, `ip ap`. After an operator (`ci(`, `di'`, `yap`) and in Visual mode (`vi(`, and `i(` again to grow to the next pair). Brackets and paragraphs span lines; quotes stay on the line. `2i(` takes the second pair out. |
| Put and registers | `p`, `P` with characterwise or linewise registers, `3p`. Over a Visual selection `p` replaces it and the replaced text becomes the unnamed register; `P` leaves the register alone. The unnamed register and the yank register: `"0p` pastes the last yank after a delete has replaced the unnamed one. |
| Repeat | `.` repeats the last change: operator and motion or object, `x`, `p`, `r`, `J`, `>>`, an insert with what was typed (`cwfoo<Esc>`, `A;<Esc>`, `o`), and a Visual command over the same amount of text. A count (`3.`) replaces the original and sticks. The change is data in `LastChange`. |
| Inserts | `i a I A o O`, each with a count: `3ix<Esc>`, `2ofoo<Esc>`. The keys are typed again at Esc. |
| Search | `/` and `?` with a count (`3/foo` is the third match), `n` and `N` with a count. |
| Paging | Ctrl+D and Ctrl+U (half a window; a count is lines), Ctrl+F and Ctrl+B (a window less two lines; PageDown and PageUp too), Ctrl+E and Ctrl+Y (one line), `H M L` (top, middle, bottom of the window, `3H` the third line), `zz zt zb`. These need `WithViewport`. |
| Other | `u` and Ctrl+R, `r`, `J`. `:` for ex commands. Esc everywhere returns to Normal. |

**Text objects, in detail.** `iw` is the run of same-class characters under the cursor (white space is a
run too); `aw` adds the white space after the word, or before it when there is none after. They stay
inside their line. `i(` is what is between the nearest enclosing pair, counted by nesting of that kind
of bracket only, found from anywhere inside, on either bracket, or across lines. When a block is opened
at the end of one line and closed at the start of another (`IN (` ... `)`, `{` ... `}`) the inner object
is the lines between, linewise, so `di(` leaves `IN (` and `)` on lines of their own and `ci(` leaves an
empty line to type in, as Vim's does. `i"` follows Vim: on a quote, its position in the line says whether it
opens or closes a string; elsewhere the quote before the cursor opens, or the first one after it; `a"` takes
trailing white space (leading, when there is none) and `2i"` the quotes without it. A backslash escapes a
quote. `ip` is the run of blank or non-blank lines, `ap` adds the blank lines after (before, when none).

**Scrolling and the viewport.** `VimState` is where the scroll position lives, so there is one copy to
keep right. It holds `ScrollRow` (the first line shown) and `ViewportHeight`, and after every key moves
the window the least that keeps the cursor on screen. What the app feeds it is the height of the editor:
give the `TextArea` a `FocusKey`, call `vim.WithViewport(r.Region.Height)` for each `RegionChangedMsg`
with that key, and draw `new TextArea(vim.DisplayText, vim.ScrollRow)`. Do not keep a second scroll row
or run `TextArea.ComputeScrollRow` on top. Until a height arrives, `ScrollRow` stays where you set it and
paging, `H M L` and `zz` do nothing. Paging follows Vim: Ctrl+D scrolls the window and moves the cursor
the same number of lines, and stops moving the window when the last line is at the bottom while the
cursor goes on; Ctrl+F puts the old second-to-last line at the top; the page keys put the cursor on the
first non-blank character. A count on Ctrl+D or Ctrl+U is the number of lines for that one press (Vim
keeps it as the new default), and `zt`, `zz`, `zb` ignore counts.

**What is out**, deliberately and for now: named registers, macros, ranges and regular expressions in
`:` and `/`, marks, Visual block, `~`, and operators with a search (`d/foo`; `dn` works). Unmapped keys
are swallowed, as Vim does. Where Vim does more, this does less: `%` and the bracket objects do not look
at strings or comments, so a `)` inside a quoted string counts; `iw` and `aw` do not cross lines; a
Visual `iw` or `ip` grows forward only; `.` does not repeat text that arrived through `vim.Paste`; a
Visual command repeats over the same number of lines and characters, not the same words; `.` after a
failed command (nothing to take) repeats the last one that worked.

**Insert-mode options.** `AutoIndent` (default off) gives a new line from Enter, `o` or `O` the leading
white space of the line it came from, and takes the indent away again when you leave the line empty.
`ExpandTab` (default on) makes Tab type one `IndentUnit`; off, it types a tab character.

**Cursor.** In Normal and Visual mode the cursor sits *on* a character and never past the end of a
line, except on an empty one; `a` and `A` step past it for typing, and Esc steps back. Up and down
remember the column across short lines in display columns, so a wide character does not skew them.
All of it steps by grapheme cluster with the same rule as `TextAreaState`, so an emoji is one `l` and
one `x`. `CursorShape` is the hint for the terminal cursor: `Block` in Normal and Visual, `Bar` in
Insert, `Default` while a line is being typed. `TextArea.CursorShape` sends it. `DisplayText` is the text with
one end of the Visual selection set for drawing and `HighlightEnd` is the other; hand both to the
`TextArea` (`SelectionEnd = vim.HighlightEnd`). The highlight covers the character under the cursor as
well as the one at the anchor, whichever comes first (and in Visual line, whole lines), so it does not
depend on the terminal's block cursor to fill its last cell, and the cursor the `TextArea` draws is
always the real one. `TextArea.SelectionEnd` is a general property: null (the default) draws the
selection from `SelectionAnchor` to the cursor as before.

**Undo.** `u` and Ctrl+R are `TextAreaState.Undo()` and `Redo()`, and every Normal-mode command is
one step however many edits it makes: a `J` over four lines, a `>G`, a `3p`. So is each stay in
Insert mode, from the key that opened it to Esc: `cwfoo<Esc>` undoes the deletion and the typing
together. Ctrl+Z and Ctrl+Y do nothing in Insert mode, so a session cannot be cut in half. The
grouping is two methods on `TextAreaState` that any reducer built on it can use:

```csharp
var begun = text.BeginUndoGroup();      // ends any typing run, so it cannot join an earlier step
var edited = begun.Insert("a").Insert("b").JoinWithPrevious();
var grouped = edited.EndUndoGroup(begun);   // one step: Undo() restores what `begun` had
```

A group that makes more edits than `MaxUndo` keeps only itself, since the oldest steps were dropped
as it went.

**Search** is literal and wraps. A pattern with no capital letter ignores case, one with a capital
matches exactly (Vim's smartcase). A search that wraps, or finds nothing, says so in `Message`,
which the next key clears.

**Indent** is `IndentUnit`, four spaces by default (a range of lines is indented, or joined with `J`, as one
`TextAreaState.ReplaceLines` edit, so the cost does not grow with the length of the document); set it to `"\t"` for tabs. `>` leaves empty
lines alone and `<` removes one unit, a tab, or as many leading spaces as it can up to one unit.

## ListState

`ListState` is the one that earns its keep, because selection and scrolling have to agree.
It holds `Count`, `SelectedIndex`, `ScrollOffset` and `ViewportHeight`, and keeps the
selection visible whenever any of them change:

```csharp
sealed record Model(ListState Rows, string[] Items) : IModel
{
    public Step Update(IMsg msg) => msg switch
    {
        // The viewport is a layout result: the framework reports it for keyed widgets.
        RegionChangedMsg { FocusKey: "rows" } r => (this with { Rows = Rows.WithViewport(r.Region.Height) }, null),
        KeyMsg k => (this with { Rows = Rows.HandleKey(k) }, null),
        _        => (this, null),
    };

    public IWidget View() =>
        new List(Items, Rows) { FocusKey = "rows" };
}
```

`MoveUp`, `MoveDown` and `MoveTo` move the selection; `WithCount` tells it the list changed
length; `WithViewport` tells it how many rows are on screen. `ViewportHeight` is a layout
result rather than something you decide, which is why it arrives in a message: after each
frame the framework sends a `RegionChangedMsg` for every focusable widget with a
`FocusKey` that appeared, moved or resized — so the height follows the layout around the
list, not just the terminal, and nothing has to subtract the chrome by hand.

Keep `Count` in step with the collection you are actually rendering. `WithCount` clamps the
selection for you when the list shrinks.

`SelectedIndex = -1` (any negative value is read as -1) is no row: a list shown before anything is
chosen. It survives `WithCount` and `WithViewport` and leaves the scroll alone; the first move
marks a row, starting just above the first, so Down lands on row 0, and a move past the top stops on
row 0 rather than going back to none. `HasSelection` is the guard before indexing your items with
`SelectedIndex`, and `IsEmpty` still says whether there is anything to select.

## TableState

`TableState` is `ListState` with a second axis. It adds `SelectedColumn`, `ColumnOffset` (the
index of the first visible column), `ViewportWidth` and `ColumnWidths`, and keeps the selected
cell visible in both directions:

```csharp
sealed record Model(TableState Grid, TableColumn[] Columns, string[][] Rows) : IModel
{
    public Step Update(IMsg msg) => msg switch
    {
        // The header row is part of the region, so the rows on screen are one fewer.
        RegionChangedMsg { FocusKey: "grid" } r => (this with { Grid = Grid.WithViewport(r.Region.Height - 1, r.Region.Width) }, null),
        KeyMsg k                                 => (this with { Grid = Grid.HandleKey(k) }, null),
        _                                        => (this, null),
    };

    public IWidget View() => new Table(Columns, Rows, Grid) { FocusKey = "grid" };
}
```

The `FocusKey` is what makes the framework send the table's `RegionChangedMsg`, so the
viewport comes from layout rather than from the window size less whatever chrome surrounds the
grid. Without a key the table is not a focus target and behaves as before.

Up, Down, PageUp and PageDown move the row; Left and Right move the column; Home and End
jump to the first and last column, Ctrl+Home and Ctrl+End to the first and last row. Tab is
not handled, because it moves focus. `SelectedCell` is the `(Row, Column)` to read from your
own data, for instance to copy a value with `Cmd.SetClipboard`.

How many columns fit depends on their widths, so `WithColumnWidths(widths, gap)` takes the
on-screen width of each column (padding included, the unit of `TableColumn.Width`) and
`gap: 1` when the table draws a `Separator`. Without widths the state cannot tell how far to
scroll right, and `Table` slides the offset at render time with the same rule to keep the
selected column in view.

Columns can be sized to content with `TableColumn.Auto(header, maxWidth)`: the widest of the
header and the rows in view, capped. Only the visible rows are measured, so a column can
change width as rows scroll past. For a width that never moves, measure once in `Update` and
set `Width`.

## TreeState

`TreeState` is `ListState` for rows that nest. It holds ids, never nodes: `Expanded` (the open
ids), `SelectedId`, `ScrollOffset` and `ViewportHeight`. The model keeps the tree, and every
operation that has to know its shape takes the roots:

```csharp
sealed record Model(IReadOnlyList<TreeNode> Roots, TreeState Nav) : IModel
{
    public Step Update(IMsg msg) => msg switch
    {
        RegionChangedMsg { FocusKey: "explorer" } r => (this with { Nav = Nav.WithViewport(r.Region.Height, Roots) }, null),
        KeyMsg k => Nav.HandleKey(k, Roots) is var (nav, load)
            ? (this with { Nav = nav }, load is null ? null : FetchChildren(load))
            : (this, null),
        ChildrenMsg m => Reload(TreeNode.WithChildren(Roots, m.Id, m.Children), m.Id),
        _ => (this, null),
    };

    private Step Reload(IReadOnlyList<TreeNode> roots, string loaded) =>
        (this with { Roots = roots, Nav = Nav.Loaded(loaded, roots) }, null);

    public IWidget View() => new Tree(Roots, Nav) { FocusKey = "explorer" };
}
```

`HandleKey` follows the Windows Explorer and VS Code trees:

| Key | Does |
|---|---|
| Up, Down | One visible row. |
| PageUp, PageDown | One viewport; nothing until the viewport is known. |
| Home, End | First, last visible row. |
| Right | Opens a closed node; on an open one, moves to its first child; on a leaf, nothing. |
| Left | Closes an open node; otherwise moves to the parent. |
| Enter, Space | Opens a closed node, closes an open one; nothing on a leaf. |

Keys with Ctrl or Alt, and Tab, are left alone. Enter also toggles, so a model that wants Enter
to open a table looks at the key before or after calling `HandleKey`.

**Lazy loading.** `HandleKey` returns a `TreeResult(State, LoadRequested)`. When the node that
just opened has `HasChildren = true` and `Children = null`, `LoadRequested` is its id and the
state already lists it in `Loading`, which draws a "loading…" row under it; opening it again
meanwhile asks for nothing more. Fetch with a `Cmd`, and when it answers call
`TreeNode.WithChildren(roots, id, children)` (it rebuilds only the path to the node and shares
the rest) and `state.Loaded(id, newRoots)`. If the fetch fails, `state.Collapse(id, roots)`
takes the node back to closed and forgets that it was waiting, so opening it asks again.

**Replacing the tree.** The selection and the open nodes are ids, so a reload keeps them for as
long as the ids exist. If the selected id has gone, the selection lands on the row that took its
place (the last row when the tree is now shorter, none when it is empty). Every operation given
the roots resolves against them, and `WithRoots(roots)` does it explicitly.

**Cost.** `Rows(roots)` flattens the open part of the tree, entering no closed node, into a
`TreeRows` the state keeps: moving the selection, scrolling and drawing share it, opening or
closing a node or handing in new roots builds it again. A frame of ten thousand open rows draws
thirty and allocates nothing (`TreeAllocationTests`); the same state can be drawn by a `Tree` and
queried by the model. `Select(id, roots)` picks a visible node; `Reveal(id, roots)` opens its
ancestors first.

## FocusState

Which widget has focus belongs to the model too, and `FocusState` keeps it: the focused
key, and the order Tab visits keys in. The order comes from the view. After each frame
whose keys changed, the framework sends `FocusOrderMsg` with every `FocusKey` in the order
the widgets appear, so the order a model tabs through cannot drift from what it draws:

```csharp
sealed record Form(FocusState Focus, TextInputState Name, TextInputState Email) : IModel
{
    public Step Update(IMsg msg) => msg switch
    {
        // Tab, Shift+Tab, a click on a keyed widget, and the order itself.
        _ when Focus.Handles(msg)               => (this with { Focus = Focus.Handle(msg) }, null),
        KeyMsg k when Focus.IsFocused("name")  => (this with { Name = Name.HandleKey(k) }, null),
        KeyMsg k when Focus.IsFocused("email") => (this with { Email = Email.HandleKey(k) }, null),
        _ => (this, null),
    };

    public IWidget View() => new Container(Axis.Vertical,
    [
        Focus.Bind(new TextInput(Name),  "name"),
        Focus.Bind(new TextInput(Email), "email"),
    ]);
}
```

`Focus.Bind(widget, key)` sets the widget's `FocusKey` to `key` and its `HasFocus` from the
state, through `IFocusable.WithFocus`, so the view names each key once. A custom focusable
widget implements `WithFocus` as `this with { FocusKey = key, HasFocus = hasFocus }`.

Start it with `new FocusState()` to focus the first key the first frame draws, or
`new FocusState("email")` to pick one. Until the first `FocusOrderMsg` the order is empty
and Tab does nothing. When the focused widget leaves the view, focus moves to the key now
in its place; a key the view has never drawn stays focused, since the next frame may draw
it. Ctrl+Tab and Alt+Tab are not handled, so a model can bind them to something else.
