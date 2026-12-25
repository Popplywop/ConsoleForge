# Getting started

You need the **.NET 10 SDK** and a terminal that understands ANSI escapes. Every current one does.

## From the template

```bash
dotnet new install ConsoleForge.Templates
dotnet new consoleforge -n MyApp
cd MyApp
dotnet run
```

You get a small app with a list, key bindings and a help bar. Arrow keys move, `q` quits.

Add `--inline` for an app that draws a few rows under the shell prompt instead of taking the screen.

## By hand

```bash
dotnet new console -o MyTui
cd MyTui
dotnet add package ConsoleForge
```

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

Then `dotnet run`. The terminal is restored on exit, even if the app throws.

## What happened

1. A key press arrived as a `KeyMsg`.
2. `Update` returned a **new** `HelloModel`. Nothing was changed in place.
3. `View` described the screen for that model.
4. ConsoleForge wrote only the cells that differ from the last frame.

`Update` returns a `Step`: the next model, and optionally a command such as `Cmd.Quit()`. With nothing to send, return just the model.

> [!TIP]
> A model that is a class, or already has a base type, implements `IModel` instead of deriving from `Model`. It then returns a pair from every branch: `(this, null)` for no command.

## Options

All of these are optional:

```csharp
await App.Run(
    new HelloModel(),
    theme: Theme.Dracula,
    targetFps: 30,                // at most this many frames a second, 1 to 60
    enableMouse: true,            // clicks and the wheel arrive as MouseMsg
    enableBracketedPaste: true);  // a paste arrives as one PasteMsg
```

More in [Ways to run an app](running.md).

## Tune it live

```bash
dotnet watch run
```

Edit the body of `View` or `Update` and the running app redraws with the state it already has.

## Next

- **[How it works](introduction.md)**: the ideas behind the loop.
- **[Widgets](widgets.md)**: what you can put on screen.
- **[Keyboard and mouse](keyboard.md)**: bindings without a big `switch`.
- **[Source generator](../src/ConsoleForge.SourceGen/README.md)**: let it write `Update` for you.
