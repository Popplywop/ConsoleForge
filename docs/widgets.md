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

`TextInput` and `TextArea` render editing state. They hold `Value`/`Lines`, a cursor, and
nothing else — the cursor arithmetic belongs to the reducers in
[State reducers](state-reducers.md), which the widgets delegate to so the two cannot drift:

```csharp
new TextInput(Filter)
```

`TextArea.StyledLines` draws syntax highlighting the same way: one `StyledText` per line, which
the model computes in `Update` when the text changes (tokenizing the whole text, so multi-line
constructs work) and `StyledText.Lines(text, spans)` builds from absolute-offset spans. A line
whose styled text differs from `Lines[i]` is drawn plain. The selection is still reversed over
the colours.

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

The focused table draws its selected row over the theme's `FocusedStyle`, as `List` does.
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
keeps its width while the label gives way. Guides (`│ ├─ └─`) join a node to its parent. The
selected row is reversed, over the theme's `FocusedStyle` while the tree has focus. The tree does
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
