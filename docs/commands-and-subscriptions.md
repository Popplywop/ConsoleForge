# Commands and subscriptions

`Update` can't wait or do I/O. It describes work instead, and the result comes back as a message.

| Use a | When |
|---|---|
| **Command** | Something happens once: a request, a file, a process |
| **Subscription** | Something keeps happening: a timer, a stream, a watcher |

## Commands

```csharp
KeyMsg { Key: ConsoleKey.R } => (
    this with { Loading = true },
    Cmd.Run(async ct => new DataLoadedMsg(await Fetch(ct)))),
```

Pass the token on. It is cancelled when the app closes.

| Command | Does |
|---|---|
| `Cmd.Run(fn)` | Async work, then a message |
| `Cmd.Msg(msg)` | Sends a message next |
| `Cmd.Quit()` | Ends the app |
| `Cmd.Batch(a, b)` | Both at once; nulls are skipped |
| `Cmd.Sequence(a, b)` | One after the other |
| `Cmd.Tick(time, fn)` | Once, after a delay |
| `Cmd.Debounce(key, time, fn)` | After things go quiet |
| `Cmd.Throttle(key, time, fn)` | At most once per interval |
| `Cmd.SetClipboard(text)` | [Copies](#the-clipboard) |
| `Cmd.RequestClipboard()` | [Asks for the clipboard](#the-clipboard) |
| `Cmd.Exec(startInfo, fn)` | [Runs a program](#run-another-program) in the terminal |
| `Cmd.Suspend()` | [Stops the app](#suspend-with-ctrlz), as Ctrl+Z does |
| `Cmd.Println(text)` | A line above an [inline app](running.md#inline-under-the-prompt) |
| `Cmd.Preload(payload)` | Uploads an [image](images.md#upload-before-you-show-it) early |

### Search as you type

`Debounce` waits for a pause. Commands with the same key replace each other:

```csharp
TextChangedMsg t => (
    this with { Query = t.Value },
    Cmd.Debounce("search", TimeSpan.FromMilliseconds(250), _ => new SearchMsg(t.Value))),
```

### Loading data

`Loadable<T>` keeps track of loading, the value and the error for you. An old, slow reply can't overwrite a newer one.

<!-- doccheck: snippet -->
```csharp
static class Api
{
    public static Task<string[]> GetPostsAsync(CancellationToken ct) => Task.FromResult(new[] { "Hello" });
}

sealed record Feed(Loadable<string[]> Posts) : Model
{
    // Loading from the start: this state goes with the command Init sends.
    public static Feed Initial() => new(new Loadable<string[]>("posts").Loading());
    public override ICmd? Init() => Posts.Fetch(Api.GetPostsAsync);

    public override Step Update(IMsg msg)
    {
        if (Posts.Handles(msg)) return this with { Posts = Posts.Handle(msg) };
        if (msg is KeyMsg { Key: ConsoleKey.R })
        {
            var (posts, cmd) = Posts.Load(Api.GetPostsAsync);
            return (this with { Posts = posts }, cmd);
        }
        return this;
    }

    public override IWidget View() => Posts.Status switch
    {
        LoadStatus.Loading => new TextBlock("Loading…"),
        LoadStatus.Failed  => new TextBlock($"Failed: {Posts.Error!.Message}. r to retry."),
        _                  => new ConsoleForge.Widgets.List(Posts.Value ?? []),
    };
}
```

The last value stays available while reloading and after a failure, so you can keep showing it.

### Run another program

Hand the terminal over, for example to the user's editor:

```csharp
KeyMsg { Key: ConsoleKey.E } => (this, Cmd.Exec(
    new ProcessStartInfo("vim", Path),
    r => new EditedMsg(r))),
```

Your app pauses, then redraws and gets the message. `r` has the exit code, or the error if it didn't start. To run a shell command line, start the shell itself.

### The clipboard

`Cmd.SetClipboard` asks the terminal to copy, so it works over SSH too. Terminals don't confirm it, and tmux needs `set -g set-clipboard on`.

`Cmd.RequestClipboard` asks for a `ClipboardMsg`. Many terminals refuse, and you won't be told, so never depend on it. Normal pasting arrives as a [`PasteMsg`](keyboard.md#paste).

### Suspend with Ctrl+Z

In an app, Ctrl+Z is just a key. Bind it if you want it:

```csharp
KeyMsg { Key: ConsoleKey.Z, Ctrl: true } => (this, Cmd.Suspend()),
ResumeMsg => (this, RefreshClock()),     // after fg
```

Linux and macOS only; it does nothing on Windows.

## Subscriptions

Implement `IHasSubscriptions` and return what should be running **right now**:

```csharp
public IReadOnlyList<(string Key, ISub Sub)> Subscriptions() =>
    Streaming
        ? [("clock", Sub.Interval(TimeSpan.FromSeconds(1), _ => new TickMsg()))]
        : [];
```

The framework starts and stops them to match. Leave one out, and it stops.

> [!IMPORTANT]
> Keep the key the same from frame to frame. A key that changes restarts the subscription every time.

| Subscription | Source |
|---|---|
| `Sub.Interval(time, fn)` | A repeating timer |
| `Sub.FromAsyncEnumerable(factory)` | An `IAsyncEnumerable<IMsg>` |
| `Sub.FromObservable(observable)` | An `IObservable<IMsg>` |
| `Sub.Map(sub, fn)` | Another subscription, transformed |

### Animation

A `Spring` moves towards its `Target` a little on each step. Run the timer only while it is moving:

<!-- doccheck: snippet -->
```csharp
public sealed record FrameMsg : IMsg;

public sealed record Loader(Spring Bar) : Model, IHasSubscriptions
{
    static readonly TimeSpan Frame = TimeSpan.FromMilliseconds(16);

    public override Step Update(IMsg msg) => msg switch
    {
        FrameMsg => this with { Bar = Bar.Step(Frame) },
        KeyMsg   => this with { Bar = Bar with { Target = 80 } },   // bends towards 80
        _ => this,
    };

    public IReadOnlyList<(string Key, ISub Sub)> Subscriptions() =>
        Bar.IsSettled ? [] : [("bar", Sub.Interval(Frame, _ => new FrameMsg()))];

    public override IWidget View() => new ProgressBar(Bar.Position);
}
```

`Stiffness` sets the speed. Damping of `2 * Math.Sqrt(Stiffness)` is the fastest without overshooting; less makes it bounce, and zero never settles.

### Subscriptions of nested components

Only the root model is asked. It adds its children's:

```csharp
public IReadOnlyList<(string Key, ISub Sub)> Subscriptions() => Sub.Batch(
    [("clock", Sub.Interval(TimeSpan.FromSeconds(1), _ => new TickMsg()))],
    Component.Subscriptions("list", ListPage),   // its "spinner" becomes "list/spinner"
    Component.Subscriptions("modal", Modal));    // nothing while Modal is null
```

> [!TIP]
> If a `Cmd.Tick` starts another `Cmd.Tick` for ever, it should be a subscription.
