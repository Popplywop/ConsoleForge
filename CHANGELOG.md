# Changelog

All notable changes to ConsoleForge are recorded here.

The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and
this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).
While the major version is 0, breaking changes ship in minor releases and are
marked **Breaking**.

## [Unreleased]

## [0.13.2]

### Fixed

- An app whose rows are all `Fixed` crashed with a `LayoutConstraintException` when the window got shorter: a frame could be
  drawn at the new size before the model had heard of it. A running app now cuts off what does not fit, also in a window
  that is simply too small. `LayoutEngine.Resolve` still throws, so a test can catch such a layout.
- An exception while the frame timer drew a frame ended the process without restoring the terminal, which stayed in raw mode
  on the alternate screen. It now ends the app as an exception in the event loop does, terminal restored first.

## [0.13.1]

### Fixed

- `VimState` with `AutoIndent`: Enter over a selection deleted the selection when `MaxLines` left no room for the new line.
  A refused Enter now changes nothing, as without `AutoIndent`. It also no longer removes the indent of a blank line.
- `VimState`: `o` and `O` with `AutoIndent` added a second indent to the current line when `MaxLines` left no room for a new
  one. A counted `o` or `O` that reaches the limit now stops there; it used to type the rest onto the last line.

## [0.13.0]

### Added

- ConsoleForge is marked as compatible with Native AOT and trimming (`IsAotCompatible`). CI compiles an app to native
  code on Linux and Windows and runs it (`tests/ConsoleForge.AotCheck`), and code that would not survive it is a build error.

### Fixed

- The inspector (`CONSOLEFORGE_INSPECT=1`, F12) showed `(no change)` for messages that did change the model when the app was
  compiled to native code: the model's properties had been trimmed away. `IModel` now keeps them.
- `VimState`: `p` or `P` over a selection crashed when it put whole lines and `MaxLines` left no room for the first of them.
  The paste now keeps what fits, as every other paste does, and the cursor goes to the last line.
- Text typed or pasted over a selection went in one character too early when a combining mark (or anything else that joins the
  character before it, such as an emoji's skin tone) came right after the selection. It now goes exactly where the selection
  was, in `TextInputState`, `TextAreaState` and the Vim commands that replace text (`c`, `s`, `r`, `p`, `P`). The cursor ends
  up after the new text, also when nothing was selected; it used to go back in front of it.

### Changed

- An idle app sleeps. The app used to wake up for every frame it might have drawn (30 times a second by default), even
  with nothing to draw. Now it wakes only for a frame that is due. A terminal that changes size without reporting it is
  noticed within half a second, plus at most one frame, instead of within a frame.
- Frames are drawn much faster: with the smaller `Style` below, most frames in our benchmarks take 56 to 90% less time,
  and what is sent to the terminal is the same to the byte. A cell on screen used to hold the text it sends; it is now a
  number, so filling, copying and comparing rows are plain memory operations. What the numbers stand for is kept per
  screen: a picture of thousands of new colours a frame takes a few frames' worth of them, and the memory is given back
  once the screen is quieter, usually after three frames and at most after 35.
- `Style` is 40 bytes instead of 192, which is part of that gain: a style is copied for every write, and its
  border, padding, margin, size and alignment, which few styles set, are now behind one reference. Setting one of those
  allocates an object of about 200 bytes, so a style with a border or padding is best made once and kept. A `BorderBox` made
  in every view allocates no more than before either way.
- Highlighted text, a selection, search matches and word-wrapped lines are written without cutting each run out of its line, so
  a frame that draws them allocates no string per run.
- The README is a short front page, and the docs are one page per topic, with every topic that was only in the README.
  Corrected along the way: a PNG alone draws nothing on a terminal without Kitty graphics (the half-block fallback needs
  `RgbaData`), and the widget and focus lists were out of date. `scripts/check-doc-samples.py` checks every docs page.
- Editing and moving in very large documents is much faster (`TextAreaState`, and so `TextArea` and `VimState`). Moving the
  cursor no longer reads or copies the whole document, so it costs the same at 100,000 lines as at ten, and typing, Enter,
  joining lines, undo and redo copy the list of lines once and in one go. A list given to `TextAreaState` is checked for
  null entries once, when it is given, so do not change it afterwards.

## [0.12.2]

### Added

- `TextAreaState.InsertTab(tabWidth)` and `Backspace(tabWidth)`: Tab and Backspace for an editor that indents with
  spaces. Tab goes to the next multiple of `tabWidth`, and Backspace over spaces goes back to the previous one.

### Changed

- `VimState`, in Insert mode with `ExpandTab` on and an `IndentUnit` of spaces (both the default): Tab fills up to
  the next tab stop instead of always typing a whole `IndentUnit`, as Vim does with `expandtab` and `softtabstop`.

### Fixed

- `VimState`: Backspace after such a Tab took back one space. It now goes back to the previous tab stop (found
  building Kiln, a SQL IDE).

## [0.12.1]

### Fixed

- `CommandPalette` cut the text of a command that has no key short by as many columns as the palette was from the
  left edge of the screen: a character or two in a dialog on a small window, all of it on a wide one, where the
  command was a blank row (found building Kiln, a SQL IDE).

## [0.12.0]

### Added

- `Style` reads back its attributes: `IsBold`, `IsFaint`, `IsItalic`, `IsUnderline`, `UnderlineKind`,
  `IsStrikethrough`, `IsBlink` and `IsReverse`, beside the existing `Fg` and `Bg`, so a test can check a
  highlight without parsing SGR codes (found building Kiln, a SQL IDE, whose tests did).
- `Theme.ResolveSelection`, `ResolveSearchMatch`, `ResolveCurrentSearchMatch`, `ResolveCursorLine`,
  `ResolveSelectedRow(active, profile)` and `ResolveSelectedCell(active, profile)`: a highlight style as
  a widget draws it at a `ColorProfile`, with the fallback below 256 colours, for an app that draws its
  own rows. The built-in widgets call them, replacing the internal helper, so there is one copy of the
  rule. `IRenderContext.Theme` and `ColorProfile` are the arguments.
- `TextArea.Marks`: ranges drawn in a style the model chooses (`TextMark(Row, StartCol, EndCol, Style)`,
  with `TextMark.ToEnd` and `TextMark.Line(row, style)` to fill to the right edge), Vim's `matchaddpos`
  with a group, for a debugger's current statement over several lines (found building Kiln, a SQL
  IDE). Ordered and found by binary search as `Highlights` are; drawn under the matches and the
  selection and over the cursor line, with or without focus. `Theme.ResolveMark` is how a mark is drawn
  below 256 colours: a background with no foreground becomes reverse video. A frame with a mark on each
  of three visible rows out of 100,000 reads 47 marks and allocates 216 bytes (`AllocationBudgetTests`).
- `ListState.HasSelection`: a row is selected (the list is not empty and `SelectedIndex` is not -1).

### Changed

- **Breaking:** `SelectedIndex = -1` means "no row marked" in `List`, `ListState` and `TableState`,
  as it already did in `Table`. Now that an unset `List.SelectedItemStyle` means the theme's row there
  was no other way to show a list with nothing chosen (found building Kiln, a SQL IDE). A negative
  index used to clamp to 0 in `new List(items, selectedIndex)`, `new ListState(count, selectedIndex)`
  and `TableState`, so code that passed -1 and got row 0 now gets no row; pass 0 for the old look.
  The first Down, Up or Home from -1 marks row 0, Enter on a list with no row does nothing, and
  moving up past the top still stops on row 0. `CommandPaletteState.Selected` is null with no row.
  `List.ComputeScrollOffset` and `TextArea.ComputeScrollRow` leave the offset alone for -1.
- **Breaking (look only):** the built-in themes' row backgrounds are retuned into a ladder: cursor line, an unfocused
  widget's row, a focused one's, a table's cell, each a visible step further from the page, and the
  selection apart from the focused row. In 0.11.0 Dark's inactive row (`#2A2A2A`) was all but the cursor
  line (`#262626`), Tokyo Night's was identical to it, Monokai's was fainter, and Light's three rows were
  within a hair of each other. Changed: Dark and Adaptive (dark) inactive row; Light and Adaptive
  (light) inactive row, row, cell and selection; Dracula inactive row; Nord cursor line, inactive row and
  row; Monokai cursor line, inactive row and row; Tokyo Night inactive row, row, cell and selection. A
  test holds every built-in theme, both sides of Adaptive, to minimum contrast steps and the text to
  4.5:1 on each, so a new theme cannot regress.

## [0.11.0]

### Added

- Vim-style highlights: a background that leaves each character's own foreground alone, instead of
  reverse video, which swaps every syntax colour into the background (found building Kiln, a SQL IDE).
  `Theme` gains `SelectionStyle`, `SearchMatchStyle`, `CurrentSearchMatchStyle`, `CursorLineStyle`,
  `SelectedRowStyle`, `SelectedRowInactiveStyle` and `SelectedCellStyle`, set in every built-in theme
  (`Adaptive` with `Color.Adaptive` pairs). A theme that sets none draws reverse video as before.
- `TextArea.Highlights` (`TextHighlight(Row, StartCol, EndCol)`, ordered, plain data) and
  `CurrentHighlight`: search matches, drawn over `StyledLines` and under the selection. A match sets a
  dark foreground on a yellow background so it stays readable over any syntax colour; the current one
  is orange and bold.
- `TextArea.HighlightCursorLine`, opt in: tints the cursor's whole row, past the text to the edge,
  and the gutter number of that row, while the area has focus.

### Changed

- **Breaking (look only):** the selection (`TextArea`, `TextInput`, the palette's query) and
  the selected row of `List`, `Table`, `Tree` and `CommandPalette` are theme backgrounds, not reverse
  video, so the default look under a built-in theme changes. A row is dimmer
  (`SelectedRowInactiveStyle`) when the widget has a `FocusKey` and no focus, and a keyless widget is
  drawn as focused; a table's cell cursor is a brighter background, not an unreversed bold cell. A
  `Tree` selected row now keeps the node's, guides' and detail's own colours. Under 256 colours
  (`ColorProfile.Ansi`, `NoColor`) these fall back to reverse video, so they stay visible.
- **Breaking:** `List.SelectedItemStyle`, `Tree.SelectedItemStyle`, `Table.SelectedRowStyle`, `Table.SelectedCellStyle`
  and `CommandPalette.SelectedStyle` now default to `Style.Default` (unset: use the theme) rather than
  reverse video. Code that sets them is unchanged and gets exactly the look it asked for; only code
  that reads the default value sees a difference. A table keyed but unfocused no longer draws as a
  keyless one.
- **Breaking (binary only):** the `Theme` constructor gained optional parameters for the seven highlight
  styles. Source that calls it compiles unchanged; a library compiled against 0.10.x must be rebuilt.

## [0.10.0]

### Added

- `ListState.HandleMouse(mouse, region)` and `RowAt(mouse, region)`: click a row to select it, and
  the wheel moves the selection three rows (`ListState.WheelRows`), so a list in a `Popup` can be
  clicked (found building Kiln, whose autocomplete ignored the mouse). It is a reducer, not widget
  behaviour: no `IFocusable` takes a mouse event, so the model passes the `MouseMsg` and the region
  from `RegionChangedMsg` through, as it does keys. A test pins that a keyed `List` in a `Popup`
  is found by hit-testing, reported by its region, and not shadowed by the editor beneath.
- `TreeNode.StyledDetail` and `Tree.MinLabelWidth`: a detail can have a style per span (a cost
  in the warning colour; `TreeNode.DetailText` is its plain text), and a narrow row now cuts the
  label before the detail. The label keeps `MinLabelWidth` columns (default 8, or its own width if
  less); the detail shows whole while it fits beside that and is cut with `…` only after. Found
  building Kiln, where a cost column read `121,3…`. **Behaviour change:** the detail used to be
  capped at half the row; it now takes what the label's floor leaves, so a row with a long detail
  and a short label shows more of the detail. Allocations of the tree frame are unchanged.
- `TextBlock.WordWrap`, opt in: lines break at spaces instead of mid-word, the spaces at a break are
  dropped, an indent on a line's first row is kept, and a word wider than the line is still broken
  between characters (found building Kiln, whose explanations hard-wrapped inside words). One function,
  `TextUtils.WrapWords`, serves both `Render` and `Measure`, so an `Auto` block is allocated the rows
  it draws; a property test pins it for arbitrary text, wide characters and ZWJ sequences included. Works
  with `Styled` text. The default is unchanged, and `Wrap = false` still wins. Frame allocations of the
  existing text paths are byte-identical.
- `Popup`, a widget drawn over the screen at an anchor cell, for autocomplete, dropdowns and
  tooltips (needed by Kiln, a SQL editor, for completion). `Popup.Place` is the one pure rule:
  below the anchor, flipped above when it does not fit below and fits above, otherwise on the
  roomier side cut to fit, never over the anchor's row; shifted left to keep its right edge on
  screen; clamped to its region. `AnchorKey` hangs it off a keyed widget, found while the layout
  is resolved, so it follows the widget when it moves or resizes in the same frame; `AnchorText`
  names a line and column and asks the widget where it is drawn, through the new `ITextLocator`.
  `TextArea` implements it and exposes `CellOf(row, col, width)`, which accounts for the scroll
  row, the gutter, the cursor-following sideways scroll and wide characters, and is checked
  against where `Render` puts the terminal cursor. A popup takes no focus and blocks the pointer
  only over its placed region. `LayoutEngine` lays an anchored body out after the rest of the
  tree; a keyed popup keeps panels around it out of the widget cache (found by the render fuzz).
  The Gallery's TextArea page completes words with one. A steady frame with a popup open
  allocates 320 bytes more than without (`PopupAllocationTests`).
- `Tree` and `TreeState`, for nodes that open and close: a file system, or a database server's
  databases, schemas and tables (found building Kiln, a SQL Server TUI). `TreeNode` is an immutable
  record (`Id`, `Label` or `StyledLabel`, `Icon`, a right-aligned `Detail`, `Children`, `HasChildren`);
  `TreeState` holds the open ids, the selected id, the scroll and the viewport, and `HandleKey(key, roots)`
  does what the Explorer and VS Code trees do: Up, Down, PageUp, PageDown, Home, End; Right opens a node
  then enters it; Left closes it then goes to the parent; Enter and Space toggle. Children load lazily:
  opening a node with `HasChildren = true` and `Children = null` returns its id in
  `TreeResult.LoadRequested` and draws a "loading…" row under it until `TreeNode.WithChildren` (which
  shares every untouched subtree) and `Loaded` deliver the answer. The selection and the open nodes
  are ids, so they survive a reload, and a selection whose id has gone lands on the row that took its
  place. `Tree` draws only the visible rows, with `│ ├─ └─` guides (`Guides = false` indents instead),
  `▸ ▾` glyphs, icons, a detail column and `…` where a label is cut; it is focusable and reports its
  region through `FocusKey` like `List`. The visible rows are built without entering a closed node and
  kept in the state: a steady frame of 10,100 open rows allocates nothing, a key press 88 bytes
  (`TreeAllocationTests`). The Gallery has a Tree page over a fake file system that lists on a delay.
- `BorderBox` edge text, found redesigning Kiln around it: `TitleRight`, `Footer` and
  `FooterRight` beside `Title`, each with a `Styled` twin taking `StyledText`; `TitleStyle`, laid
  over the border style for all of them (a bold title on a dim border); and `TitlePadding`, blanks
  on each side of each piece. All off by default and byte-identical when off. When an edge is too
  short the left text is cut to fit and the right text gets what is left, or is dropped; `Measure`
  counts both pieces on both edges. `Modal` draws its frame without building a `BorderBox` per
  frame (280 bytes less a frame).
- `Modal.Backdrop = ModalBackdrop.Dim` makes what is behind a dialog faint instead of blanking it as
  `ShowBackdrop` does. It restyles cells the layers below already drew, through an internal path of
  the framework's render context, so `IRenderContext` is unchanged; a widget that renders around a
  dim is never served from the render cache, since its cells depend on what was beneath.
- `Center`, a single-body widget that centres its child at a given or asked-for size, clamped to
  the region. `Modal` shares its placement rule.
- Undo and redo in `TextInputState` and `TextAreaState`. `HandleKey` binds Ctrl+Z to `Undo()` and
  Ctrl+Y and Ctrl+Shift+Z (where the terminal reports the modifiers, as with the Kitty protocol) to
  `Redo()`; `CanUndo`, `CanRedo`, `UndoDepth`, `RedoDepth` and `ClearHistory()` are there for the
  rest. Undo restores the text and the cursor and selection. A run of typed characters, of
  Backspaces or of Deletes is one step, ended by a cursor move, Enter, a paste, a cut or a change
  of kind; there is no clock. A step holds only the text it removed and inserted, so history costs
  the same on a 3000-line document as on a short one, and at most `MaxUndo` (default 100, 0 turns
  it off) are kept. Replacing the text with `with { Value = … }` / `with { Lines = … }`, a
  constructor or `Clear()` is not an edit and drops the history. History is left out of equality.
  The widgets hold no state, so `TextInput` and `TextArea` do not undo by themselves: keep the
  state in the model. An app that binds Ctrl+Z to `Cmd.Suspend` and also forwards keys to an
  editor now has both happen; handle it before the editor.
- `VimState`, Vim-style modal editing as a pure reducer over `TextAreaState`, so any app with a
  text area can have it and no widget owns state. Modes: Normal, Insert, Visual (`v`), Visual line
  (`V`), the `:` line and the `/` `?` search line. Motions `h j k l w b e W B E 0 ^ $ gg G f F t T ; , n N`
  with counts (`5G`, `d2w`, `2dd`); operators `d c y > <` with motions, doubled for lines, or on a
  selection; `x X D C s S Y p P u r J i a I A o O` and Ctrl+R. The unnamed register and the yank
  register (`"0p`), characterwise and linewise. Search is literal, wraps, and ignores case unless the
  pattern has a capital. In Normal mode the cursor stays on a character, columns step by grapheme
  cluster and up and down remember the display column. `HandleKey` returns a `VimResult(State, Cmd, Ex)`:
  a `Cmd.SetClipboard` for yanked and deleted text when `SyncClipboard` is on, and a `VimExCommand`
  (`Write`, `Quit`, `WriteQuit` or `Unknown`, with `Name`, `Args`, `Force` and the whole `Text`) when
  Enter ends a `:` line, which the app carries out. `Mode`, `Label`, `PendingKeys`, `Prompt`,
  `CommandLine`, `Message`, `CursorShape` (block in Normal, bar in Insert, for `TextArea.CursorShape`)
  and `DisplayText` (the Visual selection drawn in) are there for a status bar and the widget. Out for
  now: named registers, macros, ranges and regular expressions, marks, Visual block, `~`. The Gallery's
  TextArea page switches to it with F2.
- `VimState`, second wave (found building Kiln, a SQL Server TUI):
  - Text objects after an operator and in Visual mode: `iw aw iW aW`, `i( a( ib ab`, `i{ a{ iB aB`,
    `i[ a[`, `i< a<`, `i" a" i' a'`, ``i` a` ``, `ip ap`, with counts. Brackets and paragraphs span lines, so
    `ci(`, `di'`, `yi"` and `vi(` work across nested parentheses and on a multi-line `IN (` list; a block
    opened at the end of a line and closed at the start of one is taken as the lines between. Pure span
    functions beside `VimMotion`: nothing copies the line list.
  - `%` (matching `( ) [ ] { }` across lines, `50%` for a line by percentage) and the paragraph motions
    `{` `}`, both usable with operators (`d%`, `y}`).
  - `.` repeats the last change. It is data in the new `VimState.LastChange` (`VimChange`: the command
    keys, count, register, the keys typed in Insert mode, and for a Visual change a `VimRegion` of the
    selection's size), replayed through the code that handled it first, in one undo step. A count before
    `.` replaces the original and sticks.
  - Counts on inserts (`3ix<Esc>`, `2o`, `3A`) and on `/` and `?` (`3/foo`); `3n` already counted.
  - `p` and `P` over a Visual selection replace it. `p` leaves the replaced text in the unnamed
    register and the yank register alone, so `"0p` keeps working; `P` leaves the register as it was.
  - Paging and scrolling: Ctrl+D, Ctrl+U, Ctrl+F, Ctrl+B, Ctrl+E, Ctrl+Y (PageUp and PageDown too),
    `H M L` and `zz zt zb`. `VimState` now holds the one scroll position, `ScrollRow`, and
    `ViewportHeight`; give it the height with `WithViewport(r.Region.Height)` from the keyed
    `TextArea`'s `RegionChangedMsg` and draw `new TextArea(vim.DisplayText, vim.ScrollRow)`. Without a
    height paging does nothing.
  - `AutoIndent` (Enter, `o` and `O` keep the line's indent; off by default) and `ExpandTab` (Tab types one
    `IndentUnit`, default on; off types a tab). Before, Tab in Insert mode did nothing.
  - **Changed:** the Visual highlight now includes the cursor character (and whole lines in Visual line),
    so it no longer relies on the terminal's block cursor. `DisplayText` carries one end and the new
    `VimState.HighlightEnd` the other: draw `new TextArea(vim.DisplayText, vim.ScrollRow) { SelectionEnd =
    vim.HighlightEnd }`. The cursor in `DisplayText` is always the real one. Without `SelectionEnd` the
    selection still stops before the cursor, as before.
  - `>` and `J` over a range of lines are one edit (`TextAreaState.ReplaceLines`) instead of one per line:
    a thousand lines on a 3000-line document allocate about 220 KB for `>` and 565 KB for `J`, where
    each line used to copy the whole line list.
- `TextArea.SelectionEnd`: where the selection ends when that is not the cursor, so a highlight can run past
  the cursor (Vim's Visual mode selects the character under it). Null by default: the selection is drawn
  from `SelectionAnchor` to the cursor, and rendering is unchanged and allocates nothing more.
- `TextAreaState.ReplaceLines(first, last, lines)`: replace a range of whole lines as one edit and one
  undo step, with the cursor at the start of the range.
- `TextAreaState.BeginUndoGroup()` and `EndUndoGroup(begun)`: fold the edits made between them into
  one undo step, restoring the text and cursor `begun` had, so a reducer that makes several edits
  for one action (a join, an indent, a change and the text typed after it) undoes in one Ctrl+Z.
  `VimState` uses them for each Normal-mode command and each stay in insert mode. A group that
  makes more edits than `MaxUndo` keeps only itself.
- `TextInput.MaskChar`, which draws one mask character per grapheme instead of the text, for
  password fields (found building Kiln, a SQL Server TUI). `Value` still holds the real text;
  the cursor, selection and sideways scroll count mask columns, so a wide glyph or an emoji is
  one mask, and the placeholder still shows when empty. The widget never emits a clipboard
  command and `TextInputState.HandleKey` leaves Ctrl+C and Ctrl+X unbound, so nothing copies
  the text out unless the model binds `Copy()` or `Cut()`: for a masked field leave Ctrl+C
  unbound and cut with `DeleteSelection()`. Unmasked rendering is unchanged and allocates
  nothing more.
- `TextArea.LineNumbers`, `GutterMarkers` and `GutterStyle`: an opt-in gutter at the left with
  each line's number (a scrolled-off line keeps its real one) and, from `GutterMarkers`, a
  one-column `StyledText` per chosen zero-based line, for breakpoints or errors. A non-null
  marker map reserves its column even when empty. `GutterWidth` reports the columns taken, for
  a model mapping a click to a column; the text, sideways scroll, cursor, selection and
  `StyledLines` all work in what is left. Off by default, and then rendering is unchanged and
  allocates nothing more.
- `TextArea.StyledLines`, one `StyledText` per line, drawn in place of the plain text: syntax
  highlighting that stays in the model. An app tokenizes the whole text in `Update` when it
  changes and keeps the result; the widget draws it with the selection still reversed over it
  and the cursor and sideways scroll as before. A line whose styled text differs from
  `Lines[i]`, or that has no entry, is drawn plain. `StyledText.Lines(text, spans)` cuts spans
  given as absolute offsets over the whole text into that per-line list, splitting at line
  breaks. Plain `TextArea` rendering is unchanged and allocates nothing more.
- `TableState`, a reducer for a table's cell cursor and scroll in both directions: `ListState`
  for the rows, plus `SelectedColumn`, `ColumnOffset`, `ViewportWidth` and `ColumnWidths`, so
  the selected cell stays visible when a table is wider than its region. `HandleKey` takes
  Up, Down, PageUp and PageDown for rows, Left and Right for columns, Home and End for the
  first and last column, Ctrl+Home and Ctrl+End for the first and last row. `SelectedCell` is
  the `(Row, Column)` to read a value with.
- `Table` scrolls sideways: `ColumnOffset` is the first column drawn, `SelectedColumn` a cell
  cursor drawn in the new `SelectedCellStyle`, and `‹` / `›` in the header mark columns
  scrolled out on either side (`ColumnMarkers`). `new Table(columns, rows, TableState)` builds
  it from the state. A selected column is always scrolled into view at render time. A table that
  sets none of these draws as before.
- `TableColumn.Auto(header, maxWidth)` (`Width = TableColumn.AutoWidth`, with `MaxWidth`): a
  column sized to the widest of its header and the rows in view, plus padding, up to the cap.
  Only visible rows are measured.

- `ConsoleForge.Templates`, a `dotnet new` template pack. `dotnet new install ConsoleForge.Templates`,
  then `dotnet new consoleforge -n MyApp` makes a small app (a `Model`, a `KeyMap`, a `List` over
  a `ListState`, a `HelpBar`) that runs with `dotnet run`; `--inline` makes the same app draw under
  the shell prompt with `Viewport.Inline()`. The generated project references the ConsoleForge
  version the template was packed with. Published with the other packages.
- `benchmarks/ConsoleForge.Comparison` and `docs/benchmarks.md`: a cross-framework render
  benchmark against Terminal.Gui, Spectre.Console, XenoAtom.Terminal.UI and SharpConsoleUI, with
  the harness for each and the caveats. Outside `ConsoleForge.slnx`, so the other libraries stay
  out of the normal build.
- Hot reload keeps the model: under `dotnet watch`, after an edit is applied every running
  `App` draws `View(model)` again with the model it holds, so a change to `View`, `Update` or
  a widget's `Render` shows without a restart or losing state. No app code. It redraws once
  more a second later, since `dotnet watch` prints a line into the same terminal. Rude edits,
  such as a new record field, still restart.
- `CommandPaletteState` and `CommandPalette`, a command palette built from a `KeyMap`'s
  enabled, described bindings. The model holds a `CommandPaletteState?`, opens it on a key of
  its choosing, passes keys to `Handle`, which returns `(Next, Cmd)` with `Next` null once it
  closes, and draws it with `CommandPalette`, usually in a `Modal`. Each word of the query must
  appear, ignoring case, in an entry's description or key. Choosing an entry runs what its key
  would have. `KeyMap.Actions` lists each binding with that command. The Gallery opens one on
  Ctrl+P.
- An inspector overlay for a running app: start it with `CONSOLEFORGE_INSPECT=1` and F12
  toggles a label on every widget region (type, size, `FocusKey`) and a log of the last ten
  messages that reached `Update` with the model properties each changed. Read-only; F12 is
  the framework's while it is enabled, and an app that does not enable it pays a null check.
- `TextInputState` and `TextAreaState` select text: Shift with a movement key (Left, Right,
  Home, End, Ctrl+Left, Ctrl+Right, Ctrl+A, Ctrl+E, and Up or Down in a text area) extends a
  selection held as an anchor beside the cursor, across lines in a text area. New
  `SelectionAnchor`, `HasSelection`, `SelectionStart`, `SelectionEnd`, `SelectedText`,
  `SelectAll()` and `DeleteSelection()`; both ends stay on grapheme cluster boundaries.
- `Copy()` and `Cut()` on both reducers return the next state and a `Cmd.SetClipboard` with
  the selected text, or no command when nothing is selected. `HandleKey` does not bind Ctrl+C,
  Ctrl+X or Ctrl+V: the app does, since Ctrl+C often means quit.
- `TextInput` and `TextArea` carry `SelectionAnchor` and draw the selection in reverse video
  while focused. `CommandPalette` draws a selection in its query the same way.
- `Color.Adaptive(light, dark)` and `Theme.Adaptive`: colours the renderer settles from the
  terminal's background as it draws, never a message to `Update`; an unknown background draws
  as dark. `TerminalCapabilities.HasDarkBackground` comes from an OSC 11 query sent with the
  probe (`COLORFGBG` as the fallback), and `App.HasDarkBackground`, `App.Run(hasDarkBackground:)`,
  `ITerminal.HasDarkBackground` and `AnsiTerminalOptions.HasDarkBackground` carry or force it.
  On the process console, `App.Run` asks the terminal before raw mode.
- `Style.Link(Uri)`, `Style.Link(string)`, `UnsetLink()` and `LinkTarget`: OSC 8 hyperlinks.
  A target must be an absolute URI; it is stored escaped, and control characters throw, so a
  target cannot smuggle escape sequences into the frame. Links close at row ends and before
  cursor moves, and a changed target redraws the cell.

- `Table` is focusable, opt-in through `FocusKey` (found building Kiln, a SQL Server TUI, whose
  results grid had to compute its own size from the window and its chrome). With a key it joins
  the Tab order, takes a click, and the framework sends a `RegionChangedMsg` for it — header row
  included — to feed `TableState.WithViewport(region.Height - 1, region.Width)`. `WithFocus` is
  as on `List`, and `Update(KeyMsg)` delegates to `TableState.HandleKey`, returning the same
  instance when the key moves nothing; it has no viewport, so PageUp and PageDown wait for a
  model-held `TableState`. A focused keyed table draws its selected row over the theme's
  `FocusedStyle`, as `List` does. A table without a key renders, lays out and allocates exactly
  as before. The Gallery's wide table sizes itself this way.

### Changed

- **Breaking (binary only):** optional parameters were added to `App.Run`, `ViewDescriptor.From`,
  the `RenderContext` constructor and `Reset`, and the `TextInputState(string, int?)` and
  `TextAreaState(lines, row, col, scroll)` constructors. Source compiles unchanged; a library
  compiled against 0.9.x must be rebuilt.
- **Breaking:** a `Tree` row's detail is no longer capped at half the row. The label is cut
  first, down to `Tree.MinLabelWidth` (8), and the detail keeps the rest (see `StyledDetail` above).
- **Breaking:** with a selection, typing, Enter, `Insert` (and so paste), Backspace, Delete,
  Ctrl+Backspace, Ctrl+Delete and Ctrl+W replace or delete it. Shift with a movement key used
  to move the cursor only, and now selects. Without a selection nothing changes.
- An OSC 11 reply is decoded as the terminal's background instead of dropped as an unknown OSC.
- The Gallery has a Button page — three buttons whose presses come back as the message each
  carries, and a dialog bar pushed right with `Justify.End` — and its Layout page cycles a
  row of fixed boxes through every `Justify` mode with ←/→.
- The Gallery animates its spinners with `Spinner.Ticks` and its Styles gradient with a
  `Sub.Interval`, each only while its page shows, instead of a 120 ms `Cmd.Tick` chained
  from `Init` that redrew every page forever.
- A frame allocates a sixth of what it did: the builder its ANSI is assembled in is kept
  for the next frame instead of a new screen-sized one each time, and a `TextBlock` whose
  plain text is one line that fits is written as it stands, without the per-frame line list.
  An unchanged 80x24 frame of 20 TextBlocks went from 7,752 to 1,280 bytes.

### Fixed

- A widget in `Tabs.Body` was invisible to layout: `Tabs` drew its body but did not implement
  `ISingleBodyWidget`, so a keyed `Table`, `List`, `TextArea` or `TextInput` there got no
  `RegionChangedMsg`, no place in the Tab order and no click focus (found building Kiln).
  `Tabs` now implements it, and `ComputeBodyRegion` (the area under the tab bar) is the one
  place the body's rectangle is worked out, for `Render` and for layout alike. A `Tabs` is also
  a composite the widget cache can reuse, so an unchanged frame allocates 64 bytes where it
  allocated 896. A body under a one-row `Tabs` is laid out with no height and not drawn.
- A click on a focusable with no `FocusKey` was swallowed: `FocusManager.FindFocusableAt`
  returned it, `App` found no key to request focus for, and the keyed widget beneath it (in a
  `ZStack`, say) never got the click. A keyless focusable is no focus target and is now skipped,
  so the search carries on beneath it. A `Modal` still blocks everything under it.

## [0.9.0]

### Added

- `new TextInput(TextInputState)`, `new TextArea(TextAreaState)` and
  `new List(items, ListState)` build a widget from the state a model keeps, instead of
  copying its fields across by name.
- `IModel.Init` has a default that returns null, so a model with nothing to do at start
  leaves it out.
- `FocusState`, a pure reducer for which keyed widget has focus. `Handle` takes Tab,
  Shift+Tab, a click (`FocusRequestedMsg`) and the order, so a form needs one case for
  focus instead of one per key. The order comes from the view: after a frame whose
  `FocusKey`s changed, the framework sends `FocusOrderMsg` with every key in the order the
  widgets appear. A frame with the same keys sends nothing and allocates nothing.
- `Model`, an optional base record whose `Update` may return the model itself:
  `this with { Count = Count + 1 }` for no command, a tuple when there is one. C# has no
  implicit conversion from an interface, which is why a base type is needed for this.
  `[DispatchUpdate]` emits `override` on such a record and leaves its `Init` alone.
- `KeyMap.On(key, ICmd)` binds a key to a command, and `KeyMap.Command(msg)` returns it:
  `.On('q', Cmd.Quit())` and `if (Keys.Command(msg) is { } cmd) return (this, cmd);`. A key
  mapped to `new QuitMsg()` never quit, because `Handle` only renames the message inside
  `Update`; the README's own example did that. `[DispatchUpdate]` emits the `Command` line
  for a model with a `Keys` map.
- `Loadable<T>`, a pure reducer for data fetched asynchronously: status, last value, last
  error and the latest request. `Load` returns the next state and the command; `Handle`
  applies a `LoadResult<T>` only when it answers the latest request, so a slow old reply
  cannot overwrite a newer one, and a throwing fetch becomes a failed result. `Loading` and
  `Fetch` load at start without the first model and `Init` disagreeing on the request.
- `Container.Justify` places the space children leave unclaimed: `Start` (the default),
  `End`, `Center`, `SpaceBetween` or `SpaceAround`. Solved in `LayoutSolver`, so layout,
  focus, hit-testing and render agree. Pushing a help line to the bottom no longer takes an
  empty container as a spacer. Flex children take the leftover first, and a scrollable
  container ignores it.
- `FocusState.Bind(widget, key)` sets a widget's `FocusKey` and its `HasFocus` from the
  state in one call and returns the widget's own type: `Focus.Bind(new TextInput(Name),
  "name")` in place of `{ FocusKey = "name", HasFocus = Focus.IsFocused("name") }`.
- `Button`, a focusable `[ Label ]` that carries the message it sends: `Update` returns it as
  a command on Enter or Space, and `Button.Presses(key)` lets a model that builds the
  button in `View` handle the same keys itself. Sized to its label, one row tall.
- `Spinner.Ticks(key, running)`, the subscription that animates a spinner: a
  `SpinnerTickMsg` with the key every 80 ms (or a given interval) while `running`, and none
  otherwise. A spinner no longer needs its own tick message or interval constant.

### Changed

- **Breaking:** `IModel.Update` returns `Step` instead of the tuple `(IModel Model, ICmd? Cmd)`.
  A `Step` converts from that tuple, deconstructs into it and back, and has `Model` and `Cmd`,
  so an `Update` body stays as it is and only its declared return type changes:
  `public Step Update(IMsg msg)`. Code calling `Update` compiles unchanged when it reads
  the result by name or deconstructs it; `.Item1` and `.Item2` are gone. A library
  compiled against 0.8.x must be rebuilt. `[DispatchUpdate]` emits the new signature and
  takes handlers returning either.
- **Breaking:** `IFocusable` has a new member, `WithFocus(string key, bool hasFocus)`, which
  returns a copy with both set; the built-in widgets implement it, and `FocusState.Bind`
  calls it. A custom focusable widget adds one line:
  `public IFocusable WithFocus(string key, bool hasFocus) => this with { FocusKey = key, HasFocus = hasFocus };`.
- The TodoApp sample keeps a `TextInputState` and a `ListState` in its model instead of a
  `TextInput` widget, takes its help bar from its key bindings, and pastes into the
  draft: 121 lines where it had 159. Samples get copied, and it taught the older style.

## [0.8.0]

### Added

- `SizeConstraint.Percent(n)` and `SizeConstraint.Ratio(a, b)`: a share of the container's
  whole extent along the axis, rounded down, claimed with the `Fixed` children before flex
  children share the rest. When the claims exceed the container they clip like measured
  children instead of throwing. Out-of-range arguments throw `ArgumentOutOfRangeException`.
- `Container.Gap`: empty cells between each pair of neighbouring children along the
  container's direction, none before the first or after the last. Gaps come off the space
  before flex children share it, `Percent` and `Ratio` stay a share of the whole extent,
  `Measure` counts them so `Auto` containers size correctly, and in a scrollable container
  they scroll with the content. A gap shows the container's background; nothing is drawn
  into it. Fixed children that fitted only without the gaps now throw
  `LayoutConstraintException` as any over-full fixed layout does. `IContainer` gains a
  default `Gap` member of 0, so other implementers keep compiling.
- `Cmd.Exec(ProcessStartInfo, Func<ExecResult, IMsg>)` hands the terminal to another
  process — `$EDITOR`, `less`, a shell — and takes it back when the process exits: the
  app leaves raw mode and the alternate screen (or erases its inline viewport), runs the
  process, restores the terminal, redraws in full, and sends the message built from the
  `ExecResult`, which carries the exit code or the `Error` that kept the process from
  starting. Not started on a terminal over host streams, whose client the process could
  never reach.
- `Cmd.SetClipboard(string)` puts text on the system clipboard through the terminal, with
  OSC 52, so it also sets the clipboard of the client over SSH or host streams. It is
  best effort: terminals do not report whether they accepted it, some ask the user or
  refuse, tmux needs `set -g set-clipboard on`, and some limit the size. It reaches no
  model and draws no frame. `ITerminal.SetClipboard` is a new member with a default that
  does nothing. Copy and cut in the text reducers are still open (wishlist item 27).
- `Cmd.RequestClipboard()` asks the terminal for the system clipboard with an OSC 52
  query, and a reply arrives as the new `ClipboardMsg(Text)`, through the message filter
  to `Update`. Most terminals refuse, ignore or ask first, and there is no timeout and no
  failure message, so an app may never hear back and must work without the reply. The text
  is untrusted input, like a paste. A reply is delivered only while a request is
  outstanding, and a request allows one reply; an unrequested one is dropped. `InputDecoder`
  now reads OSC replies: the clipboard reply (either terminator, strict base64, UTF-8 with
  invalid bytes replaced, up to 1 MiB) comes out as the new public `ClipboardInputEvent`,
  and any other OSC reply is consumed instead of typed. A reply that goes quiet (after 3
  seconds) or is cut off by another sequence is dropped, never typed; only a lone `ESC ]`,
  or `ESC ]` and a number without `;`, can still become Alt+] and keys.
  `ITerminal.RequestClipboard` is a new member with a default that does nothing.
- `Style.Underline(UnderlineStyle)` draws a `Double`, `Curly`, `Dotted` or `Dashed` underline
  as well as the `Single` one, sent as `SGR 4:2` to `4:5` at `ColorProfile.Ansi256` and
  `TrueColor`; below that, and for `Single`, the output is the plain `SGR 4` it always was.
  `UnsetUnderline` clears the style with the underline and `Inherit` carries it. The style
  takes spare bits of the existing flags, so `Style` does not grow. The underline colour
  (`SGR 58`) is still open (wishlist item 25).
- `Cmd.Suspend()` and `ResumeMsg`: suspend the app as Ctrl+Z suspends a program in the
  shell. The terminal is restored, the process group stopped (SIGSTOP), and after `fg`
  the terminal is taken back, the frame redrawn, and `ResumeMsg` sent. Ctrl+Z reaches the
  model as a `KeyMsg`, so an app maps it to `Cmd.Suspend()` itself. Does nothing on
  Windows or on host streams.
- Terminal focus reporting: `App.Run(…, enableFocusReporting: true)` enables mode 1004 and
  delivers `TerminalFocusChangedMsg(bool Focused)` when the terminal window gains or loses
  focus, so an app can pause a spinner or a poll while it is in the background. Off by
  default. A terminal without support sends nothing, so an app should assume it is focused
  until told otherwise; tmux needs `set -g focus-events on`. The mode is switched off on
  exit, around `Cmd.Exec` and `Cmd.Suspend`, and in `AnsiTerminal.Dispose`, and works in
  an inline viewport and on host streams. `ITerminal.EnableFocusReporting` and
  `DisableFocusReporting` have defaults that do nothing; `InputDecoder` reads `CSI I` and
  `CSI O` into the new `FocusInputEvent` instead of dropping them.
- `CursorDescriptor.Shape` (`CursorShape.Default`, `Block`, `Underline`, `Bar`) and `Blink`
  set the hardware cursor's shape with DECSCUSR. It is sent when a visible cursor's shape
  differs from the last one sent, inside the frame's synchronized update, and the
  terminal's own cursor is restored on exit, `Cmd.Exec`, `Cmd.Suspend` and
  `AnsiTerminal.Dispose`; an app that sets no shape sends nothing, on exit either.
  `ITerminal.SetCursorShape` has a default that does nothing. `TextInput` and `TextArea`
  take `CursorShape` and `CursorBlink` as `init` properties and pass them to the cursor
  they place while focused; the defaults send nothing.
- `Spring`: a damped spring as a pure value for animation, in the style of `TextInputState`.
  `Position`, `Velocity`, `Target`, `Stiffness` and `Damping` live in your model, `Step(TimeSpan)`
  returns the next state from the exact solution of the equation (so any step length is
  stable, and two half steps equal one whole one), and `IsSettled` tells you when to drop the
  `Sub.Interval`. A settled spring snaps onto its target. Retarget with
  `spring with { Target = x }`.
- `TraceLog.ToFile(path, timeProvider)` sends `System.Diagnostics.Trace` output to a file,
  since standard output belongs to the renderer: `using var log = TraceLog.ToFile("app.log");`.
  Lines are appended, flushed whole and prefixed with the local time (and the level for
  `TraceInformation`, `TraceWarning` and `TraceError`); the file can be read with `tail -f`
  while the app runs. A bad path throws from `ToFile`, a later failed write is dropped.
  Disposing the returned handle removes the listener and closes the file.

### Changed

- **Breaking:** `App.Run` takes two new optional parameters, `filter` and
  `enableFocusReporting`. Source that calls it
  compiles unchanged; a library compiled against 0.7.x that calls `App.Run` must be
  rebuilt. `App.Run(model, filter: (model, msg) => ...)` runs a function on every message that
  would reach `Update`, before it does. Returning the message passes it on, another message
  replaces it (and is not filtered again), null drops it: no `Update`, no command, no
  redraw. `QuitMsg` is filtered too, so null holds a quit back, to confirm it first. The
  loop's own messages (batch and sequence dispatch, debounce and throttle, `Cmd.Exec`,
  `Cmd.Suspend`, graphics replies) are not, though the messages a batch delivers are.
  Dropping `InputClosedMsg` does not keep the app alive; dropping `WindowResizeMsg` keeps it
  from the model only, and the screen is still redrawn. The filter must be pure and cannot
  change the model.
- A `TextBlock` wraps only the rows its region can draw, where it used to wrap the whole text
  and draw the first rows of it. The screen is unchanged.
- A frame sends less. Cells in the same style share one opening escape sequence and one
  reset instead of carrying a pair each. Measured with the dark theme: a full 80x24 frame
  went from 73,119 to 2,116 characters, and moving the selection in a 40x24 list from
  3,132 to 168. The screen is unchanged.
- Writing text looks its style up once per string instead of once per character. The
  screen is unchanged.
- A Kitty image that leaves the screen and comes back is placed again instead of uploaded
  again: the terminal keeps its data when its placement is deleted, and the framework now
  remembers that. What is kept this way is limited to 64 MiB of decoded image data (four
  bytes a pixel), oldest first out, and what drops out is freed in the terminal with
  `a=d,d=I`. Before, that data stayed in the terminal until it evicted it, with no bound
  but the terminal's quota. Everything kept is freed on exit, before `Cmd.Exec` and
  `Cmd.Suspend` hand the terminal over, and on resize. Inside tmux nothing is kept, since
  the terminal's replies do not come back to report an image it evicted, and an image is
  uploaded again whenever it returns, as before.

### Fixed

- A cached widget drawn over another layer left half of a wide character on screen, and
  the rest of that row one column off, when the character appeared beneath the widget's
  edge. It could also keep a blank beside the widget after the wide character it had
  covered was gone. Both needed a theme without a background, such as `Theme.Default`.
- The app hung when a scrollable `Container` held an `Auto`-sized `BorderBox` or `ZStack`
  around something that fills the space it is given, such as a `List`: the box measured
  half a billion cells long. Along a scrolling axis a flex child now measures as nothing,
  or as its `Min` size, so such a box is only as long as its border; give the child a
  `Fixed` or `Min` size to show it.
- A focused `TextInput` or `TextArea` scrolled out of view still showed its cursor, on top
  of another widget or at a wrong place on the screen. `IRenderContext.SetCursorDescriptor`
  now ignores a visible cursor outside the context's region or the part of it in view.
- An unchanged widget in a scrollable `Container` that grew or shrank kept showing only the
  rows that were in view before, or left rows behind past the container's new edge.

## [0.7.0]

### Changed

- **Breaking:** `App.Run` takes a new optional `viewport` parameter. Source that calls it
  compiles unchanged; a library compiled against 0.6.x that calls `App.Run` must be
  rebuilt.
- **Breaking:** a `Container` with more content than room gives space to its children in
  order and clips the rest, where it used to shrink every child in proportion (see Fixed).

### Added

- Inline mode: `App.Run(model, viewport: Viewport.Inline(height))` draws the app in a few
  rows under the shell prompt instead of on the alternate screen, and leaves its last
  frame in scrollback with the cursor on the line below, or erases it with
  `Viewport.Inline(clearOnExit: true)`. The viewport starts on the cursor's line and
  scrolls the screen up when there is not enough room below it. With no height,
  `Viewport.Inline()` sizes each frame to the root widget's measured height, up to the
  terminal's, growing and shrinking with the view. The model's `WindowResizeMsg` carries
  the viewport's height, or for one sized to content the most it can grow to. Between
  frames the cursor waits at the viewport's top-left, so after a window resize the app
  erases from there and redraws, on terminals that re-wrap rows (ghostty, kitty) and ones
  that cut them (xterm) alike; with a visible text cursor, a narrowing on a re-wrapping
  terminal can leave stale rows above the redrawn frame. `samples/ConsoleForge.InlineBuild`
  shows it.
- `Cmd.Println(string)` and `Cmd.Println(StyledText)` print permanent lines above an
  inline viewport: they are written with the next frame, which redraws the viewport below
  them, and stay in the terminal's scrollback. Control characters other than `'\n'` are
  dropped. A no-op on the alternate screen. Mouse tracking is refused and Kitty
  graphics images are not drawn inline; an `ImageWidget` given capabilities without Kitty
  draws its RGBA image in half-block cells there.
- `StyledText`, an immutable run of `StyledSpan(string, Style)`, and `TextBlock.Styled`
  (or `new TextBlock(StyledText)`) to draw it: a sentence with one bold word, or a log
  line with a coloured level, is one widget that wraps as one text. Spans inherit what
  their style leaves unset from the block's `Style`, then the theme; `'\n'` in any span
  breaks the line; a grapheme cluster straddling two spans takes the first one's style.
  A string converts to an unstyled span, so `StyledText.Of("Saved ", new("3", bold),
  " files")` reads as the sentence it draws.
- `List.StyledItems` and `Table.StyledRows`, drawn in place of `Items` and `Rows` when
  set. A span inherits from the row's style (and a table column's), so the selected row
  keeps its highlight; `ListItemSelectedMsg` carries the item's plain text.
- `TextBlock.Wrap` (default `true`) and `TextBlock.Ellipsis` (default `"…"`). With `Wrap`
  off, each line stays on one row and one too wide is cut, ending in the ellipsis in the
  style of the span it cuts; `Measure` reports the lines' own widths, up to the offer.

### Fixed

- `AnsiTerminal.Dispose` wrote `?1049l` even when the alternate screen was never entered,
  which on the main screen restores the saved cursor, moving it to the top-left when none
  was saved. `ExitAlternateScreen` now does nothing off the alternate screen.
- A `Container` holding more than it had room for scaled each child down in proportion,
  rounding small children to nothing: ten one-row `TextBlock`s in four rows drew only the
  tenth, at height 4. Space now goes to children in order and the rest are clipped, so the
  first four rows show, as they would from one ten-line `TextBlock`.

## [0.6.1]

### Added

- `AnsiTerminalOptions.SizeQueryInterval`, for a transport that cannot report a resize (a
  raw socket relayed by `socat`): while in raw mode the terminal asks the client's
  terminal its size with `CSI 18 t` every interval and sets mode 2048, under which a
  terminal that supports it pushes each resize by itself. An answer differing from the
  current size raises a resize, and `Width`/`Height` follow the terminal's answer rather
  than `GetSize`. Off by default; replies never reach the model.
  `AnsiTerminalOptions.TimeProvider` is the clock behind it.
  `samples/ConsoleForge.SocketServer` uses it, so resizing the client's window now resizes
  the app.

### Changed

- The Gallery's status line is a `HelpBar` over the bindings each state handles, in place
  of hand-written text that had drifted (content pages promised Esc quits), and its text
  area and list scroll by the height their `RegionChangedMsg` reports instead of a fixed
  12 and 8. Typing `t` into its text fields types a `t`; it used to change the theme.

### Fixed

- Two grapheme clusters measured differently from how ghostty draws them, so the rest
  of their row sat where the frame diff did not think it was. An Indic conjunct (क्षि)
  measured as two clusters, 3 columns, where ghostty draws one of 2: .NET's segmentation
  lacks the Indic conjunct rule (GB9c), which Unicode 18 has as "a virama joins the
  consonant after it". And a skin-tone modifier joined any character before it, so a🏽
  measured 2 where ghostty draws 3: ghostty joins a modifier only to an emoji that takes
  one. `TextUtils` now corrects .NET's clusters at both places, from tables generated
  out of the Unicode 18 data libghostty-vt is built with
  (`tools/unicode/grapheme-tailoring.py`).
- An app on an `AnsiTerminal` over host streams kept running after its client
  disconnected: input stopped, but `App.Run` never returned, so a host serving many
  connections leaked one app per disconnect. End of input, a failed read or a failed write
  now completes `ITerminal.Input`, and `App` sends the model the new `InputClosedMsg`,
  stops drawing and stops subscriptions, then returns once no command or debounce window
  is left running, or after `App.InputClosedGrace` (5 seconds) at most — so a model can
  save its state on the way out. Writes after the failure are dropped rather than thrown
  into the frame path. The console terminal is unchanged. `samples/ConsoleForge.SocketServer`
  drops the stream wrapper and model wrapper it used to work around this.

## [0.6.0]

### Added

- Synchronized output (mode 2026): on terminals that support it, each frame is held off
  the screen until it is complete, so a frame reaching the terminal in several writes —
  over SSH, under tmux — never shows half drawn. `AnsiTerminal` asks the terminal with
  `DECRQM` on entering raw mode and wraps frames only once it answers that the mode can be
  set; until then, and on terminals that cannot, output is byte-for-byte as before.
  `ITerminal.BeginSynchronizedUpdate` and `EndSynchronizedUpdate` are new default no-op
  members, so other implementations are unaffected; `Renderer.Flush` calls them around
  every frame, ending the update even when a write throws.
- `ITerminal.ColorProfile`, a default member returning null: a terminal that knows its
  colour support better than this process's environment states it, and `App` uses it in
  place of detecting from `COLORTERM` and `TERM`. `AnsiTerminalOptions.ColorProfile` sets
  it for a terminal on host streams, and the pure
  `ColorProfiles.FromEnvironment(term, colorTerm)` turns the `TERM` and `COLORTERM` a
  remote client reported into a profile, by the rule `App` applies to the local ones.
- `samples/ConsoleForge.SocketServer`: the Gallery served over TCP on 127.0.0.1, one
  `AnsiTerminal` and `App.Run` per connection. The client's first line carries its `TERM`,
  `COLORTERM` and size; `connect.sh` sends it and hands the terminal to `socat`. Resizing
  the client's window is not passed on.

### Fixed

- An app on an `AnsiTerminal` over host streams (SSH, a socket) drew in the colours this
  process's own `COLORTERM` and `TERM` allowed, which describe the server, not the remote
  terminal: a server started from a truecolor terminal sent 24-bit colour to clients that
  could not show it. Such a terminal now draws with `AnsiTerminalOptions.ColorProfile`,
  and with 16 colours when the host gives none. The console is unchanged.

### Changed

- **Breaking:** ConsoleForge targets `net10.0` instead of `net8.0`, whose support ended in
  November 2026; an application using it needs .NET 10 (LTS, supported to November 2028).
  `ConsoleForge.SourceGen` stays `netstandard2.0`. The `Microsoft.SourceLink.GitHub`
  package reference is gone: the SDK has built Source Link in since .NET 8, and the
  package's `Microsoft.Build.Tasks.Git` 8.0.0 carries a moderate advisory
  (GHSA-23fw-v26w-5fgq) that .NET 10's transitive audit reports. Grapheme segmentation is
  unchanged: .NET 10 still lacks the Indic conjunct rule, so the gaps listed under 0.5.1
  stand.

## [0.5.1]

### Added

- `AnsiTerminal(AnsiTerminalOptions)` — run on host-supplied streams instead of the
  process console: an SSH channel, a pseudo-terminal, a test harness. `Output`, `Input`
  and `GetSize` replace stdout, stdin and the console window size, through the same
  UTF-8 encoding and input decoding the console uses. `OwnsRawMode` (default false)
  says whether to set raw mode on the process console; the host normally has already.
  `NotifyResize(width, height)` reports a resize the way SIGWINCH does on the console.
  `Dispose` ends the input thread even while `Input` is blocked in a read, and disposes
  neither stream. `new AnsiTerminal()` behaves as before.
- `TerminalCapabilities.Detect(AnsiTerminal, TerminalCapabilities? fallback)` (and an
  overload taking the probe timeout) asks the terminal behind an `AnsiTerminal` for Kitty
  graphics support. On host streams the query goes out on `Output` and the answer is read
  on `Input` through the terminal's own reader, so an answer arriving after the timeout
  reaches the input loop as a reply instead of being read as keys; tmux and anything the
  terminal does not answer come from `fallback`, never from this process's environment.
  On the console it is `Detect()`. It throws once the terminal is in raw mode.
- Tests can run ConsoleForge's real output through libghostty-vt 1.0.2, the terminal
  engine inside Ghostty, via the `GhosttyTerminal` test host (test-only; nothing ships).
  `tools/ghostty/fetch.sh` builds the library; see AGENTS.md "Build & test".
  Differential tests compare every Gallery page, a width corpus and terminal lifecycle
  calls cell by cell between ghostty and `VirtualTerminal`, which now models widths
  (from `TextUtils`), styles, both screens, the title and modes. Input tests send the
  bytes ghostty's own key and mouse encoders produce, under the modes ConsoleForge set,
  through `InputDecoder`, and `Detect(AnsiTerminal)` is checked against ghostty's answers.
  Kitty graphics tests read ghostty's image storage: one placement per image across
  frames, none left behind when an image moves or leaves, and an image ghostty evicted is
  uploaded again.

### Fixed

- Text is measured and drawn one grapheme cluster at a time, as a terminal with grapheme
  clustering (mode 2027, Ghostty's default) draws it: each cluster is one cell, 1 or 2
  columns, never split by truncation or wrapping. Measured per code point, a ZWJ sequence
  or skin-toned emoji was wider than drawn, so the rest of its row sat where the frame
  diff did not think it was and the row's last cells were left unstyled; a flag was two
  cells the diff could repaint half of. `TextUtils.VisualWidth`, `TruncateToWidth`,
  `FitToWidth`, `WrapToWidth`, `MeasureWrapped` and `RenderContext.Write` share the one
  rule. Columns, against ghostty 1.0.2 with mode 2027 on:

  | Text | Before | Now (= ghostty) |
  |---|---|---|
  | 👨‍👩‍👧 ZWJ family | 6 | 2 |
  | 👍🏽 skin tone | 4 | 2 |
  | 🇯🇵 flag | 2, as two cells | 2, one cell |
  | 🇯 lone regional indicator | 1 | 2 |
  | 1️⃣ keycap | 1 | 2 |
  | 👩‍💻 woman technologist | 4 | 2 |
  | 🏳️‍🌈 rainbow flag | 4 | 2 |
  | ᄀ+ᅡ+ᆨ Hangul jamo | 4 | 2 |
  | ☝🏽 modifier on a narrow base | 3 | 2 |
  | กำ Thai, कि Devanagari, நி Tamil | 2, as two cells | 2, one cell |
  | กำำ, किा, ❤‍🔥 (several runes that take room) | 3 | 2 |
  | ⌚︎ default-emoji with VS15 | 2 | 1 |
  | é️ VS16 after a code point that takes no selector | 2 | 1 |
  | ❤︎️ VS16 after VS15 | 2 | 1 |

  Variation selectors act only after a code point listed in emoji-variation-sequences.txt
  (Unicode 18.0.0, as in libghostty-vt 1.0.2). Known gaps, both from .NET 8 segmenting by
  Unicode 15.0: no Indic conjunct rule, so `क्षि` measures 3 where ghostty draws 2; and an
  emoji modifier joins any base, so `a🏽` measures 2 where ghostty draws 3.
- Output is always written as UTF-8. It used to follow `Console.OutputEncoding`, which
  nothing set: under a non-UTF-8 locale or a Windows code page (437, 1252) a wide glyph
  became `?`, one column where the frame diff counted two, and the rest of the row
  drifted. On Windows the console's output code page is switched to UTF-8 (65001) while
  in raw mode and restored on exit, alongside the console modes.
- An image shown more than once in the same frame is uploaded once, and every copy is
  placed. Each copy of an image the terminal did not yet hold used to be uploaded in full
  under the same Kitty image id, and Kitty treats a second upload under an id as a
  replacement that deletes the image's placements, so only the last copy showed and the
  bytes were sent once per copy. The same applied to an evicted image re-uploaded after
  `ENOENT`.

## [0.5.0]

Two breaking changes; see [Upgrading to 0.5](docs/upgrading-to-0.5.md) for what to change.

### Added

- `Cmd.Preload(IRawEscapePayload)` — transmit a payload to the terminal when its bytes
  arrive rather than on the frame it first appears in, which then costs one placement.
  Under tmux the upload used to reach the outer terminal after the cells drawn around it,
  so a shelf's placeholder showed for the gap. Best-effort and opt-in: nothing is sent for
  a payload already on screen or already preloaded, or before the first frame, and the
  image is then encoded in full on first appearance exactly as before.
- `IRawEscapePayload.Transmit` — the region-independent upload step, for `Cmd.Preload`.
  Defaults to null (no separate step), so existing implementations are unaffected.
  `KittyPayload` implements it as its `a=t` chunks; `Encode` is now `Transmit` + `a=p`,
  byte-identical to before.
- Benchmarks for the pixel path: `PixelShelfBenchmarks` (a Kitty shelf across steady,
  scrolling and one-new frames, in and out of tmux, through `Renderer`),
  `PixelEncodeBenchmarks` (`KittyProtocol` encoding cache hit against the work it avoids)
  and `PixelHalfBlockBenchmarks` (the half-block fallback). Run them with
  `./bench.sh -f '*Pixel*'`.

- Images in any format on Kitty terminals: `ImageWidget` sends `RgbaData` as
  zlib-compressed pixels (`f=32,o=z`) when the terminal supports Kitty graphics and there
  is no `PngData`, where it used to fall back to half-blocks. Decode a JPEG (or anything
  else) and pass the pixels; one `RgbaData` now serves Kitty and half-block terminals both.
  New: `KittyProtocol.CreatePayload(RgbaImageData, …)` (cached against the pixel array, as
  PNG payloads are), `KittyProtocol.IsPng`, and an
  `ImageWidget(RgbaImageData, TerminalCapabilities?)` constructor.
- `RegionChangedMsg(FocusKey, Region)` — after each frame the framework reports the region
  of every focusable widget with a `FocusKey` that appeared, moved or resized, so a model
  sets `ListState.WithViewport(r.Region.Height)` (or a `TextArea`'s viewport) from layout
  instead of hard-coding a row count that goes wrong when the layout around it changes.
  Unchanged frames report nothing; widgets without a key are never reported.
- Subscriptions of nested components: `Component.Subscriptions(prefix, child, map?)`
  returns a child's subscriptions keyed `"prefix/key"` (nothing for a null child or one
  without `IHasSubscriptions`), `Sub.Batch(...)` concatenates keyed lists and rejects a
  duplicate key, and `Sub.Map(sub, fn)` transforms a subscription's messages — Elm's
  `Sub.batch`/`Sub.map`, keyed. The root composes its children's subscriptions, so a
  page's spinner can be an interval that runs while the page is loading rather than a
  `Cmd.Tick` chain that dies the first time a tick is routed elsewhere.
- `KeyBinding` — patterns plus the help text that describes them (`new KeyBinding("q",
  "quit", KeyPattern.OfChar('q'))`), with an `Enabled` flag derived from model state via
  `with`. `KeyMap.On(KeyBinding, …)` registers every pattern and records the binding in
  `KeyMap.Bindings`; a disabled binding is skipped for input and help alike.
- `HelpBar` — renders `q quit · esc back · ? help` from a list of `KeyBinding`s, typically
  `KeyMap.Bindings`, so the help shown and the keys handled cannot drift apart. Keys in the
  widget's style, descriptions in the theme's muted `DisabledStyle`; entries that do not fit
  are dropped from the end behind `…`. Sizes to content.
- Bracketed paste: `App.Run(…, enableBracketedPaste: true)` delivers a paste as one
  `PasteMsg(Text)` instead of a `KeyMsg` per character, so a pasted line break cannot press
  Enter. Line breaks are normalised to `\n`. Opt-in, since the model must handle
  `PasteMsg` for pasting to keep working. `ITerminal` gains `EnableBracketedPaste` /
  `DisableBracketedPaste` as default no-op members, so other implementations are
  unaffected; `PasteInputEvent` carries the text from the terminal.
- Kitty keyboard protocol. `AnsiTerminal` asks for it (flags 1 and 4) while in raw mode
  and decodes `CSI … u` reports, so on terminals that support it Escape arrives with no
  timeout, and Ctrl+Enter, Shift+Enter, Ctrl+Tab, Ctrl+Backspace and Ctrl+I (distinct from
  Tab) arrive with their modifiers. Plain typing is unaffected, and other terminals ignore
  the request. `AnsiTerminal.KittyKeyboard = false` opts out. xterm's `modifyOtherKeys`
  reports (`CSI 27 ; m ; code ~`) are decoded too.
- `TerminalCapabilities.Detect(TimeSpan)` and `TerminalCapabilities.FromEnvironment()` —
  see the `Detect()` change below. `FromEnvironment` is the old environment-only detection.
- `ResolvedLayout.GetVisibleRegion(widget)` — the part of a widget's region on screen,
  which differs from `GetRegion` only inside a scrolling `Container`.
- `TextUtils.Spaces(count)` — a shared string of blanks, for background fills.

### Changed

- **Breaking:** `ImageWidget.PngData` and `KittyProtocol.CreatePayload(byte[], …)` reject
  bytes without the PNG signature with an `ArgumentException`. They were sent as `f=100`
  regardless, declaring PNG for whatever they held: JPEG drew on WezTerm, which sniffs the
  content, and nothing at all on kitty or Ghostty — silently, since every command sets
  `q=2`. The message says what to do: decode the image and pass `RgbaData`.
- **Input is read as raw characters and decoded by the framework**, on Unix and Windows
  alike, instead of through `Console.ReadKey`. ReadKey decodes the sequences .NET knows
  and hands back anything else as Escape plus loose characters, which the old loop then
  re-parsed; it cannot wait with a timeout, cannot see the Kitty keyboard protocol, and
  cannot tell a terminal's reply from typing. The new `InputDecoder` is pure and
  unit-tested; `KeyMsg` values for the same bytes match what ReadKey reported on Unix, so
  bindings carry over.
- **Breaking (Windows):** Windows now decodes the same VT input as Unix
  (`ENABLE_VIRTUAL_TERMINAL_INPUT`), so key values match Unix rather than Win32 virtual-key
  codes: punctuation keeps its `Character` with a default or Unix-style `Key` (`/` is
  `ConsoleKey.Divide`, not `Oem2`), and number-pad digits arrive as digits. Bind printable
  keys with `KeyPattern.OfChar`, which is layout-independent and unaffected. Consoles that
  refuse VT input (before Windows 10 1809) fall back to encoding arrows, function keys and
  Alt+key from the console's key records. Not yet tried on a real Windows console.
- `KeyMsg.Character` for Backspace is `'\b'` on every platform (it was `'\x7f'` on Unix).
- `TerminalCapabilities.Detect()` now asks the terminal whether it supports Kitty graphics
  — a graphics query followed by a device attributes request, which bounds the wait — and
  only falls back to environment variables when the terminal cannot be asked (redirected,
  Windows, inside tmux), is already in raw mode (an app is running and reading stdin), or
  does not answer within `DefaultProbeTimeout` (1 s; only a terminal that answers nothing
  waits that long). That finds support in terminals no variable names, and stops
  reporting support for an inherited `KITTY_WINDOW_ID` over SSH. Call it before `App.Run`,
  as it already said; `Detect(TimeSpan.Zero)` or `FromEnvironment()` keep the old
  behaviour.
- `App.Run` gains a trailing optional parameter. Source-compatible; code compiled against
  0.4.0 must be rebuilt.

### Fixed

- A `Modal` with a body threw `ArgumentException` when laid out in a region under two
  cells wide or tall — a narrow or short window, or a small pane — because the dialog's
  2x2 minimum for its border was passed to `Math.Clamp` as a minimum above the maximum.
  The dialog now shrinks with the region.
- A lone Escape waited only microseconds (20 spin-waits) for the rest of a sequence, so
  under SSH or tmux a key such as ↑ that arrived in two reads was delivered as Escape, `[`,
  `A`. Escape now waits 50 ms, and a sequence already three characters long waits up to
  500 ms for its final byte.
- macOS: raw mode marshalled Linux's 60-byte `struct termios`, and macOS's is 72 bytes, so
  `tcgetattr` wrote past the end of the buffer. `termios` is now an opaque buffer that only
  libc reads and writes.
- Windows: mouse reports should now arrive. Without VT input the console delivers mouse
  activity as `MOUSE_EVENT` records, which the ReadKey loop skipped; with it they are the
  same SGR sequences as on Unix. Mouse capture also suspends Quick Edit, which otherwise
  turns a click into a text selection, and restores it afterwards. Reasoned from the
  console API, not yet tried on a real Windows console.
- Kitty graphics replies were decoded as keystrokes: `ESC _ G i=…;OK ESC \` reached the
  model as Alt+`_`, the characters `Gi=…;OK` and Alt+`\`, typing them into a focused
  `TextInput`. Replies are now recognised and kept from the model whatever sends them,
  every command sets `q=2` — the place delete (`a=d`) and continuation chunks did not,
  though whether a terminal answers those varies (Ghostty never answers a successful
  delete) — and the probe that `Detect()` sends is well formed: it declared `f=32` for PNG
  data and set `q=1`, which suppresses the very `OK` it was asking for.
- stdin was read for as long as the terminal object lived, including after `ExitRawMode`,
  where it would take keystrokes meant for whatever ran next; and a second `EnterRawMode`
  started a second reader. Each raw-mode session now has exactly one reader, retired by
  `ExitRawMode`.
- Robustness in the new decoder, found in review: a cursor position report
  (`CSI row ; col R`, sent when anything reads the cursor position) is dropped rather than
  decoded as a modified F3, and a bracketed paste whose end marker never arrives is ended
  after 3 s of silence instead of swallowing every later key.
- A Kitty image the terminal evicted was never sent again. Kitty and Ghostty keep uploaded
  images within a storage quota (320 MB) and delete the oldest past it — images without
  placements first, which is what `Cmd.Preload` leaves behind — while the frame tracking
  assumed everything it uploaded was still held, and re-placed it into nothing. Uploads
  and placements now set `q=1` (errors only, where they set `q=2`); a placement answered
  `ENOENT` makes the renderer forget the image, and the next frame uploads it in full. An
  image whose upload the terminal rejected is not retried, and recoveries are capped at
  three per image so a terminal that keeps failing cannot cost an upload every frame.
  Replies under tmux generally do not come back through it, so there the old behaviour
  stands.
- `IRawEscapePayload.Refresh` — the tmux renewal of a stationary image — had no test. It
  is now pinned in both directions: renewed once per frame inside tmux with the same
  placement id and no delete, and not renewed at all outside it.
- The widget render cache served cells that were not its widget's. A hit copied the
  widget's whole region out of the previous frame — including anything drawn over it
  afterwards — so closing a `Modal` (or any `ZStack` layer) above a widget the model keeps
  between frames left the modal on screen. A hit also dropped what the widget's render had
  sent outside the cell buffer: the focused input's cursor disappeared, and its images
  were deleted. The cache now stamps every write, replays only the cells the widget drew
  itself, refuses a widget anything drew over, and replays its cursor and raw payloads.
- Non-ASCII text in a widget whose style sets padding, width or height was padded once per
  glyph: `TextBlock("café", padded)` drew `c  a  f`. Cells are now styled without the
  block transforms, which belong to the widget.
- Control characters in text reached the terminal. A `\r` from CRLF line endings returned
  the cursor to column 0 and the blanks after it erased the line; a tab jumped to the next
  tab stop and shifted the rest of the row; an `ESC` (or a C1 control) in untrusted text
  could send any escape sequence — set the title, write the clipboard. They are now
  dropped, a tab drawn as one blank, and `TextUtils` measures them the same way (`"ab\r"`
  was 3 columns wide in the ASCII fast paths).
- Writing over one half of a wide glyph left the other half in the buffer while the
  terminal erased it, so every later cell on the row was emitted one column off — a
  `Modal` over CJK text shifted the rest of the line right.
- Text past a widget's region was drawn over its neighbours: `SubRenderContext` checked
  only where a write started. Writes are now clipped to the region (intersected with
  every enclosing one), and a wide glyph cut by an edge is drawn as a blank.
- `SizeConstraint.Min` and `Max` over a `Flex` inner did not bound the flex share: `Min`
  made the child a fixed child of its minimum (`Min(10, Flex(1))` beside `Flex(1)` came out
  10/90, not 50/50) and `Max` was ignored. They now clamp the share, flexbox-style —
  children pushed to a bound are frozen there and the rest share the remainder — and an
  `Auto` container measuring such a child across its axis gets the bounded size.
- `Container(scrollable: true)` did not scroll. Children were laid out as if it did not
  scroll — squeezed into the viewport, or, when fixed and too long, making layout throw
  `LayoutConstraintException` — and then shifted by the offset, so there was little or
  nothing to scroll to. A child half out of view drew its top half in the space left, and
  hit-testing let a child scrolled out of view take clicks meant for the widget its region
  now overlapped. Children now keep their own sizes (`Auto` measured without an along-axis
  limit), render at their full region clipped to the viewport, `ScrollOffset` is clamped
  to the content, and only the visible part of a scrolled child answers a click
  (`ResolvedLayout.GetVisibleRegion`).

- `TextInput` and `TextArea` did not scroll sideways: text was cut at the box's width and
  the cursor pinned to its edge, so typing past the width went in unseen (and
  `TextInput`'s cursor could sit one column outside its box). Both now scroll to keep the
  cursor in view — `TextArea` shifting every line by the same columns, as an editor does.
  The offset is a pure function of the cursor column and the width, so no state is added.
- A `Modal` without a backdrop left its dialog box transparent: the screen beneath showed
  through every cell the body did not draw. The box is now filled first.
- Clicking a `Modal` focused the widget beneath it — on its border, its blank interior,
  or anywhere on its backdrop. Hit-testing now searches the topmost layer first and stops
  at a layer that covers the point.
- `List` and `Table` drew no rows when `ScrollOffset` was past the end — a list filtered
  down under its offset went blank. The offset is clamped when drawn, as `ListState`
  clamps it once it knows the viewport.
- `ProgressBar` narrower than its percentage label wrote the label past its region; it
  now draws the bar alone. `Spinner` cut its label by chars, not columns, so a wide label
  overflowed.

### Performance

- Non-ASCII cells in the Basic Multilingual Plane use the per-char style cache, and
  wrapping no longer allocates a string per rune: a steady frame of 20 CJK/accented
  `TextBlock`s allocates ~14 KB instead of ~62 KB, the half-block image fallback 8 KB
  instead of 29 KB (`PixelHalfBlockBenchmarks`, 18 rows).
- `Container.Render` reads its children's regions from the layout pass instead of solving
  again, so an `Auto` child is measured once per frame, not twice — or once per level of
  `Auto` nesting on top of that — and the solver's per-container array is gone. A
  container the layout did not place (one built inside another widget's `Render`), or a
  tree that holds one widget instance twice, still solves for itself.
- A resize was drawn in full the moment it was handled, and a terminal reports each one
  twice (its `Resized` event and a `ResizeInputEvent`), so dragging a window edge redrew
  the screen twice per step. A run of resizes is now drawn once, before the next other
  message or when the queue drains: 60 resize steps went from 120 frames to a handful.
- The style caches were unbounded: a gradient or a half-block image left every colour
  pair it ever drew cached for the life of the process. They are now emptied past 16,384
  (sequences) and 65,536 (cells) entries. They are also keyed by the colours themselves
  rather than their hash codes, which two colours could share.
- Background fills (`List`, `Table`, `TextArea`, `Tabs`, `Checkbox`, `Container`, `Modal`)
  use shared blank strings (`TextUtils.Spaces`) instead of allocating a row per frame.

## [0.4.0]

### Added

- `HorizontalShelf` — a paged, virtualised strip of cover art, sized for poster
  rows that are wider than the terminal.
- `SizeConstraint.Auto` now sizes to content for widgets that implement the new
  `IMeasurable`. Widgets that do not implement it keep the previous meaning
  (flex weight 1), so existing layouts are unmoved.
- `TerminalCapabilities.InsideTmux` — whether the host is a tmux session, which decides
  DCS passthrough wrapping and per-frame placement renewal. `Detect()` fills it from
  `TMUX`/`TERM` as before; the point is that a caller can now state it. A payload built
  without capabilities still probes the environment, so nothing changes for one.
- `IRawEscapePayload.Place` — re-position content the terminal already holds, for a
  payload that moved between frames. Defaults to `Encode`, so existing implementations
  keep working; override it when the protocol can reposition without re-transmitting.
- `KeyPattern.OfChar(char)` — match a binding against the character the terminal
  produced rather than a `ConsoleKey`, so printable bindings work on every keyboard
  layout. `?` was `WithShift(ConsoleKey.Oem2)`, which is that glyph's position on a US
  layout and nowhere else; it is now `OfChar('?')`. Case-sensitive letter bindings
  (`n` vs `N`) fall out of the same comparison. Shift stays a wildcard — it has already
  been consumed producing the glyph — while Ctrl and Alt must be absent, since
  Ctrl+letter arrives as a control character and Alt+key is a separate binding.
- `KeyMap.On(char, ...)` — bind a character directly, mirroring the `ConsoleKey`
  overloads.
- `ConsoleForge.Core.ListState` — selection and scroll as a pure value (`Count`,
  `SelectedIndex`, `ScrollOffset`, `ViewportHeight`) with `HandleKey`, `MoveUp/Down/To`,
  `WithCount`, `WithViewport` and a `VisibleRange` slice. It holds the item *count*, not
  the items, so it serves an array, a filtered view or virtualised pages alike. Because
  the viewport lives in the state, scroll is maintained on every move rather than being
  something a model remembers to recompute.
- `ConsoleForge.Core.TextAreaState` — multi-line editing as a pure value (`Lines`,
  `CursorRow`, `CursorCol`, `MaxLines`). Single-line edits delegate to `TextInputState`,
  so grapheme clusters, word jumps and kill-to-edge behave identically in both; this type
  owns only what crosses lines — Up/Down, Enter, and the joins at either edge.
- `ConsoleForge.Core.TextInputState` — a pure editing reducer (`Value`, `Cursor`,
  and the edit operations) usable without a `TextInput` widget.
- `IFocusable.FocusKey` — an optional, application-assigned identity for a focusable
  widget. Null (the default) means the widget is not a click-focus target, so nothing
  changes for applications that do not opt in.
- `FocusRequestedMsg` — raised when a left-click lands on a widget carrying a
  `FocusKey`. The framework hit-tests, because a model cannot; the model decides what,
  if anything, focus means.
- `FocusManager.CollectFocusKeys` — the focus keys in a tree, depth-first, skipping
  widgets without one.
- Pixel image rendering via the Kitty graphics protocol: `ImageWidget`,
  `RgbaImageData`, and `IRawEscapePayload` for escape sequences that bypass the
  cell buffer.

### Changed

- `TextAreaChangedMsg` and `ListSelectionChangedMsg` are `[Obsolete]`. Neither has been
  raised since widgets stopped emitting messages — `TextArea.Update` and `List.Update`
  return the next widget — but both still documented a dispatch that does not happen, and
  the Gallery carried a `case ListSelectionChangedMsg` arm that could never run. Same
  treatment `TextInputChangedMsg` and `CheckboxToggledMsg` already had.
- `TextArea` and `List` delegate to `TextAreaState` and `ListState`, so widget and reducer
  cannot drift. Both gain bindings they never had: `TextArea` picks up word jumps
  (`Ctrl+←/→`, `Ctrl+W`), kill-to-edge (`Ctrl+U`/`Ctrl+K`) and `Ctrl+A`/`Ctrl+E`, and its
  cursor now moves and deletes in grapheme clusters rather than UTF-16 units, so an emoji
  is no longer split in half. `List` picks up Home/End. `Ctrl+A` in a `TextArea` was
  previously ignored and now means start-of-line, matching `TextInput`.
- **Breaking:** `KeyPattern.Key` is `ConsoleKey?`. Null is a wildcard, matching how the
  modifier fields already behaved, which is what lets a pattern match on `Character`
  alone. Constructing a pattern is unchanged, since `ConsoleKey` widens implicitly, but
  code that reads or deconstructs `.Key` now gets a nullable. A consequence worth
  knowing: a pattern with no field set — `default(KeyPattern)` — matches every key
  event, which is a usable catch-all but will swallow all input if reached by accident.
- **Breaking:** focusable widgets moved to the `Update` API. `IFocusable.OnKeyEvent`
  is gone; input flows through the Elm path instead.
- **Breaking:** `IFocusable.HasFocus` is `init`-only. It was a mutable setter on
  record widgets, so focus could be changed after construction and the change
  participated in record equality. Every assignment in this repository was
  already an object initializer or a `with`, so call sites are unaffected unless
  they assigned after construction.
- **Breaking:** `FocusManager.GetNext` and `GetPrev` take and return a focus key rather
  than an `IFocusable`, so a model can drive Tab traversal from the key it already
  stores. They also step a plain key list, so widget-shaped concerns stay in
  `CollectFocusKeys`.
- **Breaking:** `Cmd.Debounce` and `Cmd.Throttle` take a key: `Cmd.Debounce(key,
  interval, fn)`. The window belongs to the key and is held by the running program,
  so a command built fresh in `Update` — the only way the Elm loop builds one — now
  rate-limits correctly. The previous overloads kept their state in the closure the
  factory returned, so they worked only if one command instance was stored and
  re-dispatched, and did nothing at all in normal use. Add a key to each call site;
  a per-item closure is safe, since the latest invocation under a key wins.
- **Breaking:** a suppressed `Debounce`/`Throttle` call now produces no message.
  It previously resolved to a `RedrawMsg` sentinel, which models had to recognise
  and discard, and which repainted the screen once per suppressed call.
- **Breaking:** `BatchMsg`, `BatchDispatchMsg` and `SequenceMsg` are `internal`.
  They carry `Cmd.Batch` and `Cmd.Sequence` results to the event loop, which unfolds
  them before the model runs, so a model never received one. Matching on them in an
  `Update` no longer compiles.
- `LayoutEngine` and `Container.Render` now share one layout solver, so the
  regions a container renders into match the ones layout resolved.
- Input is drawn one frame per batch rather than one frame per message. A burst
  of key auto-repeat now costs a single frame instead of one frame per keystroke.
- The benchmark mandate became a tiered performance policy — see the Performance
  section of `AGENTS.md`.

### Removed

- **Breaking:** `FocusIndexChangedMsg`, and the framework's Tab traversal along with it.
  `App` no longer intercepts Tab, tracks a focus index, or walks the tree on every Tab
  press — Tab arrives at the model as an ordinary `KeyMsg`, which is where every
  application was already handling it. The message had no consumers: the Gallery
  explicitly discarded it, documenting that letting a flat depth-first index drive its
  own two-pane focus "conflicts with ToggleFocusMsg and causes double-press issues."
  Focus now lives in the model, which is where it already lived in practice.

### Fixed

- The `TextArea` cursor was drawn at the wrong place on screen. Its column was computed
  relative to the widget's region but handed to the terminal as an absolute screen
  column, so a `TextArea` in a right-hand pane put its cursor over whatever sat on the
  left of the screen. The row was always right, which is why the symptom was purely
  horizontal.
- Both `TextArea` and `TextInput` placed the cursor by string index rather than by
  column. A wide glyph or an emoji is one index step and two columns, so the cursor
  drifted a column left of the text for each one before it. Newly visible in `TextArea`,
  whose cursor only started landing cleanly after grapheme clusters this release.
- `ViewDescriptor.From` reported an invisible cursor no matter what a focused widget
  asked for during `Render`, unlike `Renderer` on the live path. Nothing in the framework
  used it, but it made cursor placement untestable — which is why the two bugs above
  survived.
- Documentation: `Modal.ShowBackdrop` described itself as "a dark overlay" that "replaces
  background content", which reads as a translucent tint and is not what it does. The
  backdrop fills the modal's entire region with spaces, erasing whatever is beneath it —
  and since the modal's size constraints are flex and `ZStack` hands every layer the full
  region, that is normally the whole terminal, so a backdrop over a `ZStack` blanks the
  application behind the dialog. `Modal` and `ZStack` now both say so. `BackdropStyle`
  claimed "faint text": the fill writes spaces, so only its background colour is visible
  and the default's `Faint` does nothing. The flag's behaviour is unchanged; a dim that
  restyles the cells underneath rather than blanking them remains unimplemented.
- An image that moved vanished outside tmux. A payload present in the previous frame
  was re-placed through `Refresh`, which returns null when not inside tmux — correctly,
  because a payload that stayed put needs nothing and renewing one every frame is what
  made artwork flicker. But the frame builder had already emitted the delete for the
  region the payload just left, so outside tmux a scrolling shelf deleted each image and
  placed nothing. Motion and renewal are now separate: `IRawEscapePayload.Place` re-places
  a payload that moved (mandatory, and cheap — Kitty sends one `a=p`, never a re-upload),
  while `Refresh` keeps its narrower job of renewing a *stationary* placement against
  tmux's cursor drift. The behaviour was invisible to anyone running the test suite
  inside tmux, where the renewal happened to cover the moved case.
- Layout allocations are keyed by widget **identity**, not value. Widgets are
  records, so two structurally identical widgets in one tree collided in the
  allocation map and the second evicted the first, leaving the first reporting a
  region it did not occupy. Rendering never noticed; hit-testing did, and a
  duplicate widget could be entirely unclickable.
- Child commands returned by nested components are dispatched correctly.
- Debounce and throttle windows survive across command instances. Both factories
  held their state in the returned closure, so the documented usage — deciding to
  debounce inside `Update`, which builds a new command each call — silently never
  debounced. Storing one instance was no way out either: the captured function
  varies per item, and parking a mutable closure in the model breaks immutability.
- Character width now follows the Unicode `East_Asian_Width` table, fixing
  wide-glyph column drift.
- The widget render cache survives past the first composite. It had been serving
  one widget per frame across two releases, with pixel-identical output.
- Reused widgets are registered once per frame, not twice.
- Layout and render agree on overflow, which also stopped images flickering.
- Pixel graphics are removed on exit. They are not cells, so leaving the
  alternate screen did not take them with it, and under tmux they outlived the
  process.

### Performance

- Layout resolution reuses its allocation map across frames instead of building a
  new dictionary each time: 2,616 B → 0 B per resolve, ~2.55 KB off every
  steady-state frame. The renderer ping-pongs two buffers so the layout of the
  frame on screen stays readable while the next one resolves.
- Focus handling reads the rendered frame instead of calling `View()` again. A
  mouse click cost a full tree rebuild plus its own layout pass (~8.5 KB); a Tab
  keypress cost a tree rebuild (~5.9 KB). Both now read what is already on
  screen, and `View()` runs once per changed frame rather than twice per input
  message.

## [0.3.2] and earlier

Released before this changelog was kept; see the git history and the release
tags for those versions.
