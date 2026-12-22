# State reducers

Editing and selection are the two places a terminal UI usually grows hidden state: a text
box that owns its cursor, a list that owns its scroll position. ConsoleForge puts both in
your model instead, as plain values.

Four reducers live in `ConsoleForge.Core`:

| Reducer | Owns |
|---|---|
| <xref:ConsoleForge.Core.TextInputState> | One line of text and a cursor. |
| <xref:ConsoleForge.Core.TextAreaState> | Many lines, a cursor row and column. |
| <xref:ConsoleForge.Core.ListState> | A count, a selected index, a scroll offset, a viewport. |
| <xref:ConsoleForge.Core.TableState> | `ListState` for rows, plus a selected column, a first visible column and the column widths. |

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
