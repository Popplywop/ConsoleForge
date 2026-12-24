---
_layout: landing
---

# ConsoleForge

**Terminal apps in C#, the Elm way.** Your app is an immutable record, a pure `Update` and a pure `View`.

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

await App.Run(new Counter(), theme: Theme.Dark);

sealed record Counter(int Count = 0) : Model
{
    public override Step Update(IMsg msg) => msg switch
    {
        KeyMsg { Key: ConsoleKey.UpArrow } => this with { Count = Count + 1 },
        KeyMsg { Key: ConsoleKey.Q }       => (this, Cmd.Quit()),
        _ => this,
    };

    public override IWidget View() => new TextBlock($"Count: {Count}");
}
```

## Where to go

| | |
|---|---|
| **[Getting started](docs/getting-started.md)** | Build and run your first app |
| **[How it works](docs/introduction.md)** | The loop, in five minutes |
| **[Widgets](docs/widgets.md)** | All 21, with examples |
| **[API reference](api/ConsoleForge.Core.App.yml)** | Every public type |

See it in a real app: [Kiln](https://github.com/Popplywop/kiln), a SQL Server IDE built on ConsoleForge.
