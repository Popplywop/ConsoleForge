# Text editing

## One line: TextInput

Keep a `TextInputState` and draw it:

```csharp
KeyMsg k => this with { Filter = Filter.HandleKey(k) },

// in View:
new TextInput(Filter)
```

| Keys | Do |
|---|---|
| Left, Right, Home, End | Move |
| Ctrl+Left, Ctrl+Right | Move by word |
| Shift with any of those | Select |
| Backspace, Delete, Ctrl+W | Delete a character, or the word before |
| Ctrl+U, Ctrl+K | Delete to the start, or the end |
| Ctrl+Z, Ctrl+Y | Undo, redo |

An emoji or accented letter always counts as one character. `Cursor` is a position in the string, not a screen column.

### Passwords

```csharp
new TextInput(Password, "password") { MaskChar = '*' }
```

Don't bind Ctrl+C on a masked field: `Copy()` copies the real text.

## Many lines: TextArea

`TextAreaState` has the same keys, plus Up, Down and Enter:

```csharp
new TextArea(Body, ScrollRow) { FocusKey = "editor", LineNumbers = true }
```

`Body.Text()` gives you the whole text, and `Body.Text("\r\n")` gives it with Windows line ends. `TextArea.ComputeScrollRow` keeps the cursor in view.

### Tab

`HandleKey` leaves Tab alone, since it often moves focus. For an editor that indents with spaces:

```csharp
KeyMsg { Key: ConsoleKey.Tab }       => this with { Body = Body.InsertTab(4) },
KeyMsg { Key: ConsoleKey.Backspace } => this with { Body = Body.Backspace(4) },
```

`InsertTab` fills to the next tab stop. `Backspace` over spaces goes back to the previous one.

## Copy, cut and paste

Which keys copy is your choice, so these are methods:

```csharp
KeyMsg { Ctrl: true, Key: ConsoleKey.C } => Apply(Body.Copy()),
KeyMsg { Ctrl: true, Key: ConsoleKey.X } => Apply(Body.Cut()),
PasteMsg p                               => this with { Body = Body.Insert(p.Text) },

// Copy and Cut return the next state and a clipboard command.
Step Apply((TextAreaState State, ICmd? Cmd) r) => (this with { Body = r.State }, r.Cmd);
```

`PasteMsg` needs [`enableBracketedPaste`](keyboard.md#paste).

## Undo

It is built in. Ctrl+Z and Ctrl+Y work through `HandleKey`; for a menu there are `Undo()`, `Redo()`, `CanUndo` and `CanRedo`.

- **One step** is a run of typing, or of deletes. Moving the cursor, Enter, a paste or a cut starts a new one.
- **History is kept in the state**, up to `MaxUndo` steps (100 by default).
- **Replacing the text** with `with` or `Clear()` starts a new history. For a clear the user can undo, use `SelectAll().DeleteSelection()`.
- **Several edits as one step:** wrap them in `BeginUndoGroup()` and `EndUndoGroup(begun)`.
- **Changing many lines:** use `ReplaceLines`, which is one edit and one step.

## Syntax colours

The widget draws colours; your model decides them. Tokenize when the text changes and keep the result:

```csharp
string text = Body.Text();
var spans = new List<(int Start, int Length, Style Style)> { (0, 6, keyword) };   // from your tokenizer

new TextArea(Body, ScrollRow) { StyledLines = StyledText.Lines(text, spans) }
```

A line whose colours are for older text is drawn plain, so colouring can safely lag behind typing.

## Search matches and marks

```csharp
new TextArea(Body, ScrollRow)
{
    HighlightCursorLine = true,
    Highlights = Matches,             // TextHighlight(Row, StartCol, EndCol)
    CurrentHighlight = Current,       // index into Matches, or -1
    Marks = [TextMark.Line(5, paused)], // any range in a style of your own
}
```

- Both lists must be in order, with no overlaps within a list.
- On top of each other, the selection wins, then matches, then marks, then the cursor line.

## The gutter

```csharp
new TextArea(Body, ScrollRow)
{
    LineNumbers = true,
    GutterMarkers = new Dictionary<int, StyledText> { [3] = StyledText.Of("●") },
}
```

Markers are keyed by line, starting at 0. The gutter takes `GutterWidth` columns on the left; subtract that from a click's column.

## Cursor shape

```csharp
new TextInput(Filter) { CursorShape = CursorShape.Bar, CursorBlink = true }
```

The terminal's own cursor comes back when the app ends.

## Autocomplete

Draw the list in a [`Popup`](overlays.md#popup) anchored to the word. Vim keys are [one step away](vim.md).
