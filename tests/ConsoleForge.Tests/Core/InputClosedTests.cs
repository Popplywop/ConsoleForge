using System.Collections.Concurrent;
using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Testing;
using ConsoleForge.Widgets;
using Microsoft.Extensions.Time.Testing;

namespace ConsoleForge.Tests.Core;

/// <summary>
/// When the terminal's input completes — a client disconnected — the app must end, so a
/// host serving many connections does not keep one app alive per client that left. The
/// model still sees <see cref="InputClosedMsg"/> and gets to finish its commands first.
/// </summary>
public class InputClosedTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private sealed record SavedMsg : IMsg;
    private sealed record TickMsg : IMsg;

    /// <summary>Records every message, and answers InputClosedMsg with a chosen command.</summary>
    private sealed record Model(ConcurrentQueue<IMsg> Seen, Func<ICmd?> OnClosed, bool Ticking = false)
        : IModel, IHasSubscriptions
    {
        public ICmd? Init() => null;

        public (IModel Model, ICmd? Cmd) Update(IMsg msg)
        {
            Seen.Enqueue(msg);
            return msg is InputClosedMsg ? (this, OnClosed()) : (this, null);
        }

        public IWidget View() => new TextBlock("app");

        public IReadOnlyList<(string Key, ISub Sub)> Subscriptions() =>
            Ticking ? [("tick", Sub.Interval(TimeSpan.FromMilliseconds(1), _ => new TickMsg()))] : [];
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

    [Fact]
    public async Task ClosedInput_EndsTheApp_EvenIfTheModelIgnoresIt()
    {
        var seen = new ConcurrentQueue<IMsg>();
        var terminal = new VirtualTerminal(20, 4);
        var run = App.Run(new Model(seen, () => null), terminal, Theme.Dark);
        await terminal.WaitForFrames(1);

        terminal.CloseInput();

        await run.WaitAsync(Patience, TestContext.Current.CancellationToken);
        Assert.Single(seen.OfType<InputClosedMsg>());
    }

    [Fact]
    public async Task ClosedInput_RunsTheModelsCommand_AndDeliversItsResult_BeforeEnding()
    {
        var seen = new ConcurrentQueue<IMsg>();
        var release = new TaskCompletionSource();
        var terminal = new VirtualTerminal(20, 4);
        var run = App.Run(
            new Model(seen, () => Cmd.Run(async _ => { await release.Task; return (IMsg)new SavedMsg(); })),
            terminal, Theme.Dark);
        await terminal.WaitForFrames(1);

        terminal.CloseInput();
        await WaitFor(() => seen.OfType<InputClosedMsg>().Any());

        // The save is still running: the app must wait for it.
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.False(run.IsCompleted, "the app ended with the model's command still running");

        release.SetResult();
        await run.WaitAsync(Patience, TestContext.Current.CancellationToken);
        Assert.Single(seen.OfType<SavedMsg>());
    }

    [Fact]
    public async Task ClosedInput_EndsTheApp_AfterTheGrace_WhenACommandNeverFinishes()
    {
        var time = new FakeTimeProvider();
        var seen = new ConcurrentQueue<IMsg>();
        var never = new TaskCompletionSource<IMsg>();
        var terminal = new VirtualTerminal(20, 4);
        var run = App.Run(new Model(seen, () => () => never.Task), terminal, Theme.Dark, timeProvider: time);
        await terminal.WaitForFrames(1);

        terminal.CloseInput();
        // The grace period starts before Update sees the message.
        await WaitFor(() => seen.OfType<InputClosedMsg>().Any());

        time.Advance(App.InputClosedGrace - TimeSpan.FromMilliseconds(1));
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.False(run.IsCompleted, "the app ended before the grace period was up");

        time.Advance(TimeSpan.FromMilliseconds(1));
        await run.WaitAsync(Patience, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ClosedInput_QuitFromTheModel_EndsTheAppAtOnce()
    {
        var never = new TaskCompletionSource<IMsg>();
        var terminal = new VirtualTerminal(20, 4);
        // A command that never finishes, then a quit: the quit wins.
        var run = App.Run(
            new Model(new(), () => Cmd.Batch(() => never.Task, Cmd.Quit())),
            terminal, Theme.Dark, timeProvider: new FakeTimeProvider());
        await terminal.WaitForFrames(1);

        terminal.CloseInput();

        await run.WaitAsync(Patience, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ClosedInput_StopsDrawing_AndStopsSubscriptions()
    {
        var seen = new ConcurrentQueue<IMsg>();
        var release = new TaskCompletionSource();
        var terminal = new VirtualTerminal(20, 4);
        var run = App.Run(
            new Model(seen, () => Cmd.Run(async _ => { await release.Task; return (IMsg)new SavedMsg(); }), Ticking: true),
            terminal, Theme.Dark);
        await WaitFor(() => seen.OfType<TickMsg>().Any());

        terminal.CloseInput();
        await WaitFor(() => seen.OfType<InputClosedMsg>().Any());
        int frames = terminal.FramesFlushed;
        // Ticks posted before the stop may still be queued; wait them out.
        await Task.Delay(50, TestContext.Current.CancellationToken);
        int ticks = seen.OfType<TickMsg>().Count();

        await Task.Delay(100, TestContext.Current.CancellationToken);
        Assert.Equal(ticks, seen.OfType<TickMsg>().Count());
        Assert.Equal(frames, terminal.FramesFlushed);

        release.SetResult();
        await run.WaitAsync(Patience, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ClosedInput_WaitsForAPendingDebounce()
    {
        var time = new FakeTimeProvider();
        var seen = new ConcurrentQueue<IMsg>();
        var terminal = new VirtualTerminal(20, 4);
        var run = App.Run(
            new Model(seen, () => Cmd.Debounce("save", TimeSpan.FromSeconds(1), _ => new SavedMsg())),
            terminal, Theme.Dark, timeProvider: time);
        await terminal.WaitForFrames(1);

        terminal.CloseInput();
        await WaitFor(() => seen.OfType<InputClosedMsg>().Any());
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.False(run.IsCompleted, "the app ended with a debounce window still open");

        time.Advance(TimeSpan.FromSeconds(1));
        await run.WaitAsync(Patience, TestContext.Current.CancellationToken);
        Assert.Single(seen.OfType<SavedMsg>());
    }
}
