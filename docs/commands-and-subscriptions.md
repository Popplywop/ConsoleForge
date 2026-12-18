# Commands and subscriptions

`Update` is pure, so it cannot await anything or touch the outside world. Instead it
*describes* the work and hands it back. Two kinds exist:

- A **command** (<xref:ConsoleForge.Core.ICmd>) runs once and produces one message.
- A **subscription** (<xref:ConsoleForge.Core.ISub>) stays alive and produces many.

Both run off the loop and feed their results back in as ordinary messages, so there is only
ever one place where state changes.

## Commands

Return one from `Update` alongside the next model:

```csharp
KeyMsg { Key: ConsoleKey.R } => (
    this with { Loading = true },
    Cmd.Run(async ct => new DataLoadedMsg(await Fetch(ct)))),
```

`Cmd.Run` hands you a `CancellationToken` — the app cancels in-flight work on shutdown, so
pass it down to anything that accepts one.

| Command | Does |
|---|---|
| `Cmd.Run(fn)` | Runs `fn` on the thread pool; its returned message comes back to `Update`. |
| `Cmd.Msg(msg)` | Delivers a message on the next turn of the loop. |
| `Cmd.Quit()` | Ends the app. The terminal is restored on the way out. |
| `Cmd.Batch(a, b, …)` | Runs several at once, in no particular order. |
| `Cmd.Sequence(a, b, …)` | Runs several in order, each after the last finishes. |
| `Cmd.Tick(interval, fn)` | Fires `fn` once, after `interval`. |
| `Cmd.Debounce(key, interval, fn)` | Fires only after `interval` of quiet, per `key`. |
| `Cmd.Throttle(key, interval, fn)` | Fires at most once per `interval`, per `key`. |
| `Cmd.Preload(payload)` | Uploads an image to the terminal now, so its first frame only places it. Produces no message. |

`Cmd.None` is `null` — returning no command is just returning `null`.

`Batch` and `Sequence` return `ICmd?`, and skip nulls, so you can build a list conditionally
without filtering it first.

### Repeating with Tick

`Cmd.Tick` fires **once**. To keep something going, return a fresh one each time the tick
arrives — which is how a spinner animates:

```csharp
private Step OnTick() => (
    this with { Frame = Frame + 1 },
    Cmd.Tick(TimeSpan.FromMilliseconds(80), _ => new TickMsg()));
```

### Debounce and throttle

Both key off a string, so a command built fresh inside `Update` still coalesces with the one
before it. That is what makes them usable from a pure function — you are not holding a timer,
the dispatcher is:

```csharp
TextChangedMsg t => (
    this with { Query = t.Value },
    Cmd.Debounce("search", TimeSpan.FromMilliseconds(250), _ => new SearchMsg(t.Value))),
```

Use the same key for the same logical action. Different keys never coalesce with each other.

### Loading data with Loadable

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

A command ends. A subscription keeps producing until you stop asking for it. Implement
<xref:ConsoleForge.Core.IHasSubscriptions> on your model and return the ones that should be
running *right now*:

```csharp
public IReadOnlyList<(string Key, ISub Sub)> Subscriptions() =>
    Streaming
        ? [("clock", Sub.Interval(TimeSpan.FromSeconds(1), _ => new TickMsg()))]
        : [];
```

The framework diffs that list against the previous frame by key and starts or stops the
difference. Returning a subscription every frame does not restart it; dropping it from the
list stops it. **The key must be stable** — a key built from a changing value restarts the
subscription on every frame.

| Subscription | Source |
|---|---|
| `Sub.Interval(interval, fn)` | A repeating timer. |
| `Sub.FromAsyncEnumerable(factory)` | An `IAsyncEnumerable<IMsg>`; the token cancels on stop. |
| `Sub.FromObservable(observable)` | Any `IObservable<IMsg>`. |
| `Sub.Map(sub, fn)` | Another subscription's messages, transformed. |

### Animation

A `Spring` is a pure value in your model that moves toward its `Target` each time you
`Step` it. Declare the frame timer only while it has somewhere to go, and the subscription
stops by itself when the spring settles, so an idle app draws nothing:

<!-- doccheck: snippet -->
```csharp
public sealed record FrameMsg : IMsg;

public sealed record Loader(Spring Bar, double Done) : IModel, IHasSubscriptions
{
    static readonly TimeSpan Frame = TimeSpan.FromMilliseconds(16);

    public Step Update(IMsg msg) => msg switch
    {
        FrameMsg => (this with { Bar = Bar.Step(Frame) }, null),
        // Retargeting keeps the position and velocity, so the bar bends toward 80.
        KeyMsg => (this with { Bar = Bar with { Target = 80 } }, null),
        _ => (this, null),
    };

    public IReadOnlyList<(string Key, ISub Sub)> Subscriptions() =>
        Bar.IsSettled ? [] : [("bar", Sub.Interval(Frame, _ => new FrameMsg()))];

    public IWidget View() => new ProgressBar(Bar.Position);
}
```

`Step` solves the spring's equation exactly instead of integrating it, so a late frame
cannot destabilise it, and splitting a step in two gives the same result. Stiffness and
damping set the feel; damping of `2 * Math.Sqrt(Stiffness)` is the fastest approach with no
overshoot, and anything lower rings. Zero damping never settles.

### Subscriptions of nested components

Only the root model is asked for subscriptions. A component implements
`IHasSubscriptions` the same way, and the root includes them — the parent decides what
runs, as an Elm parent does with `Sub.batch` and `Sub.map`:

```csharp
public IReadOnlyList<(string Key, ISub Sub)> Subscriptions() => Sub.Batch(
    [("clock", Sub.Interval(TimeSpan.FromSeconds(1), _ => new TickMsg()))],
    Component.Subscriptions("prlist", PrList),   // "prlist/spinner" while it loads
    Component.Subscriptions("modal", Modal));    // nothing while Modal is null
```

`Component.Subscriptions` prefixes the child's keys (`"prlist/spinner"`), so two children
cannot collide, and contributes nothing for a null child. `Sub.Batch` concatenates and
rejects a duplicate key, which would otherwise mean one of the two silently never runs.
Pass a map function to tag a child's messages when two instances of the same component
would otherwise both react to them.

This is what a spinner on a page wants: the interval runs exactly while the page is in
the model and loading. A `Cmd.Tick` that re-arms itself on each tick stops for good the
first time the tick is routed elsewhere — to an open modal, say.

Subscriptions are built on System.Reactive, the framework's only runtime dependency.

## Which to reach for

Fetch a page of results, save a file, run a subprocess: a command. A clock, a file watcher,
a socket, anything that pushes: a subscription. If you find yourself returning a `Cmd.Tick`
that reschedules itself forever, that is a subscription wearing a disguise.
