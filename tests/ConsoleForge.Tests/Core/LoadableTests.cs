using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Testing;
using ConsoleForge.Widgets;

namespace ConsoleForge.Tests.Core;

public class LoadableTests
{
    private static readonly Loadable<int> Fresh = new("n");

    private static Task<int> Returns(int value) => Task.FromResult(value);

    // Runs the command the way the loop would, and hands back the message it produced.
    private static async Task<IMsg> Run(ICmd cmd) => await cmd();

    [Fact]
    public void ANewLoadable_IsIdle_AndHasAskedForNothing()
    {
        Assert.Equal(LoadStatus.Idle, Fresh.Status);
        Assert.Equal(0, Fresh.Request);
        Assert.False(Fresh.IsLoading);
    }

    [Fact]
    public async Task Load_IsLoading_AndItsReplyLoadsTheValue()
    {
        var (state, cmd) = Fresh.Load(_ => Returns(42));

        Assert.True(state.IsLoading);
        Assert.Equal(1, state.Request);

        var loaded = state.Handle(await Run(cmd));
        Assert.Equal(LoadStatus.Loaded, loaded.Status);
        Assert.Equal(42, loaded.Value);
        Assert.Null(loaded.Error);
    }

    [Fact]
    public async Task AThrowingFetch_FailsTheRequest_WithItsException()
    {
        var boom = new InvalidOperationException("503");
        var (state, cmd) = Fresh.Load(_ => throw boom);

        var failed = state.Handle(await Run(cmd));

        Assert.Equal(LoadStatus.Failed, failed.Status);
        Assert.Same(boom, failed.Error);
    }

    [Fact]
    public async Task AnAsyncFailure_FailsTheRequestToo()
    {
        var (state, cmd) = Fresh.Load(async _ => { await Task.Yield(); throw new TimeoutException(); });

        Assert.IsType<TimeoutException>(state.Handle(await Run(cmd)).Error);
    }

    [Fact]
    public async Task AReplyToAnOlderRequest_IsIgnored()
    {
        var (first, slow) = Fresh.Load(_ => Returns(1));
        var (second, fast) = first.Load(_ => Returns(2));

        var latest = second.Handle(await Run(fast));
        Assert.Equal(2, latest.Value);

        // The first request's reply arrives last and must not win.
        Assert.Same(latest, latest.Handle(await Run(slow)));
    }

    [Fact]
    public async Task AReplyWhileNotLoading_IsIgnored()
    {
        var (state, cmd) = Fresh.Load(_ => Returns(1));
        var reply = await Run(cmd);
        var loaded = state.Handle(reply);

        Assert.Same(loaded, loaded.Handle(reply));
    }

    [Fact]
    public async Task AnotherKeysResult_IsNotHandled()
    {
        var other = new Loadable<int>("other");
        var (state, _) = Fresh.Load(_ => Returns(1));
        var reply = await Run(other.Load(_ => Returns(9)).Cmd);

        Assert.False(state.Handles(reply));
        Assert.Same(state, state.Handle(reply));
        Assert.False(state.Handles(new KeyMsg(ConsoleKey.A, 'a')));
    }

    [Fact]
    public async Task TheLastValue_IsKept_ThroughAReloadAndAFailure()
    {
        var (s1, c1) = Fresh.Load(_ => Returns(7));
        var loaded = s1.Handle(await Run(c1));

        var (reloading, c2) = loaded.Load(_ => throw new Exception("down"));
        Assert.Equal(7, reloading.Value);
        Assert.True(reloading.IsLoading);

        var failed = reloading.Handle(await Run(c2));
        Assert.Equal(7, failed.Value);
        Assert.Equal(LoadStatus.Failed, failed.Status);
    }

    [Fact]
    public async Task ANewLoad_ClearsTheLastError()
    {
        var (s1, c1) = Fresh.Load(_ => throw new Exception("down"));
        var failed = s1.Handle(await Run(c1));

        Assert.Null(failed.Load(_ => Returns(1)).State.Error);
    }

    [Fact]
    public async Task LoadingThenFetch_AgreeOnTheRequest()
    {
        // The start-up pattern: state from Loading, command from Fetch in Init.
        var state = Fresh.Loading();
        var reply = await Run(state.Fetch(_ => Returns(5)));

        Assert.Equal(5, state.Handle(reply).Value);
    }

    [Fact]
    public void Fetch_ChangesNothing()
    {
        var state = Fresh.Loading();
        state.Fetch(_ => Returns(1));

        Assert.Equal(1, state.Request);
    }

    // ── Through App ───────────────────────────────────────────────────────────

    private sealed record Feed(Loadable<string> Greeting, TaskCompletionSource<string> Shown) : Model
    {
        private static Task<string> Fetch(CancellationToken _) => Task.FromResult("hello");

        public static Feed Initial(TaskCompletionSource<string> shown) =>
            new(new Loadable<string>("greeting").Loading(), shown);

        public override ICmd? Init() => Greeting.Fetch(Fetch);

        public override Step Update(IMsg msg)
        {
            if (Greeting.Handles(msg))
            {
                var next = this with { Greeting = Greeting.Handle(msg) };
                if (next.Greeting.Value is { } v) Shown.TrySetResult(v);
                return next;
            }
            return msg is KeyMsg { Key: ConsoleKey.Q } ? (this, Cmd.Quit()) : this;
        }

        public override IWidget View() => new TextBlock(Greeting.IsLoading ? "…" : Greeting.Value ?? "");
    }

    [Fact]
    public async Task App_LoadsAtStart_FromLoadingAndFetch()
    {
        var shown = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var terminal = new VirtualTerminal(20, 3);
        var run = App.Run(Feed.Initial(shown), terminal, Theme.Dark);

        Assert.Equal("hello", await shown.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));

        terminal.EnqueueKey(new KeyMsg(ConsoleKey.Q, 'q'));
        await run;
    }
}
