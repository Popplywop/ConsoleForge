<div align="center">

![ConsoleForge logo: flames over an anvil](https://raw.githubusercontent.com/Popplywop/ConsoleForge/main/images/logo.png)

# ConsoleForge

**Terminal apps in C#, the Elm way.** Your app is an immutable record, a pure `Update` and a pure `View`. ConsoleForge does the rest.

[![NuGet](https://img.shields.io/nuget/v/ConsoleForge)](https://www.nuget.org/packages/ConsoleForge)
[![CI](https://github.com/Popplywop/ConsoleForge/actions/workflows/ci.yml/badge.svg)](https://github.com/Popplywop/ConsoleForge/actions/workflows/ci.yml)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue)](https://github.com/Popplywop/ConsoleForge/blob/main/LICENSE)

[**Get started**](https://popplywop.github.io/ConsoleForge/docs/getting-started.html) ·
[Docs](https://popplywop.github.io/ConsoleForge/docs/introduction.html) ·
[Widgets](https://popplywop.github.io/ConsoleForge/docs/widgets.html) ·
[API](https://popplywop.github.io/ConsoleForge/api/ConsoleForge.Core.App.html) ·
[Changelog](https://github.com/Popplywop/ConsoleForge/blob/main/CHANGELOG.md)

</div>

![The Gallery sample: styles with an animated gradient, a table switching themes, and a modal dialog](https://raw.githubusercontent.com/Popplywop/ConsoleForge/main/docs/images/demo.gif)

## Quick start

Needs the .NET 10 SDK.

```bash
dotnet new install ConsoleForge.Templates
dotnet new consoleforge -n MyApp
cd MyApp && dotnet run
```

Or add the package to a console app with `dotnet add package ConsoleForge`. This is a whole program:

<!-- doccheck: program -->
```csharp
using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Widgets;

await App.Run(new Counter(), theme: Theme.Dark);

sealed record Counter(int Count = 0) : Model
{
    public override Step Update(IMsg msg) => msg switch
    {
        KeyMsg { Key: ConsoleKey.UpArrow }   => this with { Count = Count + 1 },
        KeyMsg { Key: ConsoleKey.DownArrow } => this with { Count = Count - 1 },
        KeyMsg { Key: ConsoleKey.Q }         => (this, Cmd.Quit()),
        _ => this,
    };

    public override IWidget View() =>
        new BorderBox("Counter", body: new TextBlock($"{Count}   (↑↓ to change, q to quit)"));
}
```

## Built with ConsoleForge

### [Kiln](https://github.com/Popplywop/kiln), a SQL Server IDE in the terminal

Autocomplete, execution plans, an object explorer and a step-through T-SQL debugger, shipped as one native binary.

[![Kiln completing a query, running it and stepping through a script](https://raw.githubusercontent.com/Popplywop/kiln/main/docs/images/demo.gif)](https://github.com/Popplywop/kiln)

Built something? Open an issue and it can go here.

## Why ConsoleForge

- **Predictable.** All state is in your model. Widgets are values, so there is nothing to keep in sync.
- **Easy to test.** `Update` is a function: pass a message, check the record that comes back.
- **Fast.** Only the cells that changed are written. See the [comparison with other .NET libraries](https://popplywop.github.io/ConsoleForge/docs/benchmarks.html), caveats included.
- **Ships as one file.** Works with [Native AOT](https://popplywop.github.io/ConsoleForge/docs/running.html#one-native-file): a small app is about 4 MB and needs no .NET installed.
- **Few dependencies.** Just `System.Reactive`.

## What you get

| | |
|---|---|
| [**21 widgets**](https://popplywop.github.io/ConsoleForge/docs/widgets.html) | Text, inputs, lists, tables, trees, tabs, modals, popups, images |
| [**Text editing**](https://popplywop.github.io/ConsoleForge/docs/text-editing.html) | Selection, undo, syntax colours, line numbers, optional [Vim keys](https://popplywop.github.io/ConsoleForge/docs/vim.html) |
| [**Layout**](https://popplywop.github.io/ConsoleForge/docs/layout.html) | Fixed, flex, percent and content sizes that respect wide characters |
| [**Themes**](https://popplywop.github.io/ConsoleForge/docs/styling.html) | Six built in, plus one that follows a light or dark terminal |
| [**Keyboard and mouse**](https://popplywop.github.io/ConsoleForge/docs/keyboard.html) | Key maps that write their own help bar and command palette |
| [**Async work**](https://popplywop.github.io/ConsoleForge/docs/commands-and-subscriptions.html) | Commands, debounce, timers, streams, springs |
| [**Ways to run**](https://popplywop.github.io/ConsoleForge/docs/running.html) | Full screen, inline under the prompt, over SSH, with hot reload |

## Samples

```bash
dotnet run --project samples/ConsoleForge.Gallery
```

| Sample | Shows |
|---|---|
| [Gallery](https://github.com/Popplywop/ConsoleForge/tree/main/samples/ConsoleForge.Gallery) | Widgets, themes, mouse, pages |
| [TodoApp](https://github.com/Popplywop/ConsoleForge/tree/main/samples/ConsoleForge.TodoApp) | A small complete app |
| [SysMonitor](https://github.com/Popplywop/ConsoleForge/tree/main/samples/ConsoleForge.SysMonitor) | Live data through subscriptions |
| [InlineBuild](https://github.com/Popplywop/ConsoleForge/tree/main/samples/ConsoleForge.InlineBuild) | Progress drawn under the shell prompt |
| [SocketServer](https://github.com/Popplywop/ConsoleForge/tree/main/samples/ConsoleForge.SocketServer) | One app per network connection |

## Contributing

```bash
dotnet build ConsoleForge.slnx
dotnet test ConsoleForge.slnx
```

[AGENTS.md](https://github.com/Popplywop/ConsoleForge/blob/main/AGENTS.md) has the design rules and the checklist for a change. ConsoleForge is before 1.0, so minor releases can break things; the changelog marks each one **Breaking**.

## How this was built

ConsoleForge grew out of an earlier TUI framework I started and scrapped, where I wrote most of the low-level code myself. For ConsoleForge, AI, mostly Claude, wrote much of the code. I set the design and decide what ships.

The rules the code is held to are in [AGENTS.md](https://github.com/Popplywop/ConsoleForge/blob/main/AGENTS.md), and CI runs the full test suite, including render fuzzing, allocation budgets and a Native AOT check.

## License

[MIT](https://github.com/Popplywop/ConsoleForge/blob/main/LICENSE)
