using System.Collections.Concurrent;
using System.Diagnostics;
using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Terminal;
using ConsoleForge.Testing;
using ConsoleForge.Widgets;

namespace ConsoleForge.Tests.Core;

/// <summary>
/// The frame timer runs only while a frame is owed. An idle app then sleeps, and every way of owing a frame has to start
/// the timer itself: a forgotten one is a frame that is never drawn.
/// <para>
/// The clock stands still unless a test advances it. A frame drawn by the event loop starts a frame's length in which
/// nothing more may be drawn, so whatever changes next is the timer's to draw.
/// </para>
/// </summary>
public class FrameTimerTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Reaches Update, changes nothing, and says it was there.</summary>
    private sealed record MarkerMsg(TaskCompletionSource Reached) : IMsg;

    /// <summary>Update waits on <paramref name="Go"/>, as slow work in it would.</summary>
    private sealed record SlowMsg(TaskCompletionSource Started, ManualResetEventSlim Go) : IMsg;

    /// <summary>Each one posts the next, so the queue is never empty.</summary>
    private sealed record FloodMsg : IMsg;

    private sealed record DoMsg(ICmd Cmd) : IMsg;

    private sealed record Model(int Count = 0) : IModel
    {
        public ICmd? Init() => null;

        public Step Update(IMsg msg)
        {
            switch (msg)
            {
                case KeyMsg { Character: 'q' }: return (this, Cmd.Quit());
                case KeyMsg { Character: '+' }: return (this with { Count = Count + 1 }, null);
                case FloodMsg: return (this with { Count = Count + 1 }, Cmd.Msg(new FloodMsg()));
                case DoMsg d: return (this, d.Cmd);
                case MarkerMsg m: m.Reached.TrySetResult(); return (this, null);
                case SlowMsg s:
                    s.Started.TrySetResult();
                    s.Go.Wait(Patience, CancellationToken.None);
                    return (this, null);
                default: return (this, null);
            }
        }

        public IWidget View() => new TextBlock($"count {Count}.");
    }

    /// <summary>A running app, just past a frame, with the clock standing still.</summary>
    private sealed class Running
    {
        public FrameClock Clock { get; } = new();
        public VirtualTerminal Terminal { get; } = new(40, 6);
        public Task Run { get; private set; } = Task.CompletedTask;
        private Action<IMsg> _post = _ => { };

        public static async Task<Running> Start(
            Viewport? viewport = null, Func<IMsg, bool>? keep = null,
            Func<Running, ProcessStartInfo, ExecResult>? runProcess = null, bool inspect = false,
            int fps = 30)
        {
            var app = new Running();
            // Messages reach the loop as commands do; the filter is the way in, turning a paste into the message meant.
            var carried = new ConcurrentQueue<IMsg>();
            app._post = m =>
            {
                carried.Enqueue(m);
                app.Terminal.EnqueueInput(new PasteInputEvent(""));
            };
            app.Run = App.RunWithFrameClock(new Model(), app.Terminal, app.Clock, viewport,
                filter: (_, m) => m is PasteMsg ? carried.TryDequeue(out var sent) ? sent : null
                    : keep is null || keep(m) ? m : null,
                runProcess: runProcess is null ? null : info => runProcess(app, info),
                getEnvironmentVariable: name => inspect && name == "CONSOLEFORGE_INSPECT" ? "1" : null,
                targetFps: fps);
            await app.Settle();
            Assert.Contains("count 0.", app.Terminal.ScreenContent);
            return app;
        }

        /// <summary>Wait until the loop has handled everything sent so far.</summary>
        public async Task Settle()
        {
            var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _post(new MarkerMsg(reached));
            await reached.Task.WaitAsync(Patience, Ct);
        }

        public async Task Send(IMsg msg)
        {
            _post(msg);
            await Settle();
        }

        /// <summary>
        /// Press + and then hold the loop inside a slow Update, both in one pass, so the loop does not get to draw in
        /// between. Returns what lets it go on.
        /// </summary>
        public async Task<Action> PressPlusThenHold()
        {
            var (first, second) = (Slow(), Slow());
            Post(first);
            await first.Started.Task.WaitAsync(Patience, Ct);
            Key('+');
            Post(second);
            first.Go.Set();
            await second.Started.Task.WaitAsync(Patience, Ct);
            return second.Go.Set;

            static SlowMsg Slow() =>
                new(new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously), new ManualResetEventSlim());
        }

        /// <summary>Send without waiting for it to be handled.</summary>
        public void Post(IMsg msg) => _post(msg);

        public async Task Do(ICmd cmd)
        {
            await Send(new DoMsg(cmd));
            await Settle(); // the command's own message is posted only when DoMsg is handled
        }

        public void Key(char c) => Terminal.EnqueueKey(new KeyMsg(ConsoleKey.A, c));

        public async Task Finish()
        {
            Key('q');
            await Run.WaitAsync(Patience, Ct);
        }

        /// <summary>
        /// Press +, and in the middle of the frame the timer draws for it, have the loop handle what
        /// <paramref name="send"/> sends, up to the first change that owes a frame. A frame looks at the size twice: before
        /// it reads the model, and after, as it starts to draw. The loop is held in one pass until then, so that it does
        /// not draw this frame itself, nor wait for it to end before it handles what is sent.
        /// </summary>
        public async Task PressPlusAndDuringItsFrame(Action send)
        {
            var release = await PressPlusThenHold();
            int reads = 0;
            Terminal.SizeRead = () =>
            {
                if (++reads < 2) return;
                Terminal.SizeRead = null;
                Clock.ForgetStarts();
                send();
                release();
                Clock.TimerStarted(Patience, Ct).GetAwaiter().GetResult();
            };
            Clock.Advance(FrameClock.Frame);
            Assert.True(reads >= 2, "the timer drew no frame");
        }

        /// <summary>Let time pass until the next frame is drawn, at most <paramref name="limit"/> ms.</summary>
        public void AdvanceToNextFrame(int limit)
        {
            int frames = Terminal.FramesFlushed;
            for (int ms = 0; ms < limit && Terminal.FramesFlushed == frames; ms++)
                Clock.Advance(TimeSpan.FromMilliseconds(1));
            Assert.Equal(frames + 1, Terminal.FramesFlushed);
        }

        /// <summary>
        /// Something is owed: nothing is drawn while the last frame is young, and one frame when it is not.
        /// </summary>
        public void AssertDrawnOneFrameLater(int framesBefore)
        {
            Clock.Advance(FrameClock.Frame - TimeSpan.FromMilliseconds(1));
            Assert.Equal(framesBefore, Terminal.FramesFlushed);
            Clock.Advance(TimeSpan.FromMilliseconds(1));
            Assert.Equal(framesBefore + 1, Terminal.FramesFlushed);
        }
    }

    [Fact]
    public async Task AnIdleApp_DoesNotWakeTheFrameTimer()
    {
        var app = await Running.Start();
        app.Clock.Advance(FrameClock.Frame); // whatever starting up left behind
        var (frames, firings, checks) = (app.Terminal.FramesFlushed, app.Clock.OneShotFirings, app.Clock.PeriodicFirings);

        for (int i = 0; i < 60; i++) app.Clock.Advance(TimeSpan.FromSeconds(1));

        Assert.Equal(firings, app.Clock.OneShotFirings);
        Assert.Equal(frames, app.Terminal.FramesFlushed);
        // The size check is all that is left.
        Assert.Equal(TimeSpan.FromMinutes(1) / App.SizeCheckInterval, app.Clock.PeriodicFirings - checks);
        await app.Finish();
    }

    [Fact]
    public async Task MessagesThatChangeNothing_DoNotWakeTheFrameTimer()
    {
        var app = await Running.Start();
        app.Clock.Advance(FrameClock.Frame);
        var firings = app.Clock.OneShotFirings;

        for (int i = 0; i < 20; i++) await app.Settle();
        app.Clock.Advance(FrameClock.Frame * 3);

        Assert.Equal(firings, app.Clock.OneShotFirings);
        await app.Finish();
    }

    [Fact]
    public async Task ABurstRightAfterAFrame_IsDrawnOnce_OneFrameLater()
    {
        var app = await Running.Start();
        var frames = app.Terminal.FramesFlushed;

        for (int i = 0; i < 50; i++) app.Key('+');
        await app.Settle();

        app.AssertDrawnOneFrameLater(frames);
        Assert.Contains("count 50.", app.Terminal.ScreenContent);
        await app.Finish();
    }

    [Fact]
    public async Task AQueueThatNeverEmpties_IsStillDrawn_AtTheFrameRate()
    {
        var app = await Running.Start();
        app.Clock.Advance(FrameClock.Frame);
        app.Clock.ForgetStarts();

        // The loop never gets to the end of a pass here, which is where it draws.
        app.Post(new FloodMsg());
        for (int i = 0; i < 10; i++)
        {
            await app.Clock.TimerStarted(Patience, Ct);
            // Until the timer is started again, nothing but this Advance can draw.
            app.AssertDrawnOneFrameLater(app.Terminal.FramesFlushed);
        }

        await app.Finish();
    }

    public static TheoryData<int, int, bool> FrameCosts()
    {
        var rows = new TheoryData<int, int, bool>();
        foreach (int fps in (int[])[30, 60])
            foreach (int cost in (int[])[0, 5, 12])
                foreach (bool flood in (bool[])[false, true])
                    rows.Add(fps, cost, flood);
        return rows;
    }

    [Theory]
    [MemberData(nameof(FrameCosts))]
    public async Task TheFrameRate_DoesNotDependOnWhatAFrameCosts(int fps, int cost, bool flood)
    {
        var app = await Running.Start(fps: fps);
        app.Clock.Advance(TimeSpan.FromSeconds(1));
        app.Clock.ForgetStarts();
        var starts = new List<DateTimeOffset>();
        app.Terminal.Writing = () =>
        {
            starts.Add(app.Clock.GetUtcNow());
            // The flood starts the timer again at once. Waited for, so that it is not setting it while time jumps.
            if (flood) app.Clock.TimerStarted(Patience, Ct).GetAwaiter().GetResult();
            app.Clock.Advance(TimeSpan.FromMilliseconds(cost));
        };

        int frames = app.Terminal.FramesFlushed;
        if (flood)
        {
            app.Post(new FloodMsg());
            await app.Clock.TimerStarted(Patience, Ct);
        }
        else
        {
            app.Key('+'); // the loop draws this one
            await app.Terminal.WaitForFrames(frames + 1).WaitAsync(Patience, Ct);
        }

        for (int i = 0; i < 20; i++)
        {
            if (!flood)
            {
                app.Key('+');
                await app.Settle();
            }
            app.AdvanceToNextFrame(limit: 100);
        }

        var gaps = starts.Zip(starts.Skip(1), (a, b) => (int)(b - a).TotalMilliseconds);
        Assert.All(gaps, gap => Assert.Equal(1000 / fps, gap));
        app.Terminal.Writing = null;
        await app.Finish();
    }

    [Theory]
    [InlineData(33)]
    [InlineData(50)]
    [InlineData(200)]
    public async Task FramesThatCostMoreThanTheirLength_LeaveTheLoopAPause(int cost)
    {
        var app = await Running.Start();
        app.Clock.Advance(TimeSpan.FromSeconds(1));
        app.Clock.ForgetStarts();
        // SetClipboard needs the render lock, so it is a message that frames drawn back to back would hold up.
        int inARow = 0;
        app.Terminal.Writing = () =>
        {
            if (++inARow > 1) return; // no pause: the test has failed, and must not go on forever
            app.Clock.TimerStarted(Patience, Ct).GetAwaiter().GetResult(); // by the flood, during the frame
            app.Clock.Advance(TimeSpan.FromMilliseconds(cost));
            app.Post(new DoMsg(Cmd.SetClipboard("copied")));
        };

        app.Post(new FloodMsg());
        await app.Clock.TimerStarted(Patience, Ct);
        app.AdvanceToNextFrame(limit: 100);
        for (int i = 1; i <= 10; i++)
        {
            // The clock stands still: everything asked for during the frame is done before the next one can start.
            await app.Settle();
            await app.Settle();
            await app.Settle();
            Assert.Equal(i, app.Terminal.ClipboardWrites.Count);
            var ended = app.Clock.GetUtcNow();
            app.Clock.ForgetStarts(); // the timer's own, for the pause
            inARow = 0;
            app.AdvanceToNextFrame(limit: 100);
            var pause = app.Clock.GetUtcNow() - ended - TimeSpan.FromMilliseconds(cost);
            Assert.InRange(pause, TimeSpan.FromMilliseconds(1), FrameClock.Frame / 4);
        }

        app.Terminal.Writing = null;
        await app.Finish();
    }

    [Fact]
    public async Task AFrameTooYoungByAHair_IsDrawnAMillisecondLater()
    {
        var hair = TimeSpan.FromTicks(1);
        var app = await Running.Start();
        app.Clock.Advance(FrameClock.Frame);
        var frames = app.Terminal.FramesFlushed;

        // The timer starts with the first key, and the frame a hair later: the timer fires a hair too early for the next.
        var release = await app.PressPlusThenHold();
        app.Clock.Advance(hair);
        release();
        await app.Terminal.WaitForFrames(frames + 1).WaitAsync(Patience, Ct);
        release = await app.PressPlusThenHold(); // held, or it could be the loop that reads the clock

        // By the time the timer is set again, the frame is no longer too young.
        app.Clock.Advance(FrameClock.Frame - hair - hair);
        app.Clock.AfterNextRead = () => app.Clock.Advance(hair);
        app.Clock.Advance(hair);
        Assert.Equal(frames + 1, app.Terminal.FramesFlushed);

        app.Clock.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal(frames + 2, app.Terminal.FramesFlushed);
        release();
        await app.Finish();
    }

    [Fact]
    public async Task ASlowUpdate_DoesNotHoldBackTheFrameOwedBeforeIt()
    {
        var app = await Running.Start();
        var frames = app.Terminal.FramesFlushed;

        var release = await app.PressPlusThenHold();

        app.AssertDrawnOneFrameLater(frames);
        Assert.Contains("count 1.", app.Terminal.ScreenContent);
        release();
        await app.Finish();
    }

    [Fact]
    public async Task ATimerThatFiresWhileAFrameIsTooYoung_StartsAgainForTheRest()
    {
        var app = await Running.Start();
        app.Clock.Advance(FrameClock.Frame);
        var frames = app.Terminal.FramesFlushed;

        // The timer starts for the first key, and the loop draws that key itself 10 ms later, at the end of the pass.
        var release = await app.PressPlusThenHold();
        app.Clock.Advance(TimeSpan.FromMilliseconds(10));
        release();
        await app.Terminal.WaitForFrames(frames + 1).WaitAsync(Patience, Ct);

        app.Key('+');
        await app.Settle();
        app.AssertDrawnOneFrameLater(frames + 1);
        Assert.Contains("count 2.", app.Terminal.ScreenContent);
        await app.Finish();
    }

    [Fact]
    public async Task AModelPublishedWhileTheTimerDrawsTheOldOne_GetsAFrame()
    {
        var app = await Running.Start();

        // In the timer's frame, after it read the model and before it takes the dirty flag, the loop publishes a new
        // model and marks it dirty, so the old model's frame takes the new one's flag.
        await app.PressPlusAndDuringItsFrame(() => app.Key('+'));
        Assert.Contains("count 1.", app.Terminal.ScreenContent);

        app.AssertDrawnOneFrameLater(app.Terminal.FramesFlushed);
        Assert.Contains("count 2.", app.Terminal.ScreenContent);
        await app.Finish();
    }

    [Fact]
    public async Task AThemeSetWhileTheTimerDraws_GetsAFrame()
    {
        // The redraw message SetTheme posts would hide a missed frame.
        var app = await Running.Start(keep: m => m is not RedrawMsg);

        await app.PressPlusAndDuringItsFrame(() => app.Post(new ThemeChangedMsg(Theme.Dracula)));

        app.AssertDrawnOneFrameLater(app.Terminal.FramesFlushed);
        await app.Finish();
    }

    [Fact]
    public async Task AThemeChange_RightAfterAFrame_IsDrawnOneFrameLater()
    {
        var app = await Running.Start(keep: m => m is not RedrawMsg);
        var frames = app.Terminal.FramesFlushed;

        await app.Send(new ThemeChangedMsg(Theme.Dracula));

        app.AssertDrawnOneFrameLater(frames);
        await app.Finish();
    }

    [Fact]
    public async Task ARedrawRequest_RightAfterAFrame_IsDrawnOneFrameLater()
    {
        var app = await Running.Start();
        var frames = app.Terminal.FramesFlushed;

        await app.Send(new RedrawMsg());

        app.AssertDrawnOneFrameLater(frames);
        await app.Finish();
    }

    [Fact]
    public async Task APrintedLine_RightAfterAFrame_IsDrawnOneFrameLater()
    {
        var app = await Running.Start(viewport: Viewport.Inline(2));
        var frames = app.Terminal.FramesFlushed;

        await app.Do(Cmd.Println("printed"));

        app.AssertDrawnOneFrameLater(frames);
        Assert.Contains("printed", app.Terminal.ScreenContent);
        await app.Finish();
    }

    [Fact]
    public async Task TheInspectorKey_RightAfterAFrame_IsDrawnOneFrameLater()
    {
        var app = await Running.Start(inspect: true);
        var frames = app.Terminal.FramesFlushed;

        app.Terminal.EnqueueKey(new KeyMsg(ConsoleKey.F12, null));
        await app.Settle();

        app.AssertDrawnOneFrameLater(frames);
        Assert.Contains("inspector", app.Terminal.ScreenContent);
        await app.Finish();
    }

    [Fact]
    public async Task AnEvictedImage_ReportedRightAfterAFrame_IsDrawnOneFrameLater()
    {
        var app = await Running.Start();
        var frames = app.Terminal.FramesFlushed;

        app.Terminal.EnqueueInput(new KittyGraphicsReplyEvent(7, "ENOENT:Put command refers to non-existent image"));
        await app.Settle();

        app.AssertDrawnOneFrameLater(frames);
        await app.Finish();
    }

    [Fact]
    public async Task AFrameThatFellDueWhileAChildHadTheTerminal_IsDrawnWhenItComesBack()
    {
        int framesWithChild = -1;
        var app = await Running.Start(runProcess: (a, _) =>
        {
            // The timer fires with nothing to draw on, and is not running any more when the child exits.
            int before = a.Terminal.FramesFlushed;
            a.Clock.Advance(FrameClock.Frame * 2);
            framesWithChild = a.Terminal.FramesFlushed - before;
            return new ExecResult(0, null);
        });

        app.Key('+');
        await app.Do(Cmd.Exec(new ProcessStartInfo("child"), _ => new RedrawMsg()));
        await app.Settle(); // behind the message for the child's exit

        Assert.Equal(0, framesWithChild);
        Assert.Contains("count 1.", app.Terminal.ScreenContent);

        // And the timer still works afterwards.
        app.Clock.Advance(FrameClock.Frame);
        app.Key('+');
        app.Key('+');
        await app.Settle();
        app.Clock.Advance(FrameClock.Frame);
        Assert.Contains("count 3.", app.Terminal.ScreenContent);
        await app.Finish();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ASizeNothingReported_IsDrawnByTheSizeCheck(bool inline)
    {
        var app = await Running.Start(viewport: inline ? Viewport.Inline(2) : null);
        app.Clock.Advance(FrameClock.Frame);
        var frames = app.Terminal.FramesFlushed;

        app.Terminal.ResizeSilently(30, 5);
        app.Clock.Advance(App.SizeCheckInterval);

        Assert.Equal(frames + 1, app.Terminal.FramesFlushed);
        Assert.Contains("count 0.", app.Terminal.ScreenContent);
        await app.Finish();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ASizeNothingReported_SeenWhileAFrameIsYoung_IsDrawnWhenItIsNot(bool inline)
    {
        // Frames of 250 ms. The loop draws one at 740 ms and the timer the next at 990, just before the size check at 1000,
        // which is too early to draw. The next check is at 1500.
        var app = await Running.Start(viewport: inline ? Viewport.Inline(2) : null, fps: 4);
        var frames = app.Terminal.FramesFlushed;
        app.Clock.Advance(TimeSpan.FromMilliseconds(250)); // over with the timer that starting up left behind
        app.Clock.Advance(TimeSpan.FromMilliseconds(490));
        app.Key('+');
        await app.Terminal.WaitForFrames(frames + 1).WaitAsync(Patience, Ct);
        app.Key('+');
        await app.Settle();
        app.Clock.Advance(TimeSpan.FromMilliseconds(250));
        Assert.Equal(frames + 2, app.Terminal.FramesFlushed);

        app.Terminal.ResizeSilently(40, 5);
        app.Clock.Advance(TimeSpan.FromMilliseconds(249));
        Assert.Equal(frames + 2, app.Terminal.FramesFlushed);
        app.Clock.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal(frames + 3, app.Terminal.FramesFlushed);
        await app.Finish();
    }

    [Fact]
    public async Task TheFirstFrame_DoesNotWaitForTheEventLoop()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var go = new ManualResetEventSlim();
        var terminal = new VirtualTerminal(40, 6);
        // The first message, the start-up size, is held in the filter.
        var run = Task.Run(() => App.RunWithFrameClock(new Model(), terminal, new FrameClock(), filter: (_, m) =>
        {
            started.TrySetResult();
            go.Wait(Patience, CancellationToken.None);
            return m;
        }), Ct);
        await started.Task.WaitAsync(Patience, Ct);

        Assert.Contains("count 0.", terminal.ScreenContent);
        go.Set();
        terminal.EnqueueKey(new KeyMsg(ConsoleKey.Q, 'q'));
        await run.WaitAsync(Patience, Ct);
    }

    [Fact]
    public async Task QuittingWithAFrameOwed_LeavesNoTimerBehind()
    {
        var app = await Running.Start();
        app.Key('+');
        await app.Finish();
        var (frames, firings, checks) = (app.Terminal.FramesFlushed, app.Clock.OneShotFirings, app.Clock.PeriodicFirings);

        app.Clock.Advance(TimeSpan.FromSeconds(10));

        Assert.Equal(frames, app.Terminal.FramesFlushed);
        Assert.Equal(firings, app.Clock.OneShotFirings);
        Assert.Equal(checks, app.Clock.PeriodicFirings);
    }

    [Fact]
    public async Task QuittingWhileTheTimerDraws_DoesNotThrowOnTheTimersThread()
    {
        var app = await Running.Start();

        // The quit reaches the loop while the frame is drawn, and the model has changed by the time it is done, so the
        // frame ends by starting a timer that is being disposed.
        await app.PressPlusAndDuringItsFrame(() =>
        {
            app.Key('+');
            app.Key('q');
        });

        await app.Run.WaitAsync(Patience, Ct);
    }

    [Fact]
    public void ASystemTimer_StartedAfterDispose_DoesNotThrow()
    {
        // What App relies on when a frame ends just after the app quit. Thrown on a timer thread, it would end the process.
        var timer = TimeProvider.System.CreateTimer(_ => { }, null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        timer.Dispose();
        Assert.False(timer.Change(FrameClock.Frame, Timeout.InfiniteTimeSpan));
    }
}
