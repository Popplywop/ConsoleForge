using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Terminal;
using ConsoleForge.Testing;
using ConsoleForge.Widgets;

namespace ConsoleForge.Tests.Core;

/// <summary>
/// A frame can be drawn at a size the model has not heard of yet: the frame timer looks at the terminal itself, and the
/// loop draws at the size of that moment. A model that adds up fixed rows to the height it knows is then too tall for a
/// window that just shrank. That crashed the app, and from the timer it took the process down with the terminal still in
/// raw mode and on the alternate screen.
/// </summary>
public class DrawAtTheWrongSizeTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Update waits on <paramref name="Go"/>, as slow work in it would.</summary>
    private sealed record Hold(TaskCompletionSource Started, ManualResetEventSlim Go);

    /// <summary>A top pane that takes the rows the model knows of, and a bar under it: all fixed, nothing to give way.</summary>
    private sealed record Model(Hold First, Hold Second, int Height = 10, bool Broken = false) : IModel
    {
        public ICmd? Init() => null;

        public Step Update(IMsg msg)
        {
            switch (msg)
            {
                case WindowResizeMsg r: return (this with { Height = r.Height }, null);
                case KeyMsg { Character: 'q' }: return (this, Cmd.Quit());
                case KeyMsg { Character: 'b' }: return (this with { Broken = true }, null);
                case KeyMsg { Character: '1' or '2' } k:
                    var hold = k.Character == '1' ? First : Second;
                    hold.Started.TrySetResult();
                    hold.Go.Wait(Patience, CancellationToken.None);
                    return (this, null);
                default: return (this, null);
            }
        }

        public IWidget View() => Broken
            ? throw new NotSupportedException("no view today")
            : new Container(Axis.Vertical,
            [
                new TextBlock($"height {Height}.") { Height = SizeConstraint.Fixed(Height - 1) },
                new TextBlock("bar") { Height = SizeConstraint.Fixed(1) },
            ]);
    }

    private static Hold NewHold() =>
        new(new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously), new ManualResetEventSlim());

    private static void Press(VirtualTerminal terminal, char c) => terminal.EnqueueKey(new KeyMsg(ConsoleKey.A, c));

    [Fact]
    public async Task TheTimerDrawsAShrunkWindow_BeforeTheModelHearsOfIt()
    {
        var (terminal, clock, hold) = (new VirtualTerminal(40, 10), new FrameClock(), NewHold());
        var run = App.RunWithFrameClock(new Model(hold, NewHold()), terminal, clock);
        Press(terminal, '1');
        await hold.Started.Task.WaitAsync(Patience, Ct);
        clock.Advance(FrameClock.Frame);
        int frames = terminal.FramesFlushed;

        // The loop is busy, so the resize waits in the queue while the timer finds the new size.
        terminal.SimulateResize(40, 7);
        clock.Advance(App.SizeCheckInterval);
        clock.Advance(FrameClock.Frame);
        Assert.True(terminal.FramesFlushed > frames, "the timer drew no frame");

        hold.Go.Set();
        Press(terminal, 'q');
        await run.WaitAsync(Patience, Ct);
        Assert.Contains("height 7.", terminal.ScreenContent);
    }

    [Fact]
    public async Task TheLoopDrawsAShrunkWindow_TheModelNeverHearsOf()
    {
        var (terminal, clock) = (new VirtualTerminal(40, 10), new FrameClock());
        // A filter that drops the resize leaves the model at the old height; the redraw still happens.
        var run = App.RunWithFrameClock(new Model(NewHold(), NewHold()), terminal, clock,
            filter: (_, m) => m is WindowResizeMsg { Height: < 10 } ? null : m);
        await terminal.WaitForFrames(1);

        terminal.SimulateResize(40, 7);
        Press(terminal, 'q');

        await run.WaitAsync(Patience, Ct);
        Assert.Contains("height 10.", terminal.ScreenContent);
    }

    [Fact]
    public async Task AFrameThatFailsOnTheTimer_EndsTheAppAsOneOnTheLoopDoes()
    {
        var (terminal, clock) = (new VirtualTerminal(40, 10), new FrameClock());
        var (first, second) = (NewHold(), NewHold());
        var run = App.RunWithFrameClock(new Model(first, second), terminal, clock);
        await terminal.WaitForFrames(1);

        // The change and the second hold are handled in one pass, so the loop cannot draw it: the timer does.
        Press(terminal, '1');
        await first.Started.Task.WaitAsync(Patience, Ct);
        Press(terminal, 'b');
        Press(terminal, '2');
        first.Go.Set();
        await second.Started.Task.WaitAsync(Patience, Ct);
        clock.Advance(App.SizeCheckInterval);
        second.Go.Set();

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => run.WaitAsync(Patience, Ct));
        Assert.Equal("no view today", Assert.IsType<NotSupportedException>(error.InnerException).Message);
    }
}
