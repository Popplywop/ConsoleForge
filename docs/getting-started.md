# Getting Started

## Requirements

- .NET 10 SDK or later
- A terminal that supports ANSI escape sequences (Windows Terminal, iTerm2, Kitty, Alacritty, GNOME Terminal, …)

## Templates

The fastest start is the project template:

```bash
dotnet new install ConsoleForge.Templates
dotnet new consoleforge -n MyApp
cd MyApp
dotnet run
```

It makes a small app with a `Model`, a `KeyMap`, a `List` and a `HelpBar`; arrow keys move, `q` or Ctrl+C
quits. Add `--inline` (`dotnet new consoleforge -n MyApp --inline`) for an app that draws in a few rows
under the shell prompt instead of on the alternate screen. The project references the ConsoleForge version
the template was packed with, so installing a newer template pack gives newer apps.

The rest of this page builds the same kind of app by hand.

## Install

```bash
dotnet new console -o MyTui
cd MyTui
dotnet add package ConsoleForge
dotnet add package ConsoleForge.SourceGen   # optional, see below
```

## A first app

Replace `Program.cs`:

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

```bash
dotnet run
```

Arrow keys change the count; `Q` exits. The terminal is restored on exit even if the app throws.

## What just happened

`App.Run` put the terminal in raw mode, called `Init()` (which `HelloModel` leaves to its default:
no command), then began the loop: each keystroke arrived as a
`KeyMsg`, `Update` folded it into a new `HelloModel`, and `View` rebuilt the widget tree. The renderer
diffed that tree against the previous frame and wrote only the cells that changed.

Note that `HelloModel` is a `record` and `Update` returns `this with { … }`. Nothing is mutated, including
the widgets — they are rebuilt every frame and thrown away.

`Update` returns a `Step`: the next model, and a command to run, if any. `HelloModel` derives from
`Model`, a base record that lets a branch return the model itself — `this with { … }` or `this` —
when it sends nothing, and a tuple, `(this, Cmd.Quit())`, when it does. A model that is a class, or
that already has a base type, implements `IModel` directly and returns `(model, cmd)` from every
branch, `(this, null)` for no command. The two kinds compose freely.

## Adding options

`App.Run` takes a few more arguments worth knowing:

```csharp
await App.Run(
    new HelloModel(),
    theme: Theme.Dracula,   // Dark, Light, Dracula, Nord, Monokai, TokyoNight
    targetFps: 30,          // 1–60
    enableMouse: true,      // SGR 1006 tracking: click-to-focus, scroll wheel
    enableBracketedPaste: true); // a paste arrives as one PasteMsg, not as keystrokes
```

`filter` runs before every `Update`. It gets the current model and the message, and returns the
message to pass it on, another message to replace it, or null to drop it. A quit can be held back
the same way, to confirm it first:

```csharp
await App.Run(model, filter: (m, msg) =>
    msg is QuitMsg && ((HelloModel)m).Count > 0 ? new AskQuitMsg() : msg);
```

It must be pure: it sees the model but cannot change it, so `Update` stays the only place state
changes. Messages the loop handles itself, such as batch dispatch, never reach it.

## Dropping the switch statement

Once `Update` grows past a handful of cases, `ConsoleForge.SourceGen` can generate the dispatch. Mark the
record `partial`, add `[DispatchUpdate]`, and write one `On…` method per message type:

<!-- doccheck: snippet -->
```csharp
// Your own messages — one per thing that can happen.
sealed record NavUpMsg   : IMsg;
sealed record NavDownMsg : IMsg;

[DispatchUpdate]
sealed partial record HelloModel(int Count = 0) : Model
{
    private Step OnNavUp()   => this with { Count = Count + 1 };
    private Step OnNavDown() => this with { Count = Count - 1 };

    public override IWidget View() => new TextBlock($"Count: {Count}");
}
```

The generator writes `Update(IMsg)` as a type switch: `NavUpMsg` routes to `OnNavUp`, `SwitchTabMsg` would
route to `OnSwitchTab`. Strip the `Msg` suffix, prefix `On`. The handler may take the message as a
parameter (`OnSwitchTab(SwitchTabMsg msg)`) or omit it when it carries nothing you need. Messages you
dispatch with a `KeyMap`:

```csharp
private static readonly KeyMap Keys = new KeyMap()
    .On(ConsoleKey.UpArrow,   () => new NavUpMsg())
    .On(ConsoleKey.DownArrow, () => new NavDownMsg());
```

See
[Source Generators](../src/ConsoleForge.SourceGen/README.md) for the full conventions and diagnostics.

## Hot reload while you work

Under `dotnet watch run`, editing the body of `View` or `Update` redraws the running app with the
model it already has, so you can tune a layout without replaying your way back to it. Nothing in the
app opts in. A change the runtime cannot apply in place — a new field on the model record, a changed
type or signature — is a rude edit, and `dotnet watch` restarts the program with a fresh model.

## Where to next

- **[Introduction](introduction.md)** — the architecture in more depth.
- **[Widgets](widgets.md)** — the sixteen built-ins and what each is for.
- **[Layout](layout.md)** — sizing a tree that has to fit a terminal.
- **[API Reference](../api/ConsoleForge.Core.App.yml)** — every public type.
- The `samples/` directory in the repository: `ConsoleForge.Gallery` (all widgets, all themes),
  `ConsoleForge.TodoApp`, and `ConsoleForge.SysMonitor` (live data via subscriptions).

```bash
dotnet run --project samples/ConsoleForge.Gallery
```
