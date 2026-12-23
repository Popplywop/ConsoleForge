# ConsoleForge

An Elm-architecture TUI framework for .NET 10. Immutable model → pure update → declarative view.

**Docs:** [popplywop.github.io/ConsoleForge](https://popplywop.github.io/ConsoleForge) &nbsp;|
**NuGet:** [ConsoleForge](https://www.nuget.org/packages/ConsoleForge) &nbsp;|
**SourceGen:** [ConsoleForge.SourceGen](https://www.nuget.org/packages/ConsoleForge.SourceGen)

![The Gallery sample: a styles page with an animated gradient, a table switching between themes, and a modal dialog](https://raw.githubusercontent.com/Popplywop/ConsoleForge/main/docs/images/demo.gif)

Built for developers who want the predictability of Bubble Tea in C#: no mutable widget state, no hidden side effects, and a render pipeline that only touches the cells that actually changed.

## Quick Start

```bash
dotnet add package ConsoleForge
```

Or start a new app from the template:

```bash
dotnet new install ConsoleForge.Templates
dotnet new consoleforge -n MyApp
```

<!-- doccheck: program -->
```csharp
using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Widgets;

await App.Run(new HelloModel(), theme: Theme.Dark);

sealed record HelloModel(int Count = 0) : Model
{
    public override Step Update(IMsg msg) => msg switch
    {
        KeyMsg { Key: ConsoleKey.UpArrow }   => this with { Count = Count + 1 },
        KeyMsg { Key: ConsoleKey.DownArrow } => this with { Count = Count - 1 },
        KeyMsg { Key: ConsoleKey.Q }         => (this, Cmd.Quit()),
        _ => this,
    };

    public override IWidget View() =>
        new BorderBox("ConsoleForge",
            body: new Container(Axis.Vertical, [
                new TextBlock($"Count: {Count}"),
                new TextBlock("↑↓ to change, Q to quit",
                    style: Style.Default.Faint(true)),
            ]));
}
```

## Features

- **Elm loop** — `Init` → `Update` → `View`. Your model is an immutable record. `Update` returns a new copy — on a `Model` record, just `this with { … }`. `View` is pure.
- **21 built-in widgets** — TextBlock, TextInput, TextArea, List, Table, Tree, Checkbox, Button, Tabs, ProgressBar, Spinner, BorderBox, Container, Modal, ZStack, Center, Popup, ImageWidget, HorizontalShelf, HelpBar, CommandPalette
- **Inline mode** — `Viewport.Inline()` draws a few rows under the shell prompt instead of taking the screen, sized to content, and `Cmd.Println` prints permanent lines above them.
- **6 named themes** — Dark, Light, Dracula, Nord, Monokai, Tokyo Night. Switch at runtime with one message.
- **Mouse support** — SGR 1006 extended mouse tracking. Click-to-focus, scroll wheel, button/motion events.
- **Keyboard input decoded by the framework** — modified keys (Ctrl+PageUp, Shift+F5, …), the Kitty keyboard protocol where the terminal offers it (instant Escape, Ctrl+Enter, Shift+Enter, Ctrl+I distinct from Tab), and opt-in bracketed paste. Replies the terminal sends to queries never reach your model as keystrokes.
- **Unicode-aware layout** — CJK, emoji, and full-width characters render at correct column widths, from a table generated out of the Unicode Character Database.
- **Inline images** — `ImageWidget` draws PNGs through the Kitty graphics protocol where the terminal supports it, and falls back to half-block cells with 24-bit colour everywhere else.
- **Composable sub-programs** — `IComponent` / `IComponent<TResult>` for self-contained pages with own state, keymaps, and lifecycle.
- **Declarative keybindings** — `KeyMap` + `KeyPattern` replace giant switch statements. Composable, context-aware, and layout-independent for printable keys via `KeyPattern.OfChar`.
- **Virtualized scrolling** — List, Table and Tree render only visible rows. 1,000 items costs the same as 20.
- **Double-buffered renderer** — Cell-level diff with per-widget dirty tracking. Only changed cells hit the terminal.
- **Margin & padding** — `Style.Padding(1)` and `Style.Margin(1)` enforced by the layout engine.
- **Content-aware layout** — `SizeConstraint.Auto` sizes to content through `IMeasurable`; `Fixed`, `Flex`, `Percent` and `Ratio` cover the rest.
- **Pure state reducers** — `TextInputState`, `TextAreaState`, `VimState`, `ListState`, `TableState`, `TreeState`, `FocusState`: editing (Vim keys included), cursor movement, selection and focus as values in your model, not stateful sub-widgets. The widgets delegate to them, so the two cannot drift.
- **Spring animation** — `Spring` is a damped spring as a pure value: `Step(dt)` solves it exactly, so any frame time is stable, and a `Sub.Interval` runs only while it is not settled.
- **Async commands** — `Cmd.Run`, `Cmd.Batch`, `Cmd.Sequence`, `Cmd.Tick`, and `Cmd.Debounce` / `Cmd.Throttle`, which rate-limit by key so a cmd built fresh in `Update` still coalesces.
- **Subscriptions** — `Sub.Interval`, `Sub.FromAsyncEnumerable`, `Sub.FromObservable` for continuous data streams.

## Hot Reload

Run the app under `dotnet watch` and edits to `View`, `Update` or a widget's `Render` body show up in the
running terminal without a restart. The model is kept: ConsoleForge hooks .NET's metadata-update
handler, and when an edit is applied every running `App` redraws `View(model)` with the model it
already holds. No code in your app is needed.

```bash
dotnet watch run
```

Only edits the runtime can apply in place keep the model. A "rude edit" — a new record field, a
changed type, a changed signature — makes `dotnet watch` restart the process, and the model starts over.
Outside `dotnet watch` the handler never fires. `dotnet watch` prints a "changes applied" line into
the same terminal; the app draws its frame again a second later to cover it, or run
`dotnet watch --quiet run` to keep that line out.

## Widgets

| Widget | Description |
|--------|-------------|
| `TextBlock` | Text display with word-wrap. Supports `\n`, padding, alignment, and styled spans (`StyledText`). |
| `TextInput` | Single-line input with cursor, word jumps, and grapheme-aware editing. Delegates to `TextInputState`. `MaskChar` draws a password field. |
| `TextArea` | Multi-line editor with cursor navigation, line splitting, and scroll. Delegates to `TextAreaState`. `LineNumbers` and `GutterMarkers` add a gutter. |
| `List` | Scrollable list with selection highlight. Virtualized — only visible rows render. Delegates to `ListState`. |
| `Table` | Columnar data with headers, selection, separators. Virtualized scrolling, sideways too: a cell cursor and columns sized to content. Built from a `TableState`. |
| `Tree` | Expandable nodes with indent guides, icons and a right-aligned detail column. Children can load lazily. Built from a `TreeState`. |
| `Checkbox` | Toggle `[✓] Label` / `[ ] Label`. Customizable indicator characters. |
| `Button` | `[ Label ]` carrying the message it sends. Enter or Space returns it as a command. |
| `Tabs` | Tab bar + body content. Left/Right arrows, number keys 1–9. |
| `ProgressBar` | Horizontal fill bar with optional percentage label. |
| `Spinner` | Animated spinner with braille, ASCII, and arc frame sets. |
| `HelpBar` | One-line key help (`q quit · esc back`) rendered from `KeyBinding`s. |
| `CommandPalette` | Searchable list of what a `KeyMap` does, drawn from a `CommandPaletteState` in your model. Usually inside a `Modal`. |
| `BorderBox` | Bordered box with a title, a right-aligned title and a footer in its edges, optionally styled and padded. 6 border styles: Normal, Rounded, Thick, Double, ASCII, Hidden. |
| `Container` | Flex layout along horizontal or vertical axis. Supports scrolling. |
| `Modal` | Centered dialog overlay, with an optional dimmed or blanked backdrop. Compose with `ZStack` for layered UIs. |
| `Center` | Centres one child at a size you give or the one it asks for. |
| `Popup` | Draws one child over everything, below an anchor cell (flipping above, shifting left, clamped to the screen). Anchor it to a keyed widget, and to a line and column of a `TextArea`'s text, for autocomplete. Takes no focus. |
| `ZStack` | Renders layers back-to-front. The foundation for overlays and modals. |
| `ImageWidget` | Inline image. Kitty graphics protocol when available, half-block cells otherwise. |
| `HorizontalShelf` | Paged, virtualized strip of cover art for rows wider than the terminal. |

## Themes

Six built-in themes with background colours, accent styles, and semantic colour slots:

```csharp
await App.Run(model, theme: Theme.Dracula);
```

| Theme | Background | Accent | Focus |
|-------|-----------|--------|-------|
| `Theme.Dark` | `#1C1C1C` | Teal | Gold |
| `Theme.Light` | `#F0F0F0` | Blue | Red |
| `Theme.Dracula` | `#282A36` | Purple | Cyan |
| `Theme.Nord` | `#2E3440` | Teal | Green |
| `Theme.Monokai` | `#272822` | Green | Yellow |
| `Theme.TokyoNight` | `#1A1B26` | Blue | Orange |

A theme also carries Vim-style highlight backgrounds, `SelectionStyle`, `SearchMatchStyle`,
`CurrentSearchMatchStyle`, `CursorLineStyle`, `SelectedRowStyle`, `SelectedRowInactiveStyle` and
`SelectedCellStyle`, which keep each character's own colour; under 256 colours they fall back to
reverse video. `theme.ResolveSelectedRow(active, profile)` and its siblings return what a widget
draws at a colour profile, for rows an app draws itself. See
[Widgets](docs/widgets.md#selection-matches-and-the-cursor-line).

`Theme.Adaptive` follows the terminal instead of painting a background; see [Light and dark terminals](#light-and-dark-terminals).

Switch at runtime:

```csharp
// In Update:
return (this with { ThemeIdx = next }, Cmd.Msg(new ThemeChangedMsg(newTheme)));
```

Access theme colours with extension methods:

```csharp
theme.Accent()       // IColor? — border brand colour
theme.AccentStyle()  // Style — accent as foreground, bold-ready
theme.MutedStyle()   // Style — dim secondary text
theme.Success()      // Style — green/equivalent
theme.Warning()      // Style — yellow/equivalent
theme.Error()        // Style — red/equivalent
theme.Bg()           // IColor? — background from BaseStyle
theme.BgStyle()      // Style — background only
```

## Layout

Children declare `Width` and `Height` as `SizeConstraint`:

```csharp
SizeConstraint.Fixed(24)        // exact columns/rows
SizeConstraint.Flex(1)          // proportional share of free space
SizeConstraint.Percent(30)      // 30% of the container's whole extent
SizeConstraint.Ratio(1, 3)      // a third of the container's whole extent
SizeConstraint.Auto             // shrink to content
SizeConstraint.Min(10, inner)   // minimum bound
SizeConstraint.Max(40, inner)   // maximum bound
```

`Min` and `Max` bound whatever they wrap: `Max(40, Auto)` is content capped at 40, and
`Max(40, Flex(1))` is a flex share capped at 40, with the other flex children taking the
rest.

A `Container` created with `scrollable: true` lets its children overflow along its axis
instead of squeezing them in: each keeps its own size (`Auto` children are measured
without a limit along that axis), and `ScrollOffset` picks the part in view. The offset is
clamped to the content, so a model can add to it without knowing how long the content is.

`Gap` leaves empty cells between neighbouring children, and `Justify` places whatever space
the children leave unclaimed — `Start`, `End`, `Center`, `SpaceBetween` or `SpaceAround`:

```csharp
new Container(Axis.Vertical, [body, help]) { Justify = Justify.SpaceBetween }  // help at the bottom
```

`Auto` asks the widget how much room its content wants, via `IMeasurable`:

```csharp
public interface IMeasurable : IWidget
{
    Size Measure(int availableWidth, int availableHeight);
}
```

`TextBlock`, `Spinner`, `Container`, `BorderBox`, and `ZStack` implement it — a one-line
`TextBlock` is one row, a `Container` sums its children along its axis. Implement it on your
own widgets to make `Auto` work for them; a widget that doesn't gets flex weight 1, the older
behaviour. `Measure` runs during layout, so it must be pure and cheap, and must never ask for
more than it was offered.

Two edges worth knowing: a flex child contributes nothing along the stacking axis (flex fills
leftovers, which is not a content size), so an `Auto` container of only flex children collapses
— give that container a `Fixed` or `Flex` size. The same goes for any `Auto` box around a flex
child in a scrollable `Container`, along the axis that scrolls. And `Min`/`Max` fold over the measurement, so
`Max(10, Auto)` is a content size capped at 10.

`Container` runs a two-pass layout: fixed, `Percent` and `Ratio` children first, then flex children share the remainder. Supports padding and margin:

```csharp
new Container(Axis.Horizontal,
    style: Style.Default.Padding(1),          // insets child region
    children: [
        new TextBlock("A") { Style = Style.Default.Margin(0, 1, 0, 1) },  // spacing around widget
        new TextBlock("B"),
    ]);
```

## Styling

`Style` is an immutable value type. All methods return a new `Style`:

```csharp
Style.Default
    .Foreground(Color.FromHex("#FF5733"))
    .Background(Color.Blue)
    .Bold()
    .Italic()
    .Underline()
    .Padding(1, 2)
    .Border(Borders.Rounded)
    .BorderForeground(Color.Cyan)
```

Styles inherit from the active theme when properties are unset — set only what you need.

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

To style part of a text, give a `TextBlock` a `StyledText` instead of a string. It wraps as
one text, and each span inherits what its style leaves unset from the block:

```csharp
var bold = Style.Default.Bold();
new TextBlock(StyledText.Of("Saved ", new StyledSpan("3", bold), " files"));
```

`List.StyledItems` and `Table.StyledRows` take styled text the same way, and a span keeps the
selected row's highlight. `TextBlock { Wrap = false }` keeps each line on one row, cutting one
too wide with `Ellipsis` (`"…"` by default). `WordWrap = true` wraps at spaces rather than
mid-word.

`TextArea.StyledLines` does the same for an editor, for syntax highlighting. The widget never
tokenizes: the model does that in `Update` over the whole text, so a block comment or a string
across lines is seen whole, and keeps the result. `StyledText.Lines` cuts spans given as
offsets into the text into one `StyledText` per line; the selection, search matches
(`TextArea.Highlights`) and cursor line (`HighlightCursorLine`) draw over the colours as theme
backgrounds that keep each span's foreground. A line whose styled text differs from `Lines[i]` (a list not yet
refreshed after an edit) is drawn plain.

```csharp
var keyword = Style.Default.Foreground(Color.Cyan).Bold();
string text = string.Join('\n', Lines);
var spans = new List<(int Start, int Length, Style Style)> { (0, 6, keyword) }; // from your tokenizer
new TextArea(Lines) { StyledLines = StyledText.Lines(text, spans) };
```

`TextArea.LineNumbers` adds a gutter with each line's number (lines scrolled off the top keep
theirs), and `GutterMarkers`, a map from line index to a one-column `StyledText`, puts a
breakpoint or error mark beside chosen lines. The gutter takes `GutterWidth` columns off the
left; the cursor, sideways scroll and selection work in the rest. `TextInput.MaskChar` draws a
password field: one mask character per grapheme, with the real text still in `Value`. The widget
never copies to the clipboard, so leave Ctrl+C unbound (and cut with `DeleteSelection()`) on a
masked field.

```csharp
new TextInput(Password, "password") { MaskChar = '*' };
new TextArea(Lines) { LineNumbers = true, GutterMarkers = new Dictionary<int, StyledText> { [3] = StyledText.Of("!") } };
```

## Mouse Support

```csharp
await App.Run(model, theme: Theme.Dark, enableMouse: true);
```

- **Click-to-focus** — give a widget a `FocusKey`, and a left-click on it sends
  `FocusRequestedMsg(key)` to your model. The framework hit-tests; your model decides
  what focus means. A widget without a key is not a click-focus target. (The same key
  also gets you `RegionChangedMsg` — where the widget ended up — with or without a mouse.)
- **Scroll wheel** — `MouseMsg` with `MouseButton.ScrollUp` / `ScrollDown`
- **Button events** — press, release, motion tracking via `MouseMsg`

Handle in your model:

```csharp
case MouseMsg { Button: MouseButton.ScrollDown } => // scroll handler
```

## Keyboard and Paste

Input is read as raw bytes and decoded by ConsoleForge on every platform, so the same
`KeyMsg` arrives for the same key on Linux, macOS and Windows, including modified keys
such as Ctrl+PageUp or Shift+F5. Where the terminal supports the
[Kitty keyboard protocol](https://sw.kovidgoyal.net/kitty/keyboard-protocol/) (Kitty,
Ghostty, foot, Alacritty, WezTerm with `enable_kitty_keyboard`, …) it is turned on automatically: Escape arrives
without a timeout, and chords legacy terminals cannot express — Ctrl+Enter, Shift+Enter,
Ctrl+Tab, Ctrl+I as distinct from Tab — arrive as ordinary `KeyMsg`s with the right
modifiers. Everywhere else the legacy encodings are decoded as before. To opt out, pass
your own terminal — and dispose it, since `App.Run` only restores a terminal it created:

```csharp
using var terminal = new AnsiTerminal { KittyKeyboard = false };
await App.Run(model, terminal);
```

Bracketed paste is opt-in, because your model has to handle the message:

```csharp
await App.Run(model, enableBracketedPaste: true);

// In Update — one message for the whole paste, so a pasted newline cannot press Enter:
case PasteMsg paste => (this with { Input = Input.Insert(paste.Text) }, null),
```

## Filtering Messages

`App.Run` takes an optional `filter` that sees every message before `Update` does. Return the
message to pass it on, another message to replace it, or null to drop it. A dropped message causes
no `Update`, no command and no redraw. `QuitMsg` goes through it too, so a quit can be held back
until the user confirms:

```csharp
await App.Run(model, filter: (m, msg) =>
    msg is QuitMsg && ((Editor)m).Dirty ? new ConfirmQuitMsg() : msg);
```

The filter must be pure: it receives the model and cannot change it. A replacement is not filtered
again. Messages the loop handles itself (batch and sequence dispatch, debounce and throttle,
`Cmd.Exec`, `Cmd.Suspend`) are not shown to it; the messages a batch delivers are. The app still
ends when the terminal's input closes, and still resizes when the window does, whatever the filter
does with `InputClosedMsg` and `WindowResizeMsg`.

## Inline Mode

By default an app takes the whole terminal on the alternate screen. A CLI that shows a
progress view, a prompt or a picker can instead draw a few rows under the shell prompt:

```csharp
await App.Run(model, viewport: Viewport.Inline());          // as tall as the view measures
await App.Run(model, viewport: Viewport.Inline(height: 3)); // always three rows
await App.Run(model, viewport: Viewport.Inline(clearOnExit: true)); // leave nothing behind
```

The last frame stays in the terminal's scrollback when the app ends. `Cmd.Println` prints
permanent lines above the viewport, which stays below them:

```csharp
return (this with { Done = Done + 1 }, Cmd.Println($"✓ {step}"));
```

Inline, mouse tracking is unavailable and a Kitty graphics image is not drawn, since both
need the viewport's screen row. Images still draw in half-block cells: give `ImageWidget`
RGBA data and capabilities without Kitty, such as `null`, when running inline. `Cmd.Println` does nothing on
the alternate screen, so the same model can run either way.

## Logging From a Running App

Standard output belongs to the renderer, so a `Console.WriteLine` from a running app
corrupts the frame. `TraceLog.ToFile` sends `System.Diagnostics.Trace` output to a file
instead, which you can follow from a second terminal with `tail -f app.log`:

```csharp
using var log = TraceLog.ToFile("app.log");
Trace.WriteLine("starting");
Trace.TraceWarning("no config found, using defaults");
await App.Run(model);
```

Each line starts with the local time, and with the level for `TraceInformation`,
`TraceWarning` and `TraceError`. The file is appended to, created if missing (its
directory is not), and every line is flushed as it is written. A path that cannot be
opened throws from `ToFile`; a write that fails later is dropped, so logging never ends
the app. Disposing the handle stops the logging and closes the file.

An app that logs through `Microsoft.Extensions.Logging` does the same with a file
provider of its own, since nothing in ConsoleForge writes log output.

## Inspecting a Running App

Start any ConsoleForge app with `CONSOLEFORGE_INSPECT=1` in its environment and F12 toggles
an inspector overlay, with no change to the app:

```bash
CONSOLEFORGE_INSPECT=1 dotnet run
```

The overlay draws, over the app's own frame, a corner marker and a label for every widget
region (`┌TextInput 40x1 #name (+1)`: type, width x height, the `FocusKey` when it has one, and
how many enclosing widgets share that corner),
and a panel along the bottom edge with the last ten messages that reached `Update`. Each
line names the message type and the model properties that message changed (compared on the
model's public top-level properties), or `(no change)`.

The inspector is read-only. It sends nothing to `Update` and never touches the model. While
it is enabled F12 is consumed by the framework, so `Update` never sees it; without the
variable, F12 reaches the app as any key does. The variable is read once, when `App.Run`
starts, and only the exact value `1` turns it on. An app that does not enable it pays
nothing: no reflection and no allocation per frame.

## Running Over SSH or a Pseudo-Terminal

`AnsiTerminal` normally drives the process console. Give it streams instead and the same
app runs on any byte channel — an SSH session, a pty, a test harness — with the same
UTF-8 output and the same input decoding (keys, mouse, paste, terminal replies):

```csharp
// channel: a Stream to the remote terminal; (cols, rows) and remoteTerm from the pty
// request, remoteColorTerm from the client's env request (often not sent).
var terminal = new AnsiTerminal(new AnsiTerminalOptions
{
    Output  = channel,
    Input   = channel,
    GetSize = () => new Size(cols, rows),
    // What the client's terminal can show. Left null, it is 16 colours.
    ColorProfile = ColorProfiles.FromEnvironment(remoteTerm, remoteColorTerm),
    // OwnsRawMode = false (the default): the client's terminal is already raw,
    // and this process's own console is left alone.
});

// On a window-change request: update what GetSize returns, then
terminal.NotifyResize(cols, rows);

using (terminal) await App.Run(model, terminal);
```

`Dispose` stops reading `Input` and returns once the input thread has ended, even if a
read is blocked; it disposes neither stream.

Colours come from `ColorProfile`, never from this process's `COLORTERM` and `TERM`, which
describe the server rather than the client's terminal. `ColorProfiles.FromEnvironment`
applies the same rule `App` uses for the console to whatever the client reported; with no
profile the terminal draws 16 colours, which almost every terminal shows. Any `ITerminal`
can state its own profile the same way, through `ITerminal.ColorProfile`; null, the
default, leaves `App` to read the local environment.

[`samples/ConsoleForge.SocketServer`](samples/ConsoleForge.SocketServer/) puts this
together: it serves the Gallery over TCP on loopback, one `AnsiTerminal` and `App.Run` per
connection, with the client's `TERM`, `COLORTERM` and size sent in a first line.

To find out whether the remote terminal draws Kitty graphics, ask it, after creating the
terminal and before `App.Run`:

```csharp
// What the host knows and the terminal won't say: tmux, for instance.
// remoteTerm: the TERM value from the pty request.
var fallback = new TerminalCapabilities { InsideTmux = remoteTerm.StartsWith("tmux") };
var caps = TerminalCapabilities.Detect(terminal, fallback);
```

The query goes out on `Output` and the answer comes back on `Input`; this process's
environment is never read. A peer that does not answer within
`TerminalCapabilities.DefaultProbeTimeout` leaves `fallback` standing, and an answer that
arrives later is dropped as a reply, not read as keys. Calling it once raw mode is on
throws, since the input loop owns `Input` by then.

## KeyMap — Declarative Keybindings

Replace switch statements with composable, context-aware binding maps:

```csharp
static readonly KeyMap SidebarKeys = new KeyMap()
    .On(ConsoleKey.UpArrow,   () => new NavUpMsg())
    .On(ConsoleKey.DownArrow, () => new NavDownMsg())
    .On(ConsoleKey.Enter,     () => new SelectMsg())
    .On(ConsoleKey.Escape,    Cmd.Quit())
    .On('?',                  () => new ShowHelpMsg())
    .On(KeyPattern.WithCtrl(ConsoleKey.C), Cmd.Quit())
    .OnScroll(m => m.Button == MouseButton.ScrollUp
        ? new NavUpMsg() : new NavDownMsg());

// In Update:
if (SidebarKeys.Command(msg) is { } cmd) return (this, cmd);
if (SidebarKeys.Handle(msg) is { } action) msg = action;
```

A key bound to a message is renamed to that message, which the rest of `Update` handles. A key
bound to a command, such as `Cmd.Quit()`, is not a message: `Command` returns the command for it,
and `Update` returns it unchanged. Mapping a key to `new QuitMsg()` would not quit — `Handle`
only renames the message inside `Update`, and the loop never sees it.

`KeyPattern` matches a key two ways. `Of(key)`, `WithCtrl(key)`, `WithAlt(key)`, `WithShift(key)` and `Plain(key)` match a `ConsoleKey` with the named modifiers — the right choice for keys that produce no character, such as arrows, Enter, Tab and function keys.

`OfChar(char)` matches the character the terminal produced, which is what printable bindings want, because it does not assume a keyboard layout. `?` sits on `Shift+Oem2` on a US layout and somewhere else entirely on a German or French one, but it is `'?'` on all of them:

```csharp
.On('?', () => new ShowHelpMsg())          // shorthand for KeyPattern.OfChar('?')
.On(KeyPattern.OfChar('N'), () => ...)     // capital N only — case-sensitive
```

Shift stays a wildcard for a character pattern, since it has already been consumed producing the glyph; Ctrl and Alt must be absent, because `Ctrl+letter` arrives as a control character and `Alt+key` is a separate binding. Every `KeyPattern` field is optional and null means "don't care", so `default(KeyPattern)` matches every key — useful as a trailing catch-all, and worth avoiding by accident.

Compose maps: `globalKeys.Merge(pageKeys)` — first map takes priority.

### Help that cannot drift

A `KeyBinding` carries its patterns and the help text that describes them, so the keys a map
handles and the keys a `HelpBar` lists are one value:

```csharp
static readonly KeyBinding Quit = new("q", "quit", KeyPattern.OfChar('q'), KeyPattern.WithCtrl(ConsoleKey.C));
static readonly KeyBinding Save = new("ctrl+s", "save", KeyPattern.WithCtrl(ConsoleKey.S));

// Enabled is part of the value: derive it from the model instead of toggling it.
KeyMap Keys => new KeyMap()
    .On(Quit, Cmd.Quit())
    .On(Save with { Enabled = IsDirty }, () => new SaveMsg());

// Update:  if (Keys.Command(msg) is { } cmd) return (this, cmd);
//          if (Keys.Handle(msg) is { } action) msg = action;
// View:    new HelpBar(Keys.Bindings)        →  q quit · ctrl+s save
```

A disabled binding matches nothing and is left out of help. What does not fit the width is
dropped from the end and replaced by `…`.

### Command palette

`CommandPaletteState.From(keys)` lists the enabled, described bindings of a `KeyMap`; the model
holds it as a `CommandPaletteState?`, opens it on a key such as Ctrl+P, and draws it with
`CommandPalette` in a `Modal`. `Handle(KeyMsg)` returns `(Next, Cmd)`: typing narrows the list
(every word must appear, case-insensitively, in the description or key label), Up/Down move the
highlight, Enter closes with the command the key would have run, Escape closes with none.

```csharp
if (Palette is { } palette && msg is KeyMsg k)
{
    var (next, cmd) = palette.Handle(k);       // next is null once it has closed
    return (this with { Palette = next }, cmd);
}
```

See [Keyboard](docs/keyboard.md#a-command-palette) for a complete model.

## IComponent — Sub-Programs

Self-contained pages with own state, keybindings, and view. The Bubble Tea `tea.Model`-per-page pattern:

```csharp
// Pages/CounterPage.cs
sealed record CounterPage(int Count = 0) : IComponent
{
    static readonly KeyMap Keys = new KeyMap()
        .On(ConsoleKey.UpArrow,   () => new IncrMsg())
        .On(ConsoleKey.DownArrow, () => new DecrMsg());

    public Step Update(IMsg msg)
    {
        if (Keys.Handle(msg) is { } action) msg = action;
        return msg switch
        {
            IncrMsg => (this with { Count = Count + 1 }, null),
            DecrMsg => (this with { Count = Count - 1 }, null),
            _       => (this, null),
        };
    }

    public IWidget View() => new TextBlock($"Count: {Count}");
}
```

Embed in a parent model:

```csharp
record AppModel(CounterPage Counter) : IModel
{
    public Step Update(IMsg msg)
    {
        var (next, cmd) = Component.Delegate(Counter, msg);
        return (this with { Counter = next! }, cmd);
    }
    public IWidget View() => Counter.View();
}
```

For components that return results (file pickers, confirm dialogs):

```csharp
sealed record FilePicker(string? Result = null) : IComponent<string>
{
    string IComponent<string>.Result => Result!;
    // ... Update sets Result when user picks a file
}

// Parent checks completion:
var (next, cmd) = Component.Delegate(picker, msg);
if (next.IsCompleted())
    return (this with { Picker = null, ChosenFile = next.Result }, cmd);
```

## State Reducers — `TextInputState`, `TextAreaState`, `VimState`, `ListState`, `TableState`, `TreeState`, `FocusState`

Editing and selection rules as pure values, so a model owns its state and never needs a
stateful sub-program to manage it. Each widget delegates to its reducer, so storing the
widget and storing the state behave identically — they cannot drift:

### `TextInputState` — single-line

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

`HandleKey` covers insert, Backspace/Delete, Left/Right, `Ctrl+←`/`Ctrl+→` word jumps,
`Home`/`End` (and `Ctrl+A`/`Ctrl+E`), `Ctrl+W` delete-word, and `Ctrl+U`/`Ctrl+K`
kill-to-edge. `Insert(text)` handles paste. It returns the same instance when a key
changes nothing, so `ReferenceEquals` tells you whether to do more work.

Shift plus any movement key selects (`SelectionAnchor`, `SelectionStart`, `SelectionEnd`,
`SelectedText`); plain movement drops the selection, and typing, `Insert`, Backspace and
Delete replace or delete it. `SelectAll()`, `Copy()` and `Cut()` are methods, not key
bindings — `HandleKey` ignores Ctrl+C/Ctrl+X/Ctrl+V — and `Copy()`/`Cut()` return the next
state plus a `Cmd.SetClipboard` for the selected text (no command when nothing is selected).
`var (state, cmd) = Filter.Copy();`, then return `cmd` from `Update`; see
[docs/state-reducers.md](docs/state-reducers.md) for a full binding.

Both text reducers undo: Ctrl+Z is `Undo()`, Ctrl+Y and Ctrl+Shift+Z are `Redo()`, handled by
`HandleKey`. A run of typed characters (or Backspaces, or Deletes) is one step, a cursor move,
newline, paste or cut ends it, and undo restores the cursor and selection too. History is
bounded (`MaxUndo`, 100 by default) and stores only the changed text per step, so a 3000-line
document costs no more per keystroke than a short one. `CanUndo`, `CanRedo`, `Undo()`, `Redo()`
and `ClearHistory()` are there for menus and for loading a file; see
[docs/state-reducers.md](docs/state-reducers.md#undo-and-redo).

`Cursor` is an index into `Value`, always on a grapheme cluster boundary — an emoji or
an accented letter moves and deletes as one unit, and a `with` expression that would
leave the cursor mid-cluster is normalised instead. It is not a column: a wide glyph is
two columns but one cursor step.

### `TextAreaState` — multi-line

Same editing rules, because every key that stays on one line is handed to
`TextInputState`. `TextAreaState` owns only what crosses lines: `Up`/`Down`, `Enter`
splitting a line, `Backspace` at column 0 joining onto the previous line, and `Delete`
at end-of-line pulling the next one up. `Insert(text)` splits a paste on newlines. Selection
works across lines (Shift+`Up`/`Down` too), with `SelectionStart`/`SelectionEnd` as
`(Row, Col)` pairs and the same `Copy()`, `Cut()` and `SelectAll()`.

```csharp
var next = Body.HandleKey(key);          // Lines, CursorRow, CursorCol
string doc = next.Text();                 // joined with \n
```

`Lines` is never empty — an empty document is one empty line — and the cursor is
re-normalised on every `with`, so no copy lands off the end or inside a cluster.

### `VimState` — Vim keys over a `TextAreaState`

Modal editing as a value, so any app with a `TextAreaState` can have it. Normal, Insert, Visual
(`v`, `V`), `:` and `/` `?` modes; `h j k l w b e W B E 0 ^ $ gg G f F t T ; , n N % { }` with counts;
`d c y > <` with motions, text objects (`diw`, `ci(`, `yi"`, `dap`), doubled, or on a selection;
`x X D C s S Y p P u r J i a I A o O` and Ctrl+R; `.` repeat; counts on inserts and searches; paging
(Ctrl+D/U/F/B/E/Y, `H M L`, `zz zt zb`). Each command, and each stay in insert mode, is one undo step.
No named registers, macros or marks yet (see `WISHLIST.md`).

```csharp
var (vim, cmd, ex) = Vim.HandleKey(key);      // next state, a clipboard Cmd, an ex command
// ex: VimExKind.Write for :w, Quit for :q (Force for :q!), WriteQuit for :wq and :x,
// Unknown for anything else, with Name and Args as typed: the app decides what they do.
new TextArea(vim.DisplayText, vim.ScrollRow) { CursorShape = vim.CursorShape, SelectionEnd = vim.HighlightEnd };   // block in Normal, bar in Insert
// vim.Label "NORMAL", vim.PendingKeys "d2", vim.Prompt + vim.CommandLine ":wq" for a status line
// paging needs the height of the keyed TextArea: vim.WithViewport(r.Region.Height) on RegionChangedMsg;
// the state owns the scroll position, and HighlightEnd is the far end of the Visual highlight
```

See [docs/state-reducers.md](docs/state-reducers.md#vim-editing) for the wiring, what is in and
out, and how the undo grouping works (`TextAreaState.BeginUndoGroup` / `EndUndoGroup`).

### `ListState` — selection and scroll

Holds the item **count**, not the items, so it serves an array, a filtered view, or
virtualized pages equally. The model keeps the data and indexes it:

```csharp
sealed record Model(ListState Rows, string[] Items) : IModel
{
    public Step Update(IMsg msg) => msg switch
    {
        RegionChangedMsg { FocusKey: "rows" } r => (this with { Rows = Rows.WithViewport(r.Region.Height) }, null),
        KeyMsg k          => (this with { Rows = Rows.HandleKey(k) }, null),
        _                 => (this, null),
    };
}
```

`HandleKey` covers `Up`/`Down`, `Home`/`End`, and `PageUp`/`PageDown`. Because
`ViewportHeight` lives in the state, `ScrollOffset` is maintained on every move rather
than being something you remember to recompute — a selection cannot scroll out of sight,
and an offset that would hide it is overridden. Set the viewport to 0 when nothing knows
it yet: scroll is then left alone and paging does nothing, since a page has no size.

`VisibleRange` gives the `(offset, length)` slice a view should draw.

`RegionChangedMsg` is how the viewport arrives: after each frame the framework reports the
region of every focusable widget with a `FocusKey` that appeared, moved or resized, so
`ViewportHeight` comes from layout rather than from arithmetic on the terminal size.

> **Note:** the `List` widget itself cannot use the viewport half — a widget learns its
> region only at render time — so it leaves `ScrollOffset` to the model via
> `List.ComputeScrollOffset`. A model holding a `ListState` gets both.

### `TableState` — a cell cursor and scroll in both directions

`ListState` for rows, plus a selected column and a first visible column. Like it, it holds
the *sizes* of the data (`RowCount`, `ColumnCount`), never the data, and `SelectedCell` is
the `(Row, Column)` to index your own rows with, e.g. to copy a value. `Table` draws it:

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

    public IWidget View() => new Table(Columns, Rows, Grid) { Separator = '│', FocusKey = "grid" };
}
```

Giving the table a `FocusKey` is what makes the framework report its region, so no code works
out the grid's size from the window and the chrome around it. A table without a key is not a
focus target and draws as it always did. With a key it joins the Tab order, takes a click, and
its `Update(KeyMsg)` moves its own selection through `TableState.HandleKey` for a model that
stores the widget instead of a `TableState` (it has no viewport, so PageUp and PageDown wait
for the model's state).

`HandleKey`: Up, Down, PageUp, PageDown move the row; Left, Right move the column; Home and
End jump to the first and last column and Ctrl+Home and Ctrl+End to the first and last row,
as in a spreadsheet. Tab is left alone: it moves focus.

Whether a column fits depends on its width, so give the state the widths (`WithColumnWidths`,
and a `gap` of 1 when the table has a `Separator`) and the region's width (`WithViewport`).
With them the selected column is always fully visible and the offset never leaves blank
space past the last column. Without them `Table` slides the offset at render time to show
the selected column, using the same rule, but the state cannot tell how far to scroll.

`‹` and `›` mark the header's edges when columns are scrolled out on that side
(`Table.ColumnMarkers`). The cursor cell uses `SelectedCellStyle`; set `SelectedColumn` to -1
for no cursor, as before.

### `FocusState` — which widget has focus

The focused `FocusKey` and the order Tab visits keys in. The order comes from the view:
after a frame whose keys changed, the framework sends `FocusOrderMsg` with every key in the
order the widgets appear, so nothing lists the fields twice.

```csharp
sealed record Form(FocusState Focus, TextInputState Name, TextInputState Email) : IModel
{
    public Step Update(IMsg msg) => msg switch
    {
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

`Bind` sets a widget's `FocusKey` and its `HasFocus` from the state in one call, so each
key is named once in the view. `Handle` takes Tab, Shift+Tab, `FocusRequestedMsg` from a
click, and `FocusOrderMsg`.
`new FocusState()` focuses the first key drawn; `new FocusState("email")` picks one. If the
focused widget leaves the view, focus moves to the key now in its place.


### `TreeState` — nodes that open, with lazy children

`Tree` shows nodes that open and close — a file system, or a database server's databases,
schemas and tables. The model keeps the nodes and a `TreeState` (which ids are open, which one
is selected, the scroll); the state is addressed by `TreeNode.Id`, so a reload keeps both:

```csharp
sealed record Model(IReadOnlyList<TreeNode> Roots, TreeState Nav) : IModel
{
    public Step Update(IMsg msg) => msg switch
    {
        RegionChangedMsg { FocusKey: "explorer" } r =>
            (this with { Nav = Nav.WithViewport(r.Region.Height, Roots) }, null),

        KeyMsg k => Nav.HandleKey(k, Roots) is var (nav, load)
            ? (this with { Nav = nav }, load is null ? null : Fetch(load))
            : (this, null),

        // The server answered: put the children in, and stop showing "loading…".
        ChildrenMsg m => TreeNode.WithChildren(Roots, m.Id, m.Children) is var roots
            ? (this with { Roots = roots, Nav = Nav.Loaded(m.Id, roots) }, null)
            : (this, null),
        _ => (this, null),
    };

    public IWidget View() => new Tree(Roots, Nav) { FocusKey = "explorer" };
}
```

A node with `HasChildren = true` and `Children = null` is a lazy one: opening it returns its id
as `load`, draws a "loading…" row under it, and waits for you to deliver the children.
Right opens a node, then enters it; Left closes it, then goes to the parent; Enter and Space
toggle. See [State reducers](docs/state-reducers.md#treestate).

## Commands

```csharp
Cmd.Quit()                                    // exit the program
Cmd.Msg(new SomeMsg())                        // synchronous follow-up message
Cmd.Run(async ct => { ... return msg; })      // async work → message
Cmd.Batch(cmd1, cmd2, cmd3)                   // run concurrently
Cmd.Sequence(cmd1, cmd2, cmd3)                // run serially
Cmd.Tick(TimeSpan, ts => new TickMsg(ts))     // delayed single fire
Cmd.Debounce(key, TimeSpan, ts => msg)        // debounced by key (last wins)
Cmd.Throttle(key, TimeSpan, ts => msg)        // throttled by key (first wins)
Cmd.Preload(KittyProtocol.CreatePayload(png, caps)) // upload an image ahead of its first frame
Cmd.Println("✓ built")                        // a permanent line above an inline viewport
Cmd.Exec(new ProcessStartInfo("vim", path), r => new EditedMsg(r)) // hand the terminal to a process
Cmd.Suspend()                                 // stop like Ctrl+Z; ResumeMsg after `fg`
Cmd.SetClipboard("text")                      // system clipboard via OSC 52, best effort
Cmd.RequestClipboard()                        // ask for it; ClipboardMsg(Text) if the terminal answers
```

`Cmd.SetClipboard` asks the terminal to set the system clipboard (OSC 52), which also reaches
the client over SSH or host streams. Terminals do not say whether they obeyed: some ask or
refuse, tmux needs `set -g set-clipboard on`, and some limit the size. It sends no message and
draws no frame, and does nothing while `Cmd.Exec` has the terminal.

`Cmd.RequestClipboard` asks for the clipboard and the answer arrives as `ClipboardMsg(Text)`.
Most terminals refuse, ignore the request or ask the user, and there is no timeout and no
failure message, so the app may never hear back and must work without it. Treat the text as
untrusted input, like a paste. A reply is delivered only while a request is outstanding, and
a request allows one reply.

`Cmd.Exec` leaves raw mode and the alternate screen, runs the process with the real
terminal, then takes the terminal back, redraws, and sends the message built from its
`ExecResult` — the exit code, or the `Error` that kept it from starting. Nothing is drawn
and no message is handled while it runs. The process must not redirect its standard
streams and is not started through the shell, so pass the shell as `FileName` to run a
command line. On a terminal over host streams it is not started.

```csharp
KeyMsg { Key: ConsoleKey.E } => (this, Cmd.Exec(
    new ProcessStartInfo(Environment.GetEnvironmentVariable("EDITOR") ?? "vi", Path),
    r => new EditedMsg(r))),
EditedMsg { Result.Succeeded: true } => (this with { Text = File.ReadAllText(Path) }, null),
```

In raw mode Ctrl+Z arrives as a `KeyMsg`, like Ctrl+C, so an app suspends only if it maps
the key to `Cmd.Suspend()`. The terminal is restored before the process stops; after the
shell's `fg` it is taken back, the frame redrawn, and `ResumeMsg` sent. Unix only: on
Windows and on host streams it does nothing.

```csharp
KeyMsg { Key: ConsoleKey.Z, Ctrl: true } => (this, Cmd.Suspend()),
ResumeMsg => (this, RefreshClock()),
```

`Debounce` and `Throttle` are keyed because `Update` builds a new command on every
call. The rate-limit state belongs to the key, held by the running program, so
re-dispatching under the same key supersedes the pending window no matter how many
command instances were built along the way:

```csharp
public Step Update(IMsg msg) => msg switch
{
    // One fetch after the selection settles, not one per keypress. The URL differs
    // per row, so the closure differs per call — only the key is stable.
    SelectionChangedMsg m => (this with { Index = m.Index },
        Cmd.Debounce("poster", TimeSpan.FromMilliseconds(150),
            _ => new LoadPosterMsg(Items[m.Index].PosterUrl))),
    _ => (this, null),
};
```

Keys are plain strings, namespaced by the application the same way subscription keys
are (`"shelf/poster"`). A superseded or throttled call produces no message at all.

### Loading data — `Loadable<T>`

`Loadable<T>` is data fetched asynchronously, as a pure value in the model: its `Status`
(`Idle`, `Loading`, `Loaded`, `Failed`), the last `Value`, the last `Error`, and which
`Request` is the latest. `Load` returns the next state and the command that fetches; the
reply comes back as a `LoadResult<T>`, and `Handle` applies it only if it answers the latest
request, so a slow reply to an earlier load cannot overwrite a newer one. An exception from
the fetch becomes a failed result, not a `CmdErrorMsg` that cannot say which load it was.

```csharp
sealed record Feed(Loadable<string[]> Posts) : Model
{
    static Task<string[]> FetchPosts(CancellationToken ct) => Api.GetPostsAsync(ct);

    // Loading at start: the first model is the request's state, Init sends its command.
    public static Feed Initial() => new(new Loadable<string[]>("posts").Loading());
    public override ICmd? Init() => Posts.Fetch(FetchPosts);

    public override Step Update(IMsg msg)
    {
        if (Posts.Handles(msg)) return this with { Posts = Posts.Handle(msg) };
        if (msg is KeyMsg { Key: ConsoleKey.R })
        {
            var (posts, cmd) = Posts.Load(FetchPosts);
            return (this with { Posts = posts }, cmd);
        }
        return this;
    }

    public override IWidget View() => Posts.Status switch
    {
        LoadStatus.Loading => new TextBlock("Loading…"),
        LoadStatus.Failed  => new TextBlock($"Failed: {Posts.Error!.Message}. r to retry."),
        _                  => new List(Posts.Value ?? []),
    };
}
```

The key names the loadable in its results, so two of the same type in one model take only
their own. The last value is kept while a reload is out and after one fails, so the view can
keep showing it.

## Subscriptions

For continuous data streams, implement `IHasSubscriptions`:

```csharp
public IReadOnlyList<(string Key, ISub Sub)> Subscriptions() =>
[
    ("timer", Sub.Interval(TimeSpan.FromSeconds(1), ts => new TickMsg(ts))),
    ("data",  Sub.FromAsyncEnumerable(ct => GetDataStream(ct))),
];
```

Nested components declare theirs the same way, and the root composes them —
`Sub.Batch(own, Component.Subscriptions("page", Page), …)` keys each child's under its
prefix (`"page/spinner"`).

For animation, keep a `Spring` in the model, call `Step` on each timer message, and declare
the `Sub.Interval` only while `spring.IsSettled` is false; retarget with
`spring with { Target = x }`. See
[Commands and subscriptions](docs/commands-and-subscriptions.md#animation).

## Samples

| Sample | Description |
|--------|-------------|
| [`ConsoleForge.Gallery`](samples/ConsoleForge.Gallery/) | Widget showcase — widgets, 6 themes, mouse support, IComponent pages |
| [`ConsoleForge.TodoApp`](samples/ConsoleForge.TodoApp/) | Todo list — browse, add, toggle, delete |
| [`ConsoleForge.SysMonitor`](samples/ConsoleForge.SysMonitor/) | Live system stats via async subscriptions |
| [`ConsoleForge.SocketServer`](samples/ConsoleForge.SocketServer/) | The Gallery served over TCP, one app per connection, in each client's own colours |
| [`ConsoleForge.InlineBuild`](samples/ConsoleForge.InlineBuild/) | A pretend build drawn inline under the prompt, printing each finished step above it |

```bash
dotnet run --project samples/ConsoleForge.Gallery
```

## Project Structure

```
src/ConsoleForge/
  Core/       App, IModel, IMsg, ICmd, IComponent, KeyMap, KeyPattern, KeyBinding, Component,
              Cmd, CmdDispatcher, Sub, FocusManager, Renderer, ViewDescriptor,
              Messages, TextInputState, TextAreaState, ListState, Attributes
  Layout/     IWidget, IContainer, IFocusable, IMeasurable, ISingleBodyWidget,
              ILayeredContainer, IRawEscapePayload, LayoutEngine, LayoutSolver,
              RenderContext, SubRenderContext, TextUtils, SizeConstraint, Region
  Styling/    Style, Theme, ThemeExtensions, Color, Borders, BorderSpec, ColorProfile, ColorProfiles
  Terminal/   ITerminal, AnsiTerminal, AnsiTerminalOptions, InputDecoder, StdinReader,
              TerminalCapabilities, TerminalProbe, KittyProtocol, Termios (Unix),
              WindowsConsole
  Widgets/    TextBlock, TextInput, TextArea, List, Table, Tree, Checkbox, Button, Tabs,
              ProgressBar, Spinner, BorderBox, Container, Modal, ZStack,
              ImageWidget, HorizontalShelf, HelpBar, CommandPalette

src/ConsoleForge.SourceGen/      Roslyn incremental generator (netstandard2.0)

tests/ConsoleForge.Tests/          662 unit tests (xUnit v3)
tests/ConsoleForge.SourceGen.Tests/ 12 generator snapshot tests
tests/ConsoleForge.Benchmarks/     BenchmarkDotNet render + cmd benchmarks

samples/
  ConsoleForge.Gallery/          Widget browser with IComponent page architecture
  ConsoleForge.SysMonitor/       System monitor dashboard
  ConsoleForge.TodoApp/          Todo list app
  ConsoleForge.SocketServer/     The Gallery served over TCP on loopback
```

## Building

```bash
dotnet build ConsoleForge.slnx
dotnet test  ConsoleForge.slnx
dotnet run --project samples/ConsoleForge.Gallery
```

Requires **.NET 10 SDK**. Single dependency: `System.Reactive`.

## Performance

Double-buffered cell diff + per-widget render cache. *Cold* is a first frame — full
layout, render and diff. *Warm* is a steady-state redraw of the same tree, where the
widget cache and the cell diff do their work.

`RenderBenchmarks`, Release, 80×24. Absolute figures track the machine; the ratios are
the point.

| Scenario | Time | Allocations |
|----------|------|-------------|
| 20 widgets, cold | 28.2 µs | 64 KB |
| 20 widgets, warm | 21.2 µs | 7.8 KB |
| `BorderBox`, cold | 36.1 µs | 75 KB |
| `BorderBox`, warm | 29.6 µs | 18 KB |
| Single `TextBlock`, cold | 1.29 µs | 2.9 KB |
| Single `TextBlock`, warm | 0.81 µs | 416 B |
| Dirty-skip (model unchanged) | 3.7 ns | 0 |

Reproduce with:

```bash
dotnet run --project tests/ConsoleForge.Benchmarks -c Release -- --filter "*RenderBenchmarks*"
```

## License

MIT — see [LICENSE](LICENSE).
