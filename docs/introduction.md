# How it works

ConsoleForge follows the [Elm architecture](https://guide.elm-lang.org/architecture/). If you know Bubble Tea from Go, you know the shape.

```
        ┌────────── message ──────────┐
        ▼                             │
   Update(msg) ──▶ next model ──▶ View() ──▶ screen
        │
        └──▶ command ──▶ (async work) ──▶ message
```

## Three members

| Member | Returns | Does |
|---|---|---|
| `Init()` | `ICmd?` | Optional work at startup |
| `Update(IMsg)` | `Step` | Turns a message into the next model, plus an optional command |
| `View()` | `IWidget` | Describes the screen |

`Update` and `View` are **pure**: same input, same output, nothing else touched.

```csharp
public override Step Update(IMsg msg) => msg switch
{
    KeyMsg { Key: ConsoleKey.UpArrow } => this with { Count = Count + 1 },
    KeyMsg { Key: ConsoleKey.Q }       => (this, Cmd.Quit()),
    _ => this,
};
```

## Widgets hold no state

This is the biggest difference from most UI toolkits. A widget describes one frame. You make it in `View()`, it is drawn, and it is gone.

What has to last lives in **your model**: cursor positions, selections, scroll offsets, which field has focus. You don't write that logic yourself. [State reducers](state-reducers.md) are plain records that know the rules:

```csharp
KeyMsg k => this with { Filter = Filter.HandleKey(k) },   // Filter is a TextInputState
```

## Side effects are described, not done

`Update` can't wait for anything. To do async work, return a **command**. Its result comes back as a message:

```csharp
KeyMsg { Key: ConsoleKey.R } => (
    this with { Loading = true },
    Cmd.Run(async ct => new DataLoadedMsg(await Fetch(ct)))),
```

For something that keeps producing, such as a timer or a stream, use a **subscription**. See [Commands and subscriptions](commands-and-subscriptions.md).

## Layout, then drawing

Each frame, sizes are worked out first and every widget gets a region. Then widgets draw into their regions. The result is compared with the last frame, cell by cell, and only the differences are sent. See [Layout](layout.md).

## Why bother

- **Tests need no terminal.** Call `Update`, check the record.
- **Bugs replay.** A model and a message always give the same result.
- **Nothing drifts.** There is one copy of every piece of state.
