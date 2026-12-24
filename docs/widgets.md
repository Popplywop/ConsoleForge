# Widgets

You create widgets in `View()`. They are drawn once and thrown away, so they never hold state. All of them are in `ConsoleForge.Widgets`.

## All 21

**Text and input**

| Widget | For |
|---|---|
| [`TextBlock`](#textblock) | Text, plain or styled, wrapped to fit |
| [`TextInput`](text-editing.md#one-line-textinput) | One line of editable text, or a password |
| [`TextArea`](text-editing.md#many-lines-textarea) | A multi-line editor |
| [`Checkbox`](#button-and-checkbox) | `[✓] Label` |
| [`Button`](#button-and-checkbox) | `[ Label ]` that sends a message |

**Data**

| Widget | For |
|---|---|
| [`List`](#list) | Rows with one selected |
| [`Table`](#table) | Columns, with a selected row or cell |
| [`Tree`](#tree) | Nodes that open and close |
| [`Tabs`](#tabs) | A tab bar over a body |
| [`HorizontalShelf`](images.md#a-shelf-of-covers) | A paged strip of cards |

**Structure**

| Widget | For |
|---|---|
| [`Container`](layout.md) | Children in a row or column |
| [`BorderBox`](#borderbox) | A frame with text in its edges |
| [`ZStack`](overlays.md) | Layers, back to front |
| [`Modal`](overlays.md#modal) | A dialog in the middle |
| [`Center`](overlays.md#center) | One child in the middle |
| [`Popup`](overlays.md#popup) | A box hanging off something |

**Status and help**

| Widget | For |
|---|---|
| [`ProgressBar`](#progressbar-and-spinner) | How much is done |
| [`Spinner`](#progressbar-and-spinner) | Work of unknown length |
| [`HelpBar`](keyboard.md#a-help-bar-for-free) | The keys that work right now |
| [`CommandPalette`](keyboard.md#a-command-palette) | A searchable list of commands |
| [`ImageWidget`](images.md) | A picture |

## Focus

`TextInput`, `TextArea`, `List`, `Table`, `Tree`, `Checkbox`, `Button` and `Tabs` can have focus. Your model says which one does, through a `FocusState`:

```csharp
Focus.Bind(new TextInput(Name), "name")
```

That sets the widget's `FocusKey` and `HasFocus` together. See [FocusState](state-reducers.md#focusstate).

> [!TIP]
> A `FocusKey` does one more thing: after layout, the framework sends your model a `RegionChangedMsg` with the widget's position and size. That is how a list learns how many rows it shows.

## TextBlock

```csharp
new TextBlock("Ready.", style: Style.Default.Faint(true))
new TextBlock(explanation) { WordWrap = true }   // break at spaces, not mid-word
new TextBlock(path) { Wrap = false }             // one row, cut with …
```

To style part of the text, pass a `StyledText`:

```csharp
new TextBlock(StyledText.Of("Saved ", new StyledSpan("3", Style.Default.Bold()), " files"))
```

## List

Keep a [`ListState`](state-reducers.md#liststate) in your model and the items beside it:

```csharp
new List(Items, Rows) { FocusKey = "rows" }
```

- Only visible rows are drawn, so 1,000 items cost what 20 do.
- `SelectedIndex = -1` selects nothing.
- `StyledItems` takes a `StyledText` per row.

> [!NOTE]
> `List` clashes with `System.Collections.Generic.List<T>`. In a file that uses both, add `using List = ConsoleForge.Widgets.List;`.

**Clicks.** Widgets don't handle the mouse. `ListState` does, given the region from `RegionChangedMsg`:

```csharp
RegionChangedMsg { FocusKey: "items" } r => this with { ItemsRegion = r.Region, Rows = Rows.WithViewport(r.Region.Height) },
MouseMsg m when Rows.RowAt(m, ItemsRegion) is int i => Accept(i),
MouseMsg m => this with { Rows = Rows.HandleMouse(m, ItemsRegion) },
```

`Table` and `Tree` have no such helper yet.

## Table

```csharp
new Table(
    [new TableColumn("Name", 30), TableColumn.Auto("Size"), new TableColumn("Modified")],
    Rows, Grid) { FocusKey = "grid", Separator = '│' }
```

| Column | Width |
|---|---|
| `new TableColumn("Name", 30)` | Exactly 30 |
| `new TableColumn("Name")` | A share of what is left |
| `TableColumn.Auto("Name", maxWidth: 30)` | The widest of the header and the rows in view, up to 30 |

`Grid` is a [`TableState`](state-reducers.md#tablestate). It moves a cell cursor and scrolls sideways; `‹` and `›` in the header show there is more.

## Tree

```csharp
new Tree(Roots, Nav) { FocusKey = "explorer" }
```

A `TreeNode` has an `Id`, a `Label`, and optionally an `Icon`, a `Detail` at the right edge and `Children`:

```
▾ ◉ Shop
├─▾ Tables                2
│ ├─▸ ▤ Orders       12,000
│ └─▸ ▤ Customers       840
└─▸ Views
```

- When space is short, the label is cut before the detail.
- `Guides = false` replaces the lines with plain indents.
- Children can [load when a node opens](state-reducers.md#loading-children-on-demand).

## Tabs

```csharp
new Tabs { Labels = ["Results", "Messages"], ActiveIndex = Active, Body = page }
```

Left and Right move between tabs; 1 to 9 jump. Widgets in the body are laid out and focused as anywhere else.

## Button and Checkbox

A `Button` has no state. Check the press in `Update`:

```csharp
KeyMsg k when Focus.IsFocused("submit") && Button.Presses(k) => Submit(),

// in View:
Focus.Bind(new Button("Submit", new SubmitMsg()), "submit")
```

`Presses` is true for Enter and Space. A `Checkbox` takes a `Label` and `IsChecked`; `CheckedChar` and `UncheckedChar` change the marks.

## BorderBox

Text can go in all four corners of the frame:

```csharp
new BorderBox("Results", body)
{
    TitleRight  = "50 rows",
    FooterRight = "Ln 3, Col 5",
    TitleStyle  = Style.Default.Bold(),
    TitlePadding = 1,                       // a space either side
}
```

```
╭ Results ──────────────── 50 rows ╮
│                                  │
╰──────────────────── Ln 3, Col 5 ─╯
```

- The frame comes from `Style.Border`: `Normal`, `Rounded`, `Thick`, `Double`, `ASCII` or `Hidden`.
- When an edge is too short, the left text wins and the right one is cut.
- `StyledTitle`, `StyledFooter` and their `Right` versions take a `StyledText`.

## ProgressBar and Spinner

```csharp
new ProgressBar(42)                       // out of 100, with a percentage
new Spinner(Frame, label: "Loading")
```

A spinner doesn't move by itself. This subscription drives it, and stops when the work does:

```csharp
public IReadOnlyList<(string Key, ISub Sub)> Subscriptions() => Spinner.Ticks("spin", Items.IsLoading);

// in Update:
SpinnerTickMsg { Key: "spin" } => this with { Frame = Frame + 1 },
```

For a bar that glides to its value, see [Animation](commands-and-subscriptions.md#animation).

## Your own

Implement `IWidget`: a size, a style and a `Render` that draws into the region it is given.

- **`IMeasurable`** lets it [size to its content](layout.md#auto-sizing-to-content).
- **`IFocusable`** lets it take keys. It needs `Update(KeyMsg)` and `WithFocus(key, hasFocus)`.
- `Render` must only draw. It may be skipped when nothing changed.
