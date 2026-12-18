using System.Collections.Concurrent;
using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Testing;
using ConsoleForge.Widgets;

namespace ConsoleForge.Tests.Core;

/// <summary>
/// The filter handed to <see cref="App.Run"/> sees every message that would reach
/// <c>Update</c>, before it does, and may pass, replace or drop it.
/// </summary>
public class MessageFilterTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private sealed record AMsg : IMsg;
    private sealed record BMsg : IMsg;
    private sealed record CMsg : IMsg;
    private sealed record DMsg : IMsg;

    private static KeyMsg Key(char c) => new(ConsoleKey.A, c);

    /// <summary>
    /// Records every message. 'q' quits, 'p' changes the model (so it draws a frame), 'b' and
    /// 's' start a batch and a sequence of A, B and C.
    /// </summary>
    private sealed record Model(ConcurrentQueue<IMsg> Seen, int Count = 0) : IModel
    {
        public ICmd? Init() => null;

        public Step Update(IMsg msg)
        {
            Seen.Enqueue(msg);
            return msg switch
            {
                KeyMsg { Character: 'q' } => (this, Cmd.Quit()),
                KeyMsg { Character: 'p' } => (this with { Count = Count + 1 }, null),
                KeyMsg { Character: 'b' } => (this, Cmd.Batch(Cmd.Msg(new AMsg()), Cmd.Msg(new BMsg()), Cmd.Msg(new CMsg()))),
                KeyMsg { Character: 's' } => (this, Cmd.Sequence(Cmd.Msg(new AMsg()), Cmd.Msg(new BMsg()), Cmd.Msg(new CMsg()))),
                _ => (this, null),
            };
        }

        public IWidget View() => new TextBlock($"count {Count}");
    }

    private static async Task WaitFor(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + Patience;
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "condition never became true");
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }
    }

    private static List<T> Of<T>(ConcurrentQueue<IMsg> seen) => [.. seen.OfType<T>()];

    [Fact]
    public async Task APassedMessage_ReachesUpdate_AndTheFilterSawTheCurrentModel()
    {
        var seen = new ConcurrentQueue<IMsg>();
        var counts = new ConcurrentQueue<int>();
        var terminal = new VirtualTerminal(20, 4);
        var run = App.Run(new Model(seen), terminal, Theme.Dark, filter: (model, msg) =>
        {
            if (msg is KeyMsg { Character: 'p' or 'q' }) counts.Enqueue(((Model)model).Count);
            return msg;
        });
        await terminal.WaitForFrames(1);

        terminal.EnqueueKey(Key('p'));
        terminal.EnqueueKey(Key('p'));
        terminal.EnqueueKey(Key('q'));
        await run.WaitAsync(Patience, TestContext.Current.CancellationToken);

        Assert.Equal(3, seen.OfType<KeyMsg>().Count());
        Assert.Equal([0, 1, 2], counts); // each call saw the model the previous Update produced
    }

    [Fact]
    public async Task AReplacedMessage_ReachesUpdateInPlaceOfTheOriginal_AndIsNotFilteredAgain()
    {
        var seen = new ConcurrentQueue<IMsg>();
        var filtered = new ConcurrentQueue<IMsg>();
        var terminal = new VirtualTerminal(20, 4);
        var run = App.Run(new Model(seen), terminal, Theme.Dark, filter: (_, msg) =>
        {
            filtered.Enqueue(msg);
            return msg is KeyMsg { Character: 'x' } ? new DMsg() : msg;
        });
        await terminal.WaitForFrames(1);

        terminal.EnqueueKey(Key('x'));
        terminal.EnqueueKey(Key('q'));
        await run.WaitAsync(Patience, TestContext.Current.CancellationToken);

        Assert.Single(Of<DMsg>(seen));
        Assert.DoesNotContain(seen, m => m is KeyMsg { Character: 'x' });
        Assert.DoesNotContain(filtered, m => m is DMsg);
    }

    [Fact]
    public async Task ADroppedMessage_CausesNoUpdate_AndNoFrame()
    {
        var seen = new ConcurrentQueue<IMsg>();
        var terminal = new VirtualTerminal(20, 4);
        var run = App.Run(new Model(seen), terminal, Theme.Dark,
            filter: (_, msg) => msg is KeyMsg { Character: 'x' } ? null : msg);
        await terminal.WaitForFrames(1);
        // Let the start-up frames finish: nothing is dirty after them, so any later frame
        // can only come from the dropped message.
        await Task.Delay(100, TestContext.Current.CancellationToken);
        int frames = terminal.FramesFlushed;

        terminal.EnqueueKey(Key('x'));
        terminal.EnqueueKey(Key('x'));
        terminal.EnqueueKey(Key('q')); // handled in order, so the loop ending means both x were
        await run.WaitAsync(Patience, TestContext.Current.CancellationToken);

        Assert.DoesNotContain(seen, m => m is KeyMsg { Character: 'x' });
        Assert.Equal(frames, terminal.FramesFlushed);
    }

    [Fact]
    public async Task AQuit_CanBeHeldBack_ThenAllowed()
    {
        var seen = new ConcurrentQueue<IMsg>();
        var allow = false;
        var asked = 0;
        var terminal = new VirtualTerminal(20, 4);
        var run = App.Run(new Model(seen), terminal, Theme.Dark, filter: (_, msg) =>
        {
            if (msg is not QuitMsg) return msg;
            Interlocked.Increment(ref asked);
            return Volatile.Read(ref allow) ? msg : null;
        });
        await terminal.WaitForFrames(1);

        // The quit joins the queue when Update returns it. A key sent before then could be
        // ahead of it, so wait for the quit before sending the key that shows the loop outlived it.
        terminal.EnqueueKey(Key('q'));
        await WaitFor(() => Volatile.Read(ref asked) == 1);
        terminal.EnqueueKey(Key('p'));
        await WaitFor(() => seen.OfType<KeyMsg>().Count(k => k.Character == 'p') == 1);
        Assert.Equal(1, Volatile.Read(ref asked));
        Assert.False(run.IsCompleted, "the app quit although the filter dropped QuitMsg");

        Volatile.Write(ref allow, true);
        terminal.EnqueueKey(Key('q'));
        await run.WaitAsync(Patience, TestContext.Current.CancellationToken);
        Assert.Equal(2, Volatile.Read(ref asked));
    }

    [Fact]
    public async Task AQuitMsgReplacement_IsHandledAsQuit_AndNotFiltered()
    {
        var terminal = new VirtualTerminal(20, 4);
        var run = App.Run(new Model(new()), terminal, Theme.Dark, filter: (_, msg) => msg switch
        {
            QuitMsg => null,                         // would hold back any quit that is filtered
            KeyMsg { Character: 'x' } => new QuitMsg(),
            _ => msg,
        });
        await terminal.WaitForFrames(1);

        terminal.EnqueueKey(Key('x'));

        await run.WaitAsync(Patience, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task AQuit_ReplacedByAnotherMessage_ReachesUpdateAsThat()
    {
        var seen = new ConcurrentQueue<IMsg>();
        var terminal = new VirtualTerminal(20, 4);
        var run = App.Run(new Model(seen), terminal, Theme.Dark,
            filter: (_, msg) => msg is QuitMsg ? new DMsg() : msg);
        await terminal.WaitForFrames(1);

        terminal.EnqueueKey(Key('q'));
        await WaitFor(() => seen.OfType<DMsg>().Any());

        Assert.False(run.IsCompleted);
        terminal.CloseInput(); // the only other way out
        await run.WaitAsync(Patience, TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData('b')]
    [InlineData('s')]
    public async Task ABatchOrSequence_StillRuns_AndOnlyItsChildMessagesAreFiltered(char starter)
    {
        var seen = new ConcurrentQueue<IMsg>();
        var filtered = new ConcurrentQueue<IMsg>();
        var terminal = new VirtualTerminal(20, 4);
        var run = App.Run(new Model(seen), terminal, Theme.Dark, filter: (_, msg) =>
        {
            filtered.Enqueue(msg);
            return msg switch
            {
                AMsg => null,
                BMsg => new DMsg(),
                _ => msg,
            };
        });
        await terminal.WaitForFrames(1);

        terminal.EnqueueKey(Key(starter));
        await WaitFor(() => seen.OfType<CMsg>().Any() && seen.OfType<DMsg>().Any());
        terminal.EnqueueKey(Key('q'));
        await run.WaitAsync(Patience, TestContext.Current.CancellationToken);

        Assert.Empty(Of<AMsg>(seen));
        Assert.Empty(Of<BMsg>(seen));
        Assert.Single(Of<CMsg>(seen));
        Assert.Single(Of<DMsg>(seen));
        // The batch and sequence plumbing is the loop's own; the filter saw only the messages
        // a model would, and none of them twice.
        Assert.All(filtered, m => Assert.True(
            m is KeyMsg or WindowResizeMsg or AMsg or BMsg or CMsg or QuitMsg, m.GetType().Name));
        Assert.Single(Of<AMsg>(filtered));
        Assert.Single(Of<BMsg>(filtered));
    }

    [Fact]
    public async Task ADroppedResize_KeepsTheModelFromItOnly_TheScreenIsStillRedrawn()
    {
        var seen = new ConcurrentQueue<IMsg>();
        var terminal = new VirtualTerminal(20, 4);
        var run = App.Run(new Model(seen), terminal, Theme.Dark,
            filter: (_, msg) => msg is WindowResizeMsg ? null : msg);
        await terminal.WaitForFrames(1); // drawn although the initial resize never reached the model
        await Task.Delay(100, TestContext.Current.CancellationToken);

        int baseline = terminal.FramesFlushed;
        terminal.SimulateResize(15, 4);
        await terminal.WaitForFrames(baseline + 1).WaitAsync(Patience, TestContext.Current.CancellationToken);

        terminal.EnqueueKey(Key('q'));
        await run.WaitAsync(Patience, TestContext.Current.CancellationToken);
        Assert.Empty(Of<WindowResizeMsg>(seen));
    }

    [Fact]
    public async Task ADroppedInputClosed_StillEndsTheApp_WithoutReachingUpdate()
    {
        var seen = new ConcurrentQueue<IMsg>();
        var filtered = new ConcurrentQueue<IMsg>();
        var terminal = new VirtualTerminal(20, 4);
        var run = App.Run(new Model(seen), terminal, Theme.Dark, filter: (_, msg) =>
        {
            filtered.Enqueue(msg);
            return msg is InputClosedMsg ? null : msg;
        });
        await terminal.WaitForFrames(1);

        terminal.CloseInput();

        await run.WaitAsync(Patience, TestContext.Current.CancellationToken);
        Assert.Single(Of<InputClosedMsg>(filtered));
        Assert.Empty(Of<InputClosedMsg>(seen));
    }

    [Fact]
    public async Task AFilterThatThrows_IsReportedAsUpdateWouldBe()
    {
        var terminal = new VirtualTerminal(20, 4);
        var run = App.Run(new Model(new()), terminal, Theme.Dark, filter: (_, msg) =>
            msg is KeyMsg { Character: 'x' } ? throw new FormatException("filter broke") : msg);
        await terminal.WaitForFrames(1);

        terminal.EnqueueKey(Key('x'));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => run.WaitAsync(Patience, TestContext.Current.CancellationToken));
        Assert.IsType<FormatException>(ex.InnerException);
    }

    [Fact]
    public void EveryInternalFrameworkMessage_IsLoopOwned_AndNoOtherIs()
    {
        var types = typeof(App).Assembly.GetTypes()
            .Where(t => typeof(IMsg).IsAssignableFrom(t) && t is { IsClass: true, IsAbstract: false })
            // A generic message (LoadResult<T>) is checked as one closed over object: whether
            // the loop owns it cannot depend on its type argument.
            .Select(t => t.IsGenericTypeDefinition
                ? t.MakeGenericType([.. t.GetGenericArguments().Select(_ => typeof(object))])
                : t)
            .ToList();
        Assert.Contains(typeof(PrintAboveMsg), types);

        // Only the type matters, so no constructor needs to run.
        Assert.All(types, t => Assert.Equal(
            !t.IsVisible,
            App.IsLoopOwned((IMsg)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(t), container: true)));
        Assert.False(App.IsLoopOwned(new AMsg(), container: true)); // an app's own private message is filtered
        Assert.False(App.IsLoopOwned(new BatchMsg([]), container: false));
    }
}
