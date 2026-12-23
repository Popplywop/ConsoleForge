# Widgets

A widget is a value describing one frame. You construct it in `View()`, the renderer draws
it, and it is discarded. It has no fields you mutate and no lifecycle you hook — everything
that persists lives in your model.

All sixteen ship in `ConsoleForge.Widgets`, except the state reducers, which live in
`ConsoleForge.Core`.

## The catalogue

| Widget | For | Sizes to content |
|---|---|:---:|
| `TextBlock` | A run of text, wrapped to its region. | yes |
| `TextInput` | One line of editable text. | |
| `TextArea` | Multiple lines of editable text. | |
| `List` | A vertical list of strings with a selection. | |
| `Table` | Columns and rows with a selected row, or cell. | |
| `Tree` | Nodes that open and close, with lazy children. | |
| `Checkbox` | A labelled on/off box. | |
| `Button` | `[ Label ]` that sends a message when pressed. | yes |
| `Tabs` | A row of labels with one active. | |
| `ProgressBar` | A proportion of a whole. | |
| `Spinner` | Work is happening, length unknown. | yes |
| `HelpBar` | The keys that do something right now. | yes |
| `CommandPalette` | A query and the matching key bindings, from a `CommandPaletteState`. | yes |
| `BorderBox` | A frame around one child, with text in its top and bottom edges. | yes |
| `Container` | Children stacked along an axis. | yes |
| `ZStack` | Children stacked front to back. | yes |
| `Modal` | A centred dialog, over an optional dimmed or blanked backdrop. | |
| `Center` | One child centred at a size you give or the one it asks for. | |
| `Popup` | One child drawn over the screen at an anchor cell: completions, dropdowns, tooltips. | |
| `ImageWidget` | A PNG, drawn inline where the terminal allows. | |
| `HorizontalShelf` | A paged strip of cover art. | yes |

"Sizes to content" means the widget implements <xref:ConsoleForge.Layout.IMeasurable>, so
`SizeConstraint.Auto` asks it how much room it wants. A widget that does not implement it
treats `Auto` as `Flex(1)`. See [Layout](layout.md).

## Focus

`TextInput`, `TextArea`, `List`, `Checkbox`, `Button` and `Tabs` implement `IFocusable`. They carry a
`HasFocus` flag, which draws them focused, and a `FocusKey`, which a click reports back as
`FocusRequestedMsg`. Which key has focus is model state: keep a `FocusState` and build each
widget through it, `Focus.Bind(new TextInput(Name), "name")`, which sets both. See
[State reducers](state-reducers.md).

A custom focusable widget implements `Update(KeyMsg)` and
`WithFocus(string key, bool hasFocus)`; for a record the second is
`this with { FocusKey = key, HasFocus = hasFocus }`.

## Text

`TextBlock` takes its text positionally, and wraps to whatever region layout gives it:

```csharp
new TextBlock("Ready.", style: Style.Default.Faint(true))
```

Wrapping breaks where the width runs out, mid-word. `WordWrap = true` breaks at spaces instead
(dropping the spaces at the break, keeping an indent on a line's first row), and still breaks a
word wider than the whole line between characters. `Measure` and `Render` share one function, so an
`Auto` block gets exactly the rows its words occupy; it works on `Styled` text too:

```csharp
new TextBlock(explanation) { WordWrap = true }
```

`TextInput` and `TextArea` render editing state. They hold `Value`/`Lines`, a cursor, and
nothing else — the cursor arithmetic belongs to the reducers in
[State reducers](state-reducers.md), which the widgets delegate to so the two cannot drift:

```csharp
new TextInput(Filter)
```

`TextArea.StyledLines` draws syntax highlighting the same way: one `StyledText` per line, which
the model computes in `Update` when the text changes (tokenizing the whole text, so multi-line
constructs work) and `StyledText.Lines(text, spans)` builds from absolute-offset spans. A line
whose styled text differs from `Lines[i]` is drawn plain. The selection, search matches and
cursor line draw over the colours as backgrounds, so each span keeps its own foreground (see
[Selection, matches and the cursor line](#selection-matches-and-the-cursor-line)).

### Selection, matches and the cursor line

Highlights are backgrounds from the theme, as in Vim, not reverse video: reversing swaps every
token's colour into the background, which looks wrong over syntax colours. A highlight sets a
background and leaves each character's own foreground alone.

| Theme member | Drawn on | Vim group |
|---|---|---|
| `SelectionStyle` | the selection of a `TextArea`, a `TextInput` and a palette's query | `Visual` |
| `SearchMatchStyle` | `TextArea.Highlights` | `Search` |
| `CurrentSearchMatchStyle` | `TextArea.Highlights[CurrentHighlight]` | `CurSearch` |
| `CursorLineStyle` | the cursor's row, with `TextArea.HighlightCursorLine` | `CursorLine` |
| `SelectedRowStyle` | the selected row of a focused `List`, `Table`, `Tree` and `CommandPalette` | `CursorLine` |
| `SelectedRowInactiveStyle` | the same, when the widget has a `FocusKey` and no focus | an inactive window |
| `SelectedCellStyle` | a `Table`'s cell cursor, a step brighter than the row | `Visual` |

In the built-in themes the row backgrounds form a ladder, each a visible step further from the
page: the cursor line, an unfocused widget's row, a focused one's, a table's cell; the selection
stands apart from a focused row, and the text keeps a 4.5:1 contrast on all of them. A test holds
every built-in theme to that, so a theme of your own can borrow its floors (`ThemeTests` in the
repository).

Search matches are plain data the model passes in; the area never searches:

```csharp
new TextArea(state) {
    Highlights = Matches,          // IReadOnlyList<TextHighlight>(Row, StartCol, EndCol), ordered
    CurrentHighlight = Current,    // index into Highlights; -1 for none
    HighlightCursorLine = true,    // opt in
}
```

`Highlights` must be ordered by row and then column and must not overlap, as a search leaves
them: the area binary-searches for the visible ones. Order of precedence, highest first: the
selection, the current match, a match, a mark (below), the cursor line, the syntax colours. A match sets a
foreground as well as a background (dark on yellow in the built-in themes), because syntax
colours are often yellow and a match that cannot be read is worse than one that loses its colour;
the selection keeps the foreground. A match shows whether or not the area has focus; the selection
and the cursor line need it.

Where the terminal cannot show a subtle background the widgets fall back so a highlight stays
visible: under 256 colours (`ColorProfile.Ansi` and `NoColor`) the selection and selected rows
are reverse video, the cursor line is underlined, and a table's cell is the row's reverse video
switched off and bold; with no colour at all a match is underlined and the current match
reversed. A theme that sets none of these members (`Theme.Default`, a theme of your own) draws
the reverse video the widgets always drew. `List.SelectedItemStyle`, `Table.SelectedRowStyle` and
`SelectedCellStyle`, `Tree.SelectedItemStyle` and `CommandPalette.SelectedStyle` default to unset;
left unset they use the theme, set they are used as given.

### Marks

`TextArea.Marks` draws ranges in a style the model chooses, as Vim's `matchaddpos` does with a
highlight group: a debugger's current statement, a diagnostic, a changed hunk. A `TextMark` is
`(Row, StartCol, EndCol, Style)`, half open like a selection; `TextMark.ToEnd` as the end (or
`TextMark.Line(row, style)` for a whole line) runs on past the text to the right edge, as the
cursor line does. A statement over several lines is a mark per line:

```csharp
new TextArea(state) {
    Marks = [
        new TextMark(4, 8, TextMark.ToEnd, stopped),   // from column 8 of line 4
        TextMark.Line(5, stopped),
        new TextMark(6, 0, 12, stopped),               // to column 12 of line 6
    ],
}
```

The contract is the one `Highlights` has: ordered by row then column, not overlapping one
another, found by binary search, and clipped to the line. Marks may overlap the matches and the
selection, which draw over them, and they draw with or without focus. The style is laid over the
text's, so a mark that sets only a background keeps the syntax colours. Under 256 colours a
background alone may not show (a subtle one quantises to the page's black), so a mark with a
background and no foreground is drawn reverse video there, as the selection is, keeping its other
attributes; a mark that sets a foreground too keeps both under 16 colours, and with no colour at all
any background becomes reverse video. `Theme.ResolveMark(style, profile)` is that rule.

### Highlights in your own rows

An app that draws its own rows gets the same styles, fallback included, from the theme: the
widgets call these methods too, so the two cannot drift. `IRenderContext` carries both arguments:

```csharp
public void Render(IRenderContext ctx)
{
    var row = ctx.Theme.ResolveSelectedRow(active: HasFocus, ctx.ColorProfile).Inherit(ctx.Theme.BaseStyle);
    // also ResolveSelection, ResolveSearchMatch, ResolveCurrentSearchMatch, ResolveCursorLine,
    // ResolveSelectedCell(active, profile)
}
```

### Password fields

`TextInput.MaskChar` draws one mask character per grapheme instead of the text. `Value` still
holds the real text and editing is unchanged. The cursor, selection and sideways scroll count
mask columns, so an emoji or a wide glyph is one `*`; an empty field still shows its
placeholder.

```csharp
new TextInput(Password, "password") { MaskChar = '*' }
```

The widget never writes to the clipboard (`Update` returns no command, and `TextInputState`
leaves Ctrl+C and Ctrl+X unbound). A model that binds them to `Copy()` and `Cut()` would put
the password on the clipboard in clear: for a masked field leave Ctrl+C unbound, and bind
Ctrl+X to `DeleteSelection()`.

### Line numbers and markers

`TextArea.LineNumbers` adds a gutter at the left with each line's number, so lines scrolled off
the top by `ScrollRow` keep their real numbers. `TextArea.GutterMarkers` is a
`IReadOnlyDictionary<int, StyledText>` from a zero-based line index to a one-column marker (a
breakpoint, an error): plain data in the model, replaced when the markers change. A non-null
map reserves the marker column even when empty, so the text does not shift as markers appear.
`GutterStyle` (faint by default) styles the numbers.

```csharp
var errors = new Dictionary<int, StyledText>
{
    [3] = StyledText.Of(new StyledSpan("●", Style.Default.Foreground(Color.Red))),
};
new TextArea(Lines) { LineNumbers = true, GutterMarkers = errors };
```

The gutter takes `GutterWidth` columns (marker column, digits of the line count, one space) off
the left of the area; the text, the sideways scroll and the cursor work in what remains. A model
that maps a mouse click to a column subtracts `GutterWidth` from the click's offset in the area.
With neither property set there is no gutter and the area draws as before.

### The cursor's shape

A widget that places the terminal's cursor can also shape it. `CursorDescriptor` takes a
`Shape` (`Block`, `Underline` or `Bar`) and `Blink`; the default, `CursorShape.Default`, is
whatever the terminal is configured to show, and `Blink` has no effect with it:

```csharp
ctx.SetCursorDescriptor(new CursorDescriptor(true, col, row) { Shape = CursorShape.Bar, Blink = true });
```

The shape is sent to the terminal (DECSCUSR) only when it differs from the last one sent,
and only while the cursor is visible. An app that never sets one sends nothing. The
terminal's own cursor is restored when the app exits, runs `Cmd.Exec`, or suspends, and the
shape is sent again with the next visible cursor.

`TextInput` and `TextArea` take `CursorShape` and `CursorBlink` for the cursor they place
while focused, for example a bar while typing:

```csharp
new TextInput(Filter) { CursorShape = CursorShape.Bar, CursorBlink = true }
```

## Selection

`List` takes its items and the selected index. It renders only the visible rows, so a
thousand items cost what twenty cost:

```csharp
new List(Items, selectedIndex: Rows.SelectedIndex, scrollOffset: Rows.ScrollOffset)
```

A `SelectedIndex` of `-1` marks no row: every row draws in the list's `Style`, Enter does nothing,
and the first Down (or Up, Home, a click) marks the first row. Since an unset `SelectedItemStyle`
means the theme's row, this is how a list shows nothing chosen yet. `Table` has always taken `-1`
the same way, and a `Tree`'s `SelectedId` takes `null`.

> [!NOTE]
> `ConsoleForge.Widgets.List` collides with `System.Collections.Generic.List<T>`, which
> `ImplicitUsings` brings in. In a file that uses both, alias it:
> `using List = ConsoleForge.Widgets.List;`

`Table` is the same idea with columns. A `TableColumn` carries a header and an optional
fixed `Width`; leave the width at `0` and the column shares what is left, or use
`TableColumn.Auto("Name", maxWidth: 30)` to size a column to the widest of its header and the
rows in view, up to the cap. Only the visible rows are measured, so it costs the same for a
hundred thousand rows as for twenty.

A table wider than its region scrolls sideways. Hold a `TableState` in the model, pass it as
`new Table(columns, rows, state)`, and feed it keys with `state.HandleKey(key)`: Left and Right
move a cell cursor drawn in `SelectedCellStyle`, the columns scroll to keep it in view, and
`‹` / `›` in the header mark the edges that hide more. `state.SelectedCell` is the
`(Row, Column)` of the cell, to copy its value. See [State reducers](state-reducers.md).

A table takes focus only when you give it a `FocusKey`, as a `List` does; without one it is
drawn and laid out exactly as before. With one it joins the Tab order, a click focuses it, and
the framework reports its region in a `RegionChangedMsg` — the header row included — so you
no longer work the grid's size out from the window and its chrome:

```csharp
RegionChangedMsg { FocusKey: "grid" } r =>
    (this with { Grid = Grid.WithViewport(r.Region.Height - 1, r.Region.Width) }, null),
// in View:
new Table(Columns, Rows, Grid) { FocusKey = "grid" }   // or Focus.Bind(new Table(...), "grid")
```

The selected row is drawn in the theme's `SelectedRowStyle` (dimmer, as `SelectedRowInactiveStyle`, when
the keyed table has no focus), and the cell cursor in `SelectedCellStyle`, as `List` does for its row.
`Table.Update(key)` delegates to `TableState.HandleKey` and returns the next table, for a
model that stores the widget; it has no viewport, so PageUp and PageDown do nothing there.

`Tree` is a `List` whose rows nest. It is built from `TreeNode`s (an `Id`, a `Label` or
`StyledLabel`, an optional `Icon` and right-aligned `Detail`, and `Children`) and a `TreeState`
that holds which ids are open, which is selected and the scroll. Both live in the model; the
widget draws the visible rows only, so ten thousand open rows cost what thirty cost. Give it a
`FocusKey` to join the Tab order and receive a `RegionChangedMsg`, and pass the region's height
to `state.WithViewport(height, roots)`:

```csharp
new Tree(Roots, Nav) { FocusKey = "explorer" }    // Guides = false indents with blanks instead
```

A row reads `▸ ▤ Orders          12 000`: the glyph (`▾` open, `▸` closed, blank for a leaf), the
icon, the label cut with `…` when it does not fit, and the detail against the right edge, which
keeps its width while the label gives way, down to `MinLabelWidth` columns (8) before the detail
is cut as well. `StyledDetail` takes a `StyledText` where `Detail` takes a string, so a cost can
be coloured: `new TreeNode("scan", "Scan") { StyledDetail = StyledText.Of(new StyledSpan("87%", warn)) }`.
Guides (`│ ├─ └─`) join a node to its parent. The
selected row is drawn in the theme's `SelectedRowStyle` (`SelectedRowInactiveStyle` when the keyed tree has
no focus), keeping the label's, guides' and detail's own colours. The tree does
not respond to the mouse.

Children can load on demand. A node with `HasChildren = true` and `Children = null` is opened by
Right, Enter or Space exactly like any other, but `HandleKey` also reports its id, and the state
shows a "loading…" row under it until you deliver the answer with `TreeNode.WithChildren` and
`state.Loaded(id, roots)`. See [State reducers](state-reducers.md#treestate).

`Tabs` takes `Labels`, an `ActiveIndex` and a `Body` drawn under the bar; a keyed widget in the body is laid out, focused and reported with `RegionChangedMsg` like any other. `Checkbox` takes a `Label` and `IsChecked`, and
lets you replace the `CheckedChar` / `UncheckedChar` glyphs.

`Button` takes a `Label` and the `Message` it sends. It has no state, so a model builds it in
`View` rather than storing it, and handles the press in `Update` with `Button.Presses`,
which is true for Enter or Space — the same keys `Button.Update` answers with
`Cmd.Msg(Message)`:

```csharp
KeyMsg k when Focus.IsFocused("submit") && Button.Presses(k) => Submit(),
// in View:
Focus.Bind(new Button("Submit", new SubmitMsg()), "submit")
```

It sizes to `[ Label ]` (`Width` is `Auto`) and is one row tall, so a row of buttons in a
horizontal `Container` takes only the width they need. A click focuses it, as for any keyed
widget.

## Progress

`ProgressBar` reads `Value` against `Maximum` and can `ShowPercent`. `Spinner` takes the
frame index — it does not animate itself, because nothing in a ConsoleForge app animates
itself. `Spinner.Ticks(key, running)` is the subscription that drives it: a
`SpinnerTickMsg` every 80 ms while `running`, and nothing once it is false, so the timer
stops with the work. The model keeps the frame:

```csharp
public IReadOnlyList<(string Key, ISub Sub)> Subscriptions() => Spinner.Ticks("spin", Items.IsLoading);

// in Update:
SpinnerTickMsg { Key: "spin" } => this with { Frame = Frame + 1 },

// in View:
new Spinner(Frame, label: "Loading")
```

See [Commands and subscriptions](commands-and-subscriptions.md) for subscriptions in general.

## Structure

`Container` stacks children along an `Axis`, and is the widget you will reach for most:

```csharp
new Container(Axis.Vertical, [
    new TextBlock("Title"),
    new TextBlock("Body"),
])
```

`BorderBox` frames a single child and draws a title into the top edge. `ZStack` layers
children front to back, the last one on top. `Modal` is the dialog case of that — a centred
`DialogWidth` × `DialogHeight` panel over an optional backdrop.

### Text in the border

A `BorderBox` can carry text in all four places an edge has room for it: `Title` and
`TitleRight` on the top edge, `Footer` and `FooterRight` on the bottom one. Each has a `Styled`
twin taking a `StyledText`, which wins when it is not empty:

```csharp
new BorderBox("Results", body)
{
    TitleRight = "50 rows",
    FooterRight = "Ln 3, Col 5",
    TitleStyle = Style.Default.Bold(),     // bold title on whatever the border looks like
    TitlePadding = 1,                      // " Results " rather than "Results"
}
```

- `TitleStyle` is laid over the border style for every piece of edge text: what it leaves unset,
  usually the colours, is the border's. Null (the default) draws the text exactly as the title
  has always been drawn. Spans of a styled title inherit from it in turn.
- `TitlePadding` is the number of blank cells on each side of each piece, drawn in the title
  style so a background makes a chip. It defaults to 0 — the text sits against the border — so
  a title that already carries its own spaces looks as before.
- Text goes between the corners with one border cell kept on either side. When the edge is
  too short the **left text wins**: it is cut to fit, and the right text gets what is left after
  it (and one border cell between them), cut or dropped when nothing useful remains. There is
  no ellipsis — the framework has none — so cut text simply ends. Wide characters are
  measured in columns and never split.
- An `Auto`-sized box is at least wide enough for both pieces on either edge, with their
  padding, so it never clips its own text.

### Dimming behind a modal

`Modal.ShowBackdrop` blanks everything in the modal's region. `Backdrop = ModalBackdrop.Dim`
is the gentler option: it keeps what the layers beneath drew and makes it faint.

```csharp
new ZStack([screen, new Modal("Confirm", body) { Backdrop = ModalBackdrop.Dim }])
```

It restyles cells already drawn, so it works under the framework's own render context and does
nothing under a custom `IRenderContext` that is not one. It does not block clicks from
reaching the layers below (only `ShowBackdrop` does); route input to the modal in your model.
When both are set, the blanking wins.

### Centring

`Center` places one body in the middle of the region it is given, using the same rule as
`Modal`'s dialog box:

```csharp
new Center(new TextBlock("Nothing here yet"), childWidth: 20, childHeight: 1)
```

Leave a size out and the body's own size is used (a fixed or `Auto` size, or the whole region
for a flex one). A size larger than the region is clamped to it, and an odd leftover puts the
extra cell on the right or bottom. Layout, focus and hit-testing see the body where it is
drawn.

### Clicking a list

No widget takes the mouse itself (`IFocusable` routes keys only), so a click reaches the model as a
`MouseMsg`, after the framework has focused the keyed widget under it. `ListState.HandleMouse`
is the reducer: a left press selects the row under it, the wheel over the list moves the
selection by three rows (the state keeps the selection in view), and anything else returns the same
instance. `RowAt` says which item a press hit, for a click that should also act on it, such as
accepting a completion. The region is the one `RegionChangedMsg` reports for the list's key:

```csharp
RegionChangedMsg { FocusKey: "items" } r => (this with { ItemsRegion = r.Region, Rows = Rows.WithViewport(r.Region.Height) }, null),
MouseMsg m when Rows.RowAt(m, ItemsRegion) is int i => (Accept(i), null),
MouseMsg m => (this with { Rows = Rows.HandleMouse(m, ItemsRegion) }, null),
```

A list inside a `Popup` works the same: the popup blocks the pointer only over its own region and
the list is found and reported inside it. `Tree` and `Table` still have no mouse reducer.

### Popups and autocomplete

`Popup` draws one body over everything beneath it, hanging off a single cell: the list of
completions under the text cursor, a dropdown under its button. Put it in the top layer of a
`ZStack` while it is open, and leave it out while it is closed.

Where it goes is a pure rule, `Popup.Place`, shared by layout, drawing and hit-testing:

- Below the anchor cell by default; above it (`Prefer = PopupSide.Above`) if you ask.
- It flips to the other side when it does not fit on the preferred one but fits on the other.
- If it fits on neither, it takes the side with more room and is cut to it. It never covers
  the anchor's row, so the text being typed stays visible.
- It shifts left as far as it takes to keep its right edge on screen, and is clamped to the
  region it is allocated (the whole terminal under a full-screen `ZStack`).
- Its size is `ChildWidth` and `ChildHeight`, else what the body asks for, limited by
  `MaxWidth` and `MaxHeight`. A `List` does not measure itself, so give a list's popup its size.
- It draws nothing, and is not laid out, when there is no room for a row, when its anchor widget
  is not in the tree, or when the anchor cell is not in view.

**The anchor** is a cell, counted from the popup's own top-left corner (the screen's, in a
`ZStack`) by `AnchorCol` and `AnchorRow`. A model that wants a popup under something it drew
does not know where that is, so name the widget instead: `AnchorKey` is its `FocusKey`, and the
offset counts from its top-left corner. The popup finds it while the layout is resolved, so it
follows the widget when it moves or resizes in the same frame, with no round trip through
`RegionChangedMsg`.

For text, name the position rather than computing a cell. `AnchorText = (row, col)` asks the
keyed widget where that line and column are drawn, through `ITextLocator`, which `TextArea`
implements. The answer accounts for the scroll row, the line-number gutter, the sideways
scroll that keeps the cursor in view and wide characters; `TextArea.CellOf(row, col, width)`
is the same function for a model that wants the cell itself. `AnchorCol` and `AnchorRow` then
become a nudge from that position.

A popup takes no focus. Keys stay with the editor, and the model, which knows the popup is
open, routes Up, Down, Enter and Escape to the list's `ListState`. A `List` with no `FocusKey`
is not in the focus order, which is what makes that work. A click on the popup reaches nothing
beneath it; a click anywhere else reaches the layers below as if the popup were not there.
A keyed `List` in the popup is clicked like any other: see "Clicking a list" below.

Anchor to the start of the word being completed, not the cursor, so the list stays put while
the word grows:

```csharp
// In the model: completions are open while Words is non-empty.
sealed record Editor(
    TextAreaState Text, int ScrollRow, IReadOnlyList<string> Words, ListState Pick, int WordStart)
{
    public IWidget View() => new ZStack([
        new TextArea(Text, ScrollRow) { FocusKey = "editor", HasFocus = true },
        Words.Count == 0 ? new TextBlock("") : new Popup(
            new BorderBox(body: new List(Words, Pick.SelectedIndex)),   // no FocusKey: not focusable
            anchorKey: "editor")
        {
            AnchorText = (Text.CursorRow, WordStart),
            AnchorCol = -2,                         // the border and the list's padding, so words line up
            ChildWidth = Words.Max(w => w.Length) + 4,
            ChildHeight = Math.Min(Words.Count, 8) + 2,
        },
    ]);

    // Up/Down move the choice, Enter takes it, Escape closes; everything else is the editor's.
    public Editor Update(KeyMsg key) => Words.Count > 0 && key.Key is ConsoleKey.UpArrow or ConsoleKey.DownArrow
        ? this with { Pick = Pick.HandleKey(key) }
        : /* edit Text, then recompute Words, Pick and WordStart from it */ this;
}
```

The Gallery's TextArea page is a working version. A popup is drawn afresh every frame, and a
keyed one also keeps any stored panel around it out of the widget cache, so keep it in the top
`ZStack` layer rather than inside a panel you reuse between frames.

`Container` also does scrolling: set `Scrollable` and drive `ScrollOffset` from your model.

## Images

`ImageWidget` draws an image through the Kitty graphics protocol where the terminal
supports it, and falls back to half-block cells with 24-bit colour everywhere else. It takes
`PngData`, `RgbaData`, or both, and you can pin the `RenderMode` rather than letting
`TerminalCapabilities` decide.

`PngData` must be PNG: the protocol's only compressed format is PNG (`f=100`), and kitty and
Ghostty draw nothing for other data declared as PNG, so the widget rejects anything without
the PNG signature. For JPEG or any other format, decode it with the image library of your
choice and pass the pixels as `RgbaData` — on a Kitty terminal they are sent zlib-compressed
(`f=32,o=z`), elsewhere drawn as half-blocks, so one value covers every terminal:

```csharp
// Pixels decoded from a JPEG — by whatever library the application already uses.
var image = new ImageWidget(new RgbaImageData(rgba, width, height), caps);
```

A PNG is smaller on the wire than compressed pixels, so where a server can return either
(Plex does for `&format=png`) it is a trade between the bytes it costs to fetch and the
bytes it costs to send to the terminal; with both set, the widget sends the PNG.

Get the capabilities once at startup, before `App.Run`, with `TerminalCapabilities.Detect()`.
It asks the terminal directly — a Kitty graphics query followed by a device attributes
request, which every terminal answers — so it finds support in terminals no environment
variable identifies, and finds none when a variable such as `KITTY_WINDOW_ID` was inherited
by an SSH session into a terminal without it. Inside tmux, on Windows, or when the terminal
does not answer, it falls back to the environment variables, which is all
`TerminalCapabilities.FromEnvironment()` consults.

On a Kitty terminal the image is uploaded the first time it is drawn, which puts the upload's
latency on the frame it is meant to appear in. Under tmux that shows: the frame's cells arrive
before the image does. Return `Cmd.Preload` from the `Update` that receives the bytes to
upload them then instead — give it a payload built from the same bytes and capabilities the
widget gets:

```csharp
var cmd = caps.SupportsKittyGraphics
    ? Cmd.Preload(KittyProtocol.CreatePayload(png, caps))
    : Cmd.None;
```

`HorizontalShelf` is a paged, virtualised strip of `ShelfItem` cards — built for poster rows
wider than the terminal.

## Styling

Every widget takes a `Style`. Styles are values and compose by chaining:

```csharp
Style.Default.Foreground(Color.FromHex("#4EC9B0")).Bold(true).Padding(1)
```

Colours you do not set fall through to the active `Theme`, so a widget that sets no
foreground follows the theme when the user switches it at runtime.

`Underline()` draws a plain line. `Underline(UnderlineStyle.Curly)` (or `Double`, `Dotted`,
`Dashed`) picks another, the squiggle an editor puts under an error. The style travels with the
underline: `UnsetUnderline` clears both, and `Inherit` copies both. Styles other than `Single` are
sent as `SGR 4:n` at `ColorProfile.Ansi256` and `TrueColor`, and as a plain underline below that.
A terminal without support for them may draw a plain underline or none, or ignore the whole
sequence, which also carries the text's colours and other attributes such as bold.

A style reads back what it draws, so a test can check a highlight without parsing escape codes:
`Fg` and `Bg` (null when unset), and `IsBold`, `IsFaint`, `IsItalic`, `IsUnderline` (with
`UnderlineKind`), `IsStrikethrough`, `IsBlink` and `IsReverse`. Each attribute reads false both
when unset and when switched off (`Bold(false)`), since the two draw alike.

### Light and dark terminals

`Color.Adaptive(light, dark)` is a colour the renderer settles when it draws, from the
terminal's background: `light` on a light one, `dark` on a dark one. Nothing reaches `Update`,
so the model never stores or handles the choice:

```csharp
var muted = Style.Default.Foreground(
    Color.Adaptive(light: Color.FromHex("#666666"), dark: Color.FromHex("#999999")));
```

It works wherever a colour does (foreground, background, border colours) and is downsampled by
`ColorProfile` after it resolves. `Theme.Adaptive` is a ready-made theme built from it: the
`Dark` palette on dark terminals, the `Light` palette on light ones, and no background of its
own. `Theme.Default` stays colourless.

`App` learns the background once, when `Run` starts: the `hasDarkBackground` argument if you
pass one, else the terminal's own answer, else (on the process console) an OSC 11 query made
before raw mode begins, with `COLORFGBG` as the fallback. It is exposed as
`App.HasDarkBackground` and never changes during a run. A terminal that does not answer, and
every terminal on host streams that states nothing, counts as **dark**. To ask earlier, or to
carry the answer to a host-stream terminal, read it from the capabilities:

```csharp
var caps = TerminalCapabilities.Detect();           // bool? HasDarkBackground: null if unknown
await App.Run(model, theme: Theme.Adaptive, hasDarkBackground: caps.HasDarkBackground);
```

A background is dark when its luminance (Rec. 709 weights, 0 to 1) is under one half.

### Hyperlinks

`Style.Link` makes text clickable in terminals that support OSC 8 (Kitty, WezTerm, iTerm2,
Ghostty, Windows Terminal, recent VTE and others). It rides in the style, so it works on any
widget and on a span of a `StyledText`:

```csharp
var link = Style.Default.Link("https://github.com/Popplywop/ConsoleForge").Underline();
new TextBlock(StyledText.Of("Docs live ", new StyledSpan("on GitHub", link), "."));
new TextBlock("log.txt", Style.Default.Link(new Uri("file:///var/log/app/log.txt")));
```

The target must be an absolute URI (a path needs `file:///`), is limited to 2083 characters, and
is stored percent-escaped. Text with a control character in it, such as an escape or a BEL,
throws `ArgumentException` instead of being sent, so a link target can never carry an escape
sequence to the terminal. `UnsetLink()` clears it and `Inherit` copies it, so a block's link
reaches every span that sets none. The renderer opens a link before a run and closes it at the
end of the row, before any cursor move and at the end of the frame, so it never reaches another
cell; a change of target alone redraws the cell. Text wrapped over several rows is a link on each.

There is no capability check: terminals that do not know OSC 8 ignore the sequence and show the
text unlinked, so it is always sent. A link is not underlined unless you underline it.
