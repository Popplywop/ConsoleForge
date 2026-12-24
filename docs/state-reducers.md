# State reducers

Cursors, selections and scroll offsets belong in your model. Reducers are ready-made records that know the rules, so you don't write them.

They all work the same way. Keep one in the model, give it keys, draw it:

<!-- doccheck: snippet -->
```csharp
sealed record Search(TextInputState Query) : Model
{
    public override Step Update(IMsg msg) => msg is KeyMsg k
        ? this with { Query = Query.HandleKey(k) }
        : this;

    public override IWidget View() => new TextInput(Query);
}
```

| Reducer | Holds | Draw with |
|---|---|---|
| [`TextInputState`](text-editing.md#one-line-textinput) | One line, cursor, selection, undo | `TextInput` |
| [`TextAreaState`](text-editing.md#many-lines-textarea) | Many lines, the same | `TextArea` |
| [`VimState`](vim.md) | A `TextAreaState` with Vim modes | `TextArea` |
| [`ListState`](#liststate) | Selected row and scroll | `List` |
| [`TableState`](#tablestate) | Selected cell and scroll both ways | `Table` |
| [`TreeState`](#treestate) | Open nodes, selection, scroll | `Tree` |
| [`FocusState`](#focusstate) | Which widget has focus | Any |
| [`CommandPaletteState`](keyboard.md#a-command-palette) | A query and its matches | `CommandPalette` |

> [!TIP]
> `HandleKey` returns the same instance when a key changes nothing, so `ReferenceEquals` tells you whether there is more to do.

## How big is the widget?

Paging and scrolling need to know how many rows are on screen. Give the widget a `FocusKey`, and the framework tells your model after each layout change:

```csharp
RegionChangedMsg { FocusKey: "rows" } r => this with { Rows = Rows.WithViewport(r.Region.Height) },
```

Never work this out from the terminal size. The message is right even when the layout around the widget changes.

## ListState

Holds the **number** of items, not the items. Your model keeps those.

<!-- doccheck: snippet -->
```csharp
sealed record Picker(string[] Items, ListState Rows) : Model
{
    public override Step Update(IMsg msg) => msg switch
    {
        RegionChangedMsg { FocusKey: "rows" } r => this with { Rows = Rows.WithViewport(r.Region.Height) },
        KeyMsg k => this with { Rows = Rows.HandleKey(k) },
        _ => this,
    };

    public override IWidget View() => new ConsoleForge.Widgets.List(Items, Rows) { FocusKey = "rows" };
}
```

- **Keys:** Up, Down, Home, End, PageUp, PageDown. The selection always stays in view.
- **When the items change,** call `WithCount(n)`. It keeps the selection in range.
- **Nothing selected** is `SelectedIndex = -1`. Check `HasSelection` before using it as an index.

## TableState

`ListState` with columns. `SelectedCell` gives you the `(Row, Column)`.

<!-- doccheck: snippet -->
```csharp
sealed record Grid(TableColumn[] Columns, string[][] Rows, TableState Cells) : Model
{
    public override Step Update(IMsg msg) => msg switch
    {
        // One row less: the header is part of the region.
        RegionChangedMsg { FocusKey: "grid" } r =>
            this with { Cells = Cells.WithViewport(r.Region.Height - 1, r.Region.Width) },
        KeyMsg k => this with { Cells = Cells.HandleKey(k) },
        _ => this,
    };

    public override IWidget View() => new Table(Columns, Rows, Cells) { FocusKey = "grid" };
}
```

- **Keys:** arrows move the cell. Home and End go to the first and last column; with Ctrl, the first and last row.
- **Column widths:** tell the state with `WithColumnWidths(widths, gap)`, so it scrolls sideways exactly. Use `gap: 1` with a `Separator`. Without them the table still keeps the cell in view.

## TreeState

Holds the ids of open nodes and the selected one. The nodes stay in your model.

| Key | Does |
|---|---|
| Up, Down, PageUp, PageDown, Home, End | Move |
| Right | Open; on an open node, go to its first child |
| Left | Close; on a closed node, go to its parent |
| Enter, Space | Open or close |

### Loading children on demand

Mark a node with `HasChildren = true` and leave `Children` null. When it opens, you get its id back:

```csharp
KeyMsg k => Nav.HandleKey(k, Roots) is var (nav, load)
    ? (this with { Nav = nav }, load is null ? null : FetchChildren(load))
    : (this, null),

ChildrenMsg m => WithRoots(TreeNode.WithChildren(Roots, m.Id, m.Children), m.Id),

// …
Step WithRoots(IReadOnlyList<TreeNode> roots, string loaded) =>
    (this with { Roots = roots, Nav = Nav.Loaded(loaded, roots) }, null);
```

A "loading…" row shows until `Loaded` is called. If the fetch fails, call `Collapse(id, roots)`; opening the node again retries.

### Reloading

Selection and open nodes are ids, so they survive new data. If the selected node is gone, the row that took its place is selected. `Reveal(id, roots)` opens the way to a node.

## FocusState

Knows which widget has focus and moves it with Tab, Shift+Tab and clicks:

<!-- doccheck: snippet -->
```csharp
sealed record Form(FocusState Focus, TextInputState Name, TextInputState Email) : Model
{
    public override Step Update(IMsg msg) => msg switch
    {
        _ when Focus.Handles(msg)              => this with { Focus = Focus.Handle(msg) },
        KeyMsg k when Focus.IsFocused("name")  => this with { Name = Name.HandleKey(k) },
        KeyMsg k when Focus.IsFocused("email") => this with { Email = Email.HandleKey(k) },
        _ => this,
    };

    public override IWidget View() => new Container(Axis.Vertical,
    [
        Focus.Bind(new TextInput(Name),  "name"),
        Focus.Bind(new TextInput(Email), "email"),
    ]);
}
```

- **The Tab order is the order on screen.** There is no list to maintain.
- `new FocusState()` starts on the first widget; `new FocusState("email")` starts on that one.
- If the focused widget goes away, focus moves to the one now in its place.
