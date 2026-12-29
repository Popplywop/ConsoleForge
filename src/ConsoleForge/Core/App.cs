using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Threading.Channels;

using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Terminal;

namespace ConsoleForge.Core;

/// <summary>
/// Main event loop for a ConsoleForge application.
/// <para>
/// Call <see cref="Run"/> to start the application. The method blocks
/// until the model issues <see cref="QuitMsg"/>, the user force-quits, or a terminal on
/// host streams loses its client (see <see cref="InputClosedMsg"/>).
/// The terminal is guaranteed to be restored (raw mode exited, alternate screen
/// exited) even if an unhandled exception occurs.
/// </para>
/// </summary>
public sealed class App
{
    private Theme _theme = Theme.Default;
    private bool _enableMouse;
    private bool _enableBracketedPaste;
    private bool _enableFocusReporting;

    /// <summary>
    /// Color capability of the terminal being drawn on: the terminal's own
    /// <see cref="ITerminal.ColorProfile"/> when it states one, otherwise detected from
    /// this process's environment. Set when <see cref="Run"/> starts.
    /// </summary>
    public ColorProfile ColorProfile { get; private set; } = ColorProfile.TrueColor;

    /// <summary>
    /// Whether the terminal's background is dark, which decides what
    /// <see cref="Color.Adaptive"/> colours draw as; null when nothing could say, which
    /// draws as dark. The renderer resolves it as it draws: it is never a message and the
    /// model never sees it. In order of preference: the <c>hasDarkBackground</c> argument of
    /// <see cref="Run"/>, the terminal's own <see cref="ITerminal.HasDarkBackground"/>, and,
    /// for a process-console <see cref="AnsiTerminal"/> that states nothing, an OSC 11 query
    /// made before raw mode begins (with <c>COLORFGBG</c> as the fallback). Set when
    /// <see cref="Run"/> starts and fixed for the run.
    /// </summary>
    public bool? HasDarkBackground { get; private set; }
    private bool? _hasDarkBackgroundOverride;
    private ITerminal? _terminal;
    private readonly Channel<IMsg> _channel = Channel.CreateUnbounded<IMsg>();
    private readonly Renderer _renderer = new();
    private TimeProvider _time = TimeProvider.System;

    // The clock behind the frame timer. Not _time: a test of an app that passes a fake clock, and never advances it,
    // still expects frames.
    private TimeProvider _frameClock = TimeProvider.System;
    private Viewport _viewport = Viewport.FullScreen;
    private Func<IModel, IMsg, IMsg?>? _filter;

    // Where the environment is read from, so a test need not change the process's own.
    private Func<string, string?> _getEnvironmentVariable = Environment.GetEnvironmentVariable;

    // Null unless CONSOLEFORGE_INSPECT=1 when Run started. Everything the inspector costs
    // sits behind this check.
    private Inspector? _inspector;

    /// <summary>The rows the app draws on a terminal <paramref name="terminalHeight"/> rows tall.</summary>
    private int ViewHeight(int terminalHeight) => _viewport.RowsOn(terminalHeight);

    /// <summary>
    /// Run the application asynchronously. Returns when the model produces a <see cref="QuitMsg"/>,
    /// or once the terminal's input has completed and the model's last commands have run
    /// (<see cref="InputClosedMsg"/>).
    /// </summary>
    /// <param name="model">Initial model. <c>Init()</c> is called before the loop starts.</param>
    /// <param name="terminal">
    /// Optional terminal override. If null, a new <see cref="AnsiTerminal"/> is created.
    /// Pass a <c>VirtualTerminal</c> (from the test assembly) for testing.
    /// </param>
    /// <param name="theme">Theme to use. Defaults to <see cref="Theme.Default"/>.</param>
    /// <param name="targetFps">
    /// The most frames drawn in a second (1–60). Default 30. A frame is drawn only when something changed.
    /// </param>
    /// <param name="enableMouse">
    /// Enable terminal mouse tracking. Off by default: it is not universally supported,
    /// and while enabled the terminal's own selection and copy are taken over.
    /// </param>
    /// <param name="timeProvider">
    /// Clock backing ticks and rate limits. Defaults to <see cref="TimeProvider.System"/>;
    /// pass a fake to drive time deterministically in tests.
    /// </param>
    /// <param name="enableBracketedPaste">
    /// Deliver pastes as one <see cref="PasteMsg"/> instead of a <see cref="KeyMsg"/> per
    /// character, so a pasted line break cannot press Enter. Off by default because the
    /// model must handle <see cref="PasteMsg"/> for pasting to keep working.
    /// </param>
    /// <param name="viewport">
    /// Where to draw. Defaults to <see cref="Viewport.FullScreen"/>, the alternate screen;
    /// <see cref="Viewport.Inline"/> draws a few rows under the shell prompt instead.
    /// </param>
    /// <param name="filter">
    /// Called on the event loop with the current model and each message that would reach
    /// <c>Update</c>, before it does. Return the message to pass it on, another message to
    /// replace it, or null to drop it: a dropped message causes no <c>Update</c>, no
    /// command and no redraw. A replacement is handled as whatever it is and is not
    /// filtered again. <see cref="QuitMsg"/> is filtered before the loop acts on it, so
    /// returning null holds a quit back (to confirm it first, say). The loop's own
    /// messages, which never reach the model (batch and sequence dispatch, debounce and
    /// throttle, <see cref="Cmd.Exec"/>, <see cref="Cmd.Suspend"/>, graphics replies), are
    /// not filtered; the messages a batch or sequence delivers are. Dropping
    /// <see cref="InputClosedMsg"/> does not keep the app alive, and dropping
    /// <see cref="WindowResizeMsg"/> keeps it from the model only: the screen is still
    /// redrawn at the new size.
    /// <para>
    /// The filter must be pure: it cannot change state, so it does not open a second update
    /// path. It sees the model, never replaces it. An exception it throws is handled as one
    /// from <c>Update</c> is. With no filter, messages are not touched.
    /// </para>
    /// </param>
    /// <param name="enableFocusReporting">
    /// Deliver <see cref="TerminalFocusChangedMsg"/> when the terminal window gains or loses
    /// focus. Off by default. A terminal without support sends nothing, so assume the
    /// window is focused until a message says otherwise; tmux needs
    /// <c>set -g focus-events on</c>.
    /// </param>
    /// <param name="hasDarkBackground">
    /// Whether the terminal's background is dark, for <see cref="Color.Adaptive"/>. Null, the
    /// default, finds out: the terminal's own answer, or an OSC 11 query on the process
    /// console, or unknown (drawn as dark). Pass
    /// <see cref="TerminalCapabilities.HasDarkBackground"/> from an earlier probe to skip
    /// the query, or a value to force one for a screenshot or a test.
    /// </param>
    /// <exception cref="ArgumentException">
    /// <paramref name="enableMouse"/> with an inline <paramref name="viewport"/>, which
    /// cannot map mouse reports to its rows.
    /// </exception>
    public static Task Run(
        IModel model,
        ITerminal? terminal = null,
        Theme? theme = null,
        int targetFps = 30,
        bool enableMouse = false,
        TimeProvider? timeProvider = null,
        bool enableBracketedPaste = false,
        Viewport? viewport = null,
        Func<IModel, IMsg, IMsg?>? filter = null,
        bool enableFocusReporting = false,
        bool? hasDarkBackground = null)
    {
        viewport ??= Viewport.FullScreen;
        if (viewport.IsInline && enableMouse)
            throw new ArgumentException(
                "Mouse tracking is not available in an inline viewport: mouse reports give screen rows, and the viewport does not know which screen row it starts on.",
                nameof(enableMouse));

        var program = new App
        {
            _viewport = viewport,
            _filter = filter,
            _theme = theme ?? Theme.Default,
            _enableMouse = enableMouse,
            _enableBracketedPaste = enableBracketedPaste,
            _enableFocusReporting = enableFocusReporting,
            _hasDarkBackgroundOverride = hasDarkBackground,
            _time = timeProvider ?? TimeProvider.System
        };
        return program.RunInternal(model, terminal, targetFps);
    }

    /// <summary>
    /// <see cref="Run"/> with the process launcher behind <see cref="Cmd.Exec"/>, or the
    /// process stop behind <see cref="Cmd.Suspend"/>, replaced: a test sees the terminal as
    /// a child process or the shell would, and chooses what happens.
    /// </summary>
    internal static Task RunWithJobControl(
        IModel model, ITerminal terminal,
        Func<ProcessStartInfo, ExecResult>? runProcess = null, Func<bool>? stopProcess = null,
        Viewport? viewport = null, bool enableMouse = false, bool enableBracketedPaste = false,
        bool enableFocusReporting = false)
    {
        var program = new App
        {
            _viewport = viewport ?? Viewport.FullScreen,
            _enableMouse = enableMouse,
            _enableBracketedPaste = enableBracketedPaste,
            _enableFocusReporting = enableFocusReporting,
            _runProcess = runProcess ?? RunProcess,
            _stopProcess = stopProcess ?? StopProcess,
        };
        return program.RunInternal(model, terminal, targetFps: 30);
    }

    /// <summary>
    /// <see cref="Run"/> reading environment variables through
    /// <paramref name="getEnvironmentVariable"/> instead of the process's own.
    /// </summary>
    internal static Task RunWithEnvironment(
        IModel model, ITerminal terminal, Func<string, string?> getEnvironmentVariable)
        => new App { _getEnvironmentVariable = getEnvironmentVariable }
            .RunInternal(model, terminal, targetFps: 30);

    /// <summary>
    /// <see cref="Run"/> on <paramref name="clock"/> for everything, the frame timer included: no frame is drawn late
    /// until a test advances the clock.
    /// </summary>
    internal static Task RunWithFrameClock(
        IModel model, ITerminal terminal, TimeProvider clock,
        Viewport? viewport = null, Func<IModel, IMsg, IMsg?>? filter = null,
        Func<ProcessStartInfo, ExecResult>? runProcess = null, Func<string, string?>? getEnvironmentVariable = null,
        int targetFps = 30)
        => new App
        {
            _time = clock,
            _frameClock = clock,
            _viewport = viewport ?? Viewport.FullScreen,
            _filter = filter,
            _runProcess = runProcess ?? RunProcess,
            _getEnvironmentVariable = getEnvironmentVariable ?? Environment.GetEnvironmentVariable,
        }.RunInternal(model, terminal, targetFps);

    private Func<ProcessStartInfo, ExecResult> _runProcess = RunProcess;

    // Returns once the process is continued; null where there is no job control.
    private Func<bool>? _stopProcess = StopProcess;

    /// <summary>Update the active theme at runtime. Forces a re-render.</summary>
    public void SetTheme(Theme theme)
    {
        _theme = theme;
        _renderer.MarkDirty();
        _channel.Writer.TryWrite(new RedrawMsg());
    }

    /// <summary>
    /// How long an app whose terminal has gone (<see cref="InputClosedMsg"/>) waits for the
    /// commands still running before <see cref="Run"/> returns anyway.
    /// </summary>
    public static readonly TimeSpan InputClosedGrace = TimeSpan.FromSeconds(5);

    // ── Internal ──────────────────────────────────────────────────────

    private volatile bool _quitting;

    // Set when the terminal's input completes: nobody is watching any more, so nothing is
    // drawn, and the loop ends as soon as no command is left running.
    private volatile bool _inputClosed;

    // 1 from the moment the terminal is asked for the clipboard until a reply arrives: only
    // then is a reply delivered, so text a program printed to the terminal cannot pose as one.
    // Written on the loop thread, taken on the terminal's input thread.
    private int _clipboardRequested;

    // Commands awaited off the loop thread. Read with the channel empty to decide whether
    // anything can still arrive after the terminal has gone.
    private int _commandsRunning;
    private readonly object _renderLock = new();
    private readonly CancellationTokenSource _cts = new();

    /// <summary>Current model, updated by the event loop, read by the frame timer.</summary>
    private IModel? _currentModel;

    /// <summary>Active subscriptions: key → linked CancellationTokenSource.</summary>
    private readonly Dictionary<string, CancellationTokenSource> _activeSubs = [];
    private readonly Dictionary<string, DateTimeOffset> _throttleGates = [];
    private readonly Dictionary<string, CancellationTokenSource> _pendingDebounces = [];
    private readonly object _rateLimitLock = new();

    private async Task RunInternal(IModel model, ITerminal? terminal, int targetFps)
    {
        var ownTerminal = terminal is null;
        _terminal = terminal ?? new AnsiTerminal();
        ColorProfile = ResolveColorProfile(_terminal, _getEnvironmentVariable);
        if (_getEnvironmentVariable("CONSOLEFORGE_INSPECT") == "1")
            _renderer.Inspector = _inspector = new Inspector();
        HasDarkBackground = ResolveHasDarkBackground(_hasDarkBackgroundOverride, _terminal);

        HotReload.Register(this);
        try
        {
            _terminal.EnterRawMode();
            if (_viewport.IsInline) _renderer.UseInlineViewport(sizeToContent: _viewport.Height is null);
            else _terminal.EnterAlternateScreen();
            // Hide cursor once for the whole session — shown again in finally
            _terminal.SetCursorVisible(false);
            if (_enableMouse) _terminal.EnableMouse();
            if (_enableBracketedPaste) _terminal.EnableBracketedPaste();
            if (_enableFocusReporting) _terminal.EnableFocusReporting();

            // Send initial resize
            _channel.Writer.TryWrite(new WindowResizeMsg(_terminal.Width, ViewHeight(_terminal.Height)));

            // Subscribe to resize events
            _terminal.Resized += (_, e) =>
                _channel.Writer.TryWrite(new WindowResizeMsg(e.Width, ViewHeight(e.Height)));

            // Subscribe to input stream. Completion, or an error, means the terminal has gone.
            _terminal.Input.Subscribe(onNext: ev =>
            {
                if (ev is KeyInputEvent k)
                    _channel.Writer.TryWrite(k.Key);
                else if (ev is ResizeInputEvent r)
                    _channel.Writer.TryWrite(new WindowResizeMsg(r.Width, ViewHeight(r.Height)));
                else if (ev is MouseInputEvent m)
                    _channel.Writer.TryWrite(m.Mouse);
                else if (ev is PasteInputEvent p)
                    _channel.Writer.TryWrite(new PasteMsg(p.Text));
                // Only when asked for: a program that ran earlier may have left the mode on.
                else if (ev is FocusInputEvent f && _enableFocusReporting)
                    _channel.Writer.TryWrite(f.Focus);
                // Only when asked for, and only the first: see _clipboardRequested.
                else if (ev is ClipboardInputEvent clip && Interlocked.Exchange(ref _clipboardRequested, 0) == 1)
                    _channel.Writer.TryWrite(clip.Clipboard);
                else if (ev is KittyGraphicsReplyEvent { ImageId: { } imageId } reply)
                    _channel.Writer.TryWrite(new GraphicsReplyMsg(imageId, reply.Message));
            },
            onError: _ => _channel.Writer.TryWrite(new InputClosedMsg()),
            onCompleted: () => _channel.Writer.TryWrite(new InputClosedMsg()));

            // Init model
            var initCmd = model.Init();
            DispatchCmd(initCmd);
            Volatile.Write(ref _currentModel, model);
            ReconcileSubscriptions(model);

            _frameLength = TimeSpan.FromMilliseconds(1000 / Math.Clamp(targetFps, 1, 60));
            using var timer = _frameClock.CreateTimer(_ => DrawOnTimer(OnFrameTimer), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            _frameTimer = timer;
            _renderer.FrameOwed = () => ScheduleFrame();
            timer.Change(TimeSpan.Zero, Timeout.InfiniteTimeSpan); // the first frame
            using var sizeTimer = _frameClock.CreateTimer(_ => DrawOnTimer(RenderFrame), null, SizeCheckInterval, SizeCheckInterval);

            // Event loop.
            //
            // Each pass waits for one message, then drains everything already queued
            // behind it before drawing. Input arrives far faster than a frame can be
            // drawn — key auto-repeat alone outruns it — and a frame per event throws
            // away almost all of that work, since only the final state is ever seen.
            // Draining is self-regulating: while the loop keeps up, each pass handles
            // a single message and draws immediately; when it falls behind, the queue
            // batches and the intermediate frames are skipped instead of queueing up.
            IModel currentModel = model;
            CancellationTokenSource? closedDeadline = null;
            while (true)
            {
                IMsg msg;
                try
                {
                    msg = await _channel.Reader.ReadAsync(closedDeadline?.Token ?? _cts.Token);
                }
                catch (OperationCanceledException)
                {
                    break;
                }

                try
                {
                    while (true)
                    {
                        var replaced = false;

                        if (msg is InputClosedMsg)
                        {
                            if (_inputClosed) goto next; // completion and a failed write can both report it
                            // Before the filter: that the app ends is the framework's rule,
                            // and a filter that drops the message must not undo it.
                            closedDeadline = BeginInputClosed();
                        }

                        if (_filter is not null && !IsLoopOwned(msg, container: true))
                        {
                            var passed = ApplyFilter(msg, currentModel);
                            if (passed is null) goto next;
                            replaced = !ReferenceEquals(passed, msg);
                            msg = passed;
                        }

                        if (msg is QuitMsg) goto quit;

                        // A run of resizes is drawn once, at its end — but before anything
                        // else, so every other message still sees the resize it followed.
                        if (msg is not WindowResizeMsg) DrawPendingResize(currentModel);

                        if (!TryHandleLoopMsg(msg))
                        {
                            var inner = msg switch
                            {
                                BatchMsg bm => bm.Messages,
                                SequenceMsg sm => sm.Messages,
                                _ => null
                            };

                            if (inner is null)
                            {
                                ProcessMsg(msg, ref currentModel);
                            }
                            else
                            {
                                foreach (var child in inner)
                                {
                                    // A replacement is not filtered again, whatever it carries.
                                    var m = child;
                                    if (_filter is not null && !replaced && !IsLoopOwned(m, container: false))
                                    {
                                        var passed = ApplyFilter(m, currentModel);
                                        if (passed is null) continue;
                                        m = passed;
                                    }

                                    if (m is QuitMsg) goto quit;
                                    if (m is not WindowResizeMsg) DrawPendingResize(currentModel);
                                    if (TryHandleLoopMsg(m)) continue;
                                    ProcessMsg(m, ref currentModel);
                                }
                            }
                        }

                    next:
                        // Take whatever else is already waiting — including messages
                        // the handlers above just queued — so the burst costs one frame.
                        if (!_channel.Reader.TryRead(out msg!)) break;
                    }

                    // The terminal has gone and the queue is empty: if nothing is running
                    // that could still post a message, there is nothing left to wait for.
                    if (_inputClosed && NothingRunning()) goto quit;

                    if (!DrawPendingResize(currentModel))
                        RenderFrame();
                    continue;
                quit:
                    break;
                }
                catch (Exception ex)
                {
                    // Re-throw wrapped; finally block handles terminal cleanup.
                    throw new InvalidOperationException($"Unhandled exception in event loop: {ex.Message}", ex);
                }
            }

            // Stop the timers before tearing down the terminal so no
            // further frames can be written to the normal screen after
            // ExitAlternateScreen is called.
            _quitting = true;
            _cts.Cancel();
            timer.Dispose();
            sizeTimer.Dispose();
            closedDeadline?.Dispose();
        }
        finally
        {
            HotReload.Unregister(this);
            _quitting = true;
            _cts.Cancel();
            StopAllSubscriptions();
            lock (_rateLimitLock)
            {
                foreach (var pending in _pendingDebounces.Values) pending.Dispose();
                _pendingDebounces.Clear();
                _throttleGates.Clear();
            }
            if (_terminal is not null)
            {
                // Remove any pixel graphics before the terminal goes away. They are not
                // cells, so exiting the alternate screen need not take them with it, and
                // under tmux they were passed through to the outer terminal, which tmux
                // will never repaint over. Left behind, they outlive the process.
                // Inline, no raw region was ever drawn (see Viewport).
                var rawCleanup = _viewport.IsInline ? null : _renderer.BuildRawCleanup();
                if (rawCleanup is not null)
                {
                    try { _terminal.Write(rawCleanup); _terminal.Flush(); }
                    catch { /* teardown is best-effort; never mask the original failure */ }
                }

                // Leave the last frame where it is, or erase it, with the cursor where the
                // shell's next output belongs. Under the lock: a frame still being written
                // would move the cursor after this placed it.
                string? endInline;
                lock (_renderLock)
                {
                    // Lines printed in the app's last moments, Println then Quit, have no
                    // frame left to carry them: draw one more.
                    if (_renderer.HasPendingPrint && Volatile.Read(ref _currentModel) is { } last)
                    {
                        try
                        {
                            _renderer.Render(last.View(), _terminal.Width, ViewHeight(_terminal.Height), _theme, ColorProfile, HasDarkBackground);
                            _renderer.Flush(_terminal);
                        }
                        catch { /* teardown is best-effort; never mask the original failure */ }
                    }
                    endInline = _renderer.EndInlineViewport(_viewport.ClearOnExit);
                }
                if (endInline is not null)
                {
                    try { _terminal.Write(endInline); _terminal.Flush(); }
                    catch { /* teardown is best-effort; never mask the original failure */ }
                }

                if (_enableMouse) _terminal.DisableMouse();
                if (_enableBracketedPaste) _terminal.DisableBracketedPaste();
                if (_enableFocusReporting) _terminal.DisableFocusReporting();
                // Before the cursor is shown: that call flushes the buffer, and the shape
                // reset goes out with it. Under the lock a frame being written finishes first.
                lock (_renderLock)
                {
                    try { _renderer.ResetCursorShape(_terminal); }
                    catch { /* teardown is best-effort; never mask the original failure */ }
                }
                _terminal.SetCursorVisible(true); // Restore cursor before exiting
            }
            if (ownTerminal)
                _terminal?.Dispose();
        }
    }

    /// <summary>
    /// The terminal has gone. Stop drawing and stop subscriptions, which would otherwise
    /// post forever, and start the grace period. The message itself still goes to
    /// <c>Update</c>, and its command still runs.
    /// </summary>
    private CancellationTokenSource BeginInputClosed()
    {
        _inputClosed = true;
        StopAllSubscriptions();
        var deadline = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
        _ = CancelAfter(deadline);
        return deadline;

        // Not CancelAfter on the source: that uses the system clock, and tests drive time.
        async Task CancelAfter(CancellationTokenSource cts)
        {
            try
            {
                await Task.Delay(InputClosedGrace, _time, cts.Token);
                cts.Cancel();
            }
            catch (OperationCanceledException) { }
            catch (ObjectDisposedException) { }
        }
    }

    private bool NothingRunning()
    {
        if (Volatile.Read(ref _commandsRunning) > 0) return false;
        lock (_rateLimitLock) return _pendingDebounces.Count == 0;
    }

    /// <summary>
    /// After the terminal has gone, wake the loop when the last piece of work finishes:
    /// with the queue empty, it would otherwise wait for a message that never comes.
    /// </summary>
    private void WakeIfDrained()
    {
        if (_inputClosed && NothingRunning())
            _channel.Writer.TryWrite(new WorkDrainedMsg());
    }

    // Set while a process run by Cmd.Exec has the terminal.
    private volatile bool _released;

    private bool Drawing => !_quitting && !_inputClosed && !_released;

    // ── Frames ────────────────────────────────────────────────────────
    //
    // The event loop draws at the end of each pass. Three things keep it from drawing the newest state then: the last
    // frame is younger than a frame, the pass goes on and on (a long Update, a queue that never empties), or a frame was
    // being drawn while the state changed. The frame timer draws in those cases. It is one-shot, so that an app nobody
    // touches sleeps, which leaves nothing to repair a frame that was forgotten. Hence the rule that Renderer.FrameOwed
    // enforces in one place: whenever the renderer is marked dirty, the timer is running.

    /// <summary>
    /// How often to look for a new terminal size that nothing reported: a host whose <c>GetSize</c> changed without a
    /// <c>NotifyResize</c>, an <see cref="ITerminal"/> that never raises <c>Resized</c>, a window resized while the
    /// process was stopped. Slow, since it is what wakes an idle app. The new size is drawn at the check, or as soon as
    /// the frame rate allows after it: within this and one frame's length of the change.
    /// </summary>
    internal static readonly TimeSpan SizeCheckInterval = TimeSpan.FromMilliseconds(500);

    private ITimer? _frameTimer;
    private TimeSpan _frameLength;

    // When the next frame may be drawn, as a timestamp of _frameClock. 0: now.
    private long _nextFrameAt;

    // 1 from the frame timer's start until its frame. Set at first, for the first frame.
    private int _frameScheduled = 1;

    /// <summary>
    /// Run <paramref name="draw"/> for a timer. An exception that left the callback would end the process on the spot,
    /// with no teardown: the shell would get a terminal in raw mode, on the alternate screen, reporting the mouse. The
    /// event loop throws it instead.
    /// </summary>
    private void DrawOnTimer(Action draw)
    {
        try { draw(); }
        catch (Exception ex) { _channel.Writer.TryWrite(new DrawFailedMsg(ex)); }
    }

    private void OnFrameTimer()
    {
        lock (_renderLock)
        {
            // Before RenderFrame looks at the dirty flag, and with a full fence: whoever sets the flag after that look
            // then finds the timer not running, and starts it. Only with the lock held, so that while a slow terminal
            // blocks a frame, one thread waits here and not one more for every frame's length.
            Interlocked.Exchange(ref _frameScheduled, 0);
            RenderFrame();
        }
    }

    /// <summary>
    /// Have the frame timer draw after <paramref name="wait"/>, unless it is already running. Null, from whoever marked
    /// the renderer dirty, is as soon as the frame rate allows. If it allows a frame now, the loop is about to draw it
    /// itself, and the timer, a frame's length from now, is for when it does not get there. Safe from any thread.
    /// </summary>
    private void ScheduleFrame(TimeSpan? wait = null)
    {
        if (Interlocked.Exchange(ref _frameScheduled, 1) == 1) return;

        var delay = wait ?? UntilNextFrame();
        if (delay <= TimeSpan.Zero) delay = _frameLength;
        // Timers count whole milliseconds and drop the rest, which would fire just too early. After Dispose this does
        // nothing: the app is quitting.
        _frameTimer?.Change(TimeSpan.FromMilliseconds(Math.Ceiling(delay.TotalMilliseconds)), Timeout.InfiniteTimeSpan);
    }

    private TimeSpan UntilNextFrame() =>
        _frameClock.GetElapsedTime(_frameClock.GetTimestamp(), Volatile.Read(ref _nextFrameAt));

    /// <summary>
    /// Call before <c>View</c>: frames are counted from start to start, so what a frame costs does not lower the rate.
    /// </summary>
    private void FrameStarts() => Volatile.Write(ref _nextFrameAt, FromNow(_frameLength));

    /// <summary>
    /// Call when the frame is on the terminal. After one that took its whole length or more, the next is already due, and
    /// frames drawn back to back would never let go of the render lock, which the loop needs for some messages. So there
    /// is always a pause, short enough to cost no frames until drawing takes nearly all of a frame's length.
    /// </summary>
    private void FrameEnds() =>
        Volatile.Write(ref _nextFrameAt, Math.Max(Volatile.Read(ref _nextFrameAt), FromNow(_frameLength / 8)));

    private long FromNow(TimeSpan time) =>
        _frameClock.GetTimestamp() + (long)(time.TotalSeconds * _frameClock.TimestampFrequency);

    /// <summary>
    /// Draw a frame if there is anything new to show. If the last frame is younger than the frame budget, leave it to the
    /// frame timer, which caps output at the target rate while keeping latency below one frame interval.
    /// </summary>
    private void RenderFrame()
    {
        lock (_renderLock)
        {
            if (_terminal is null || !Drawing) return;

            NoteTerminalSize();
            if (!_renderer.IsDirty) return;

            var wait = UntilNextFrame();
            if (wait > TimeSpan.Zero)
            {
                ScheduleFrame(wait);
                return;
            }

            // Read the model under the lock, not before waiting for it. The frame timer used
            // to capture it first: by the time it held the lock a newer model could be
            // published and marked dirty, and drawing the old one cleared that flag, so the
            // new model got no frame until some later message — an image preloaded in
            // between stayed unplaced.
            var model = Volatile.Read(ref _currentModel);
            var theme = _theme;
            if (model is null) return;

            FrameStarts();
            _renderer.RenderIfDirty(model, _terminal.Width, ViewHeight(_terminal.Height), theme, ColorProfile, _terminal, HasDarkBackground);
            FrameEnds();
            ReportRegions();

            // The narrow form of the same race: a model or theme published between the
            // reads above and the dirty check gave its flag to this frame. Set it again.
            if (!ReferenceEquals(model, Volatile.Read(ref _currentModel)) || !ReferenceEquals(theme, _theme))
                _renderer.MarkDirty();
        }
    }

    private void ProcessMsg(IMsg msg, ref IModel model)
    {
        // QuitMsg is handled by the event loop directly; should not reach here.

        // Intercept ThemeChangedMsg: update the runtime theme immediately,
        // then fall through so the model can update its own theme-tracking state.
        if (msg is ThemeChangedMsg themeChange)
            SetTheme(themeChange.NewTheme);

        // Click-to-focus: left-click press moves focus to the clicked widget
        if (msg is MouseMsg { Button: MouseButton.Left, Action: MouseAction.Press } click)
        {
            HandleMouseFocus(click);
        }

        // The inspector's own key: consumed here, so Update never hears of it.
        if (_inspector is not null && msg is KeyMsg { Key: ConsoleKey.F12, Shift: false, Alt: false, Ctrl: false })
        {
            _inspector.Toggle();
            _renderer.MarkDirty();
            return;
        }

        var prevModel = model;
        var (newModel, cmd) = model.Update(msg);
        _inspector?.Record(msg, prevModel, newModel);
        model = newModel;
        Volatile.Write(ref _currentModel, newModel);
        DispatchCmd(cmd);
        ReconcileSubscriptions(newModel);

        // Mark dirty whenever the model changed or an explicit redraw is requested.
        // The frame itself is drawn by RenderFrame once the event loop has
        // drained the queue, so a burst of input costs one frame rather than one
        // frame per message.
        if (!ReferenceEquals(newModel, prevModel) || msg is RedrawMsg || _inspector is { Visible: true })
            _renderer.MarkDirty();

        // A resize needs a full redraw, drawn once the run of resizes it belongs to ends —
        // at the next other message, or when the queue is drained. Not here: dragging a
        // window edge delivers a resize per step (two, in fact: the terminal raises both
        // its Resized event and a ResizeInputEvent), and drawing each in full, before the
        // next one already queued makes it obsolete, redrew the screen once per event.
        if (msg is WindowResizeMsg)
            _resizePending = true;
    }

    private bool _resizePending;

    // The terminal size last seen. Touched only under the render lock.
    private (int Width, int Height) _terminalSize;

    /// <summary>
    /// If the terminal changed size since the last look, a frame is owed; inline, one that
    /// starts the viewport afresh. Checked here rather than on the resize message, since the
    /// frame timer can draw at the new size before that message is handled, and not every
    /// terminal sends one.
    /// </summary>
    private void NoteTerminalSize()
    {
        if (_terminal is null) return;
        var size = (_terminal.Width, _terminal.Height);
        if (size == _terminalSize) return;
        _terminalSize = size;
        if (_viewport.IsInline) _renderer.InlineResized();
        else _renderer.MarkDirty();
    }

    /// <summary>
    /// The full redraw a resize needs, once for however many resizes arrived in a row.
    /// Returns false when there was none to do.
    /// </summary>
    private bool DrawPendingResize(IModel model)
    {
        if (!_resizePending) return false;
        _resizePending = false;
        if (_terminal is null) return true;

        lock (_renderLock)
        {
            // Invalidate the previous buffer: the terminal reflowed or cleared what it held.
            _renderer.Invalidate();
            if (Drawing && _terminal is not null)
            {
                FrameStarts();
                var root = model.View();
                NoteTerminalSize();
                _renderer.Render(root, _terminal.Width, ViewHeight(_terminal.Height), _theme, ColorProfile, HasDarkBackground);
                _renderer.Flush(_terminal);
                FrameEnds();
                ReportRegions();
            }
        }
        return true;
    }

    // Touched only under the render lock, right after a frame.
    private readonly RegionReporter _regionReporter = new();
    private Action<IMsg>? _postRegion; // cached: a lambda per frame would allocate

    /// <summary>
    /// Post a <see cref="RegionChangedMsg"/> for every keyed focusable the last frame moved,
    /// resized or placed for the first time, and a <see cref="FocusOrderMsg"/> when its keys
    /// differ from the frame before. Call under the render lock, right after a frame.
    /// </summary>
    private void ReportRegions()
    {
        if (!_renderer.TryGetLastFrame(out var root, out var layout)) return;
        _regionReporter.Report(root, layout, _postRegion ??= msg => _channel.Writer.TryWrite(msg));
    }

    private void HandleMouseFocus(MouseMsg click)
    {
        IFocusable? hit;

        // Held across the hit test: the layout belongs to a renderer buffer that the
        // next frame reclaims, so releasing it mid-test would let a frame boundary swap
        // the regions underneath the lookup.
        lock (_renderLock)
        {
            if (!_renderer.TryGetLastFrame(out var rootWidget, out var layout)) return;

            hit = FocusManager.FindFocusableAt(rootWidget, layout, click.Col, click.Row);
        }

        if (hit?.FocusKey is string key)
        {
            _channel.Writer.TryWrite(new FocusRequestedMsg(key));
        }
    }

    /// <summary>
    /// Whether the loop consumes <paramref name="msg"/> itself, so the model never sees it
    /// and the filter does not either. Every message type the framework keeps internal is one,
    /// recognised by that rather than from a list: a type missing from a list would reach the
    /// filter, and one that drops what it does not know would silently lose the command.
    /// A <see cref="BatchMsg"/> or <see cref="SequenceMsg"/> is a container only where
    /// <paramref name="container"/> is set, as the loop receives it; nested in another, it
    /// reaches <c>Update</c> like any message.
    /// </summary>
    internal static bool IsLoopOwned(IMsg msg, bool container) => msg switch
    {
        BatchMsg or SequenceMsg => container,
        _ => msg.GetType() is { IsVisible: false } type && type.Assembly == typeof(App).Assembly,
    };

    /// <summary>
    /// Run the filter. A resize the filter drops or replaces still happens: the model not
    /// hearing of it does not change the size of the screen.
    /// </summary>
    private IMsg? ApplyFilter(IMsg msg, IModel model)
    {
        var result = _filter!(model, msg);
        if (msg is WindowResizeMsg && !ReferenceEquals(result, msg))
            _resizePending = true;
        return result;
    }

    private bool TryHandleLoopMsg(IMsg msg)
    {
        switch (msg)
        {
            case BatchDispatchMsg bd: foreach (var c in bd.Cmds) DispatchCmd(c); return true;
            case RateLimitDispatchMsg rl: HandleRateLimit(rl); return true;
            case PreloadMsg p: HandlePreload(p); return true;
            case PrintAboveMsg p: HandlePrintAbove(p); return true;
            case SetClipboardMsg c: HandleSetClipboard(c); return true;
            case RequestClipboardMsg: HandleRequestClipboard(); return true;
            case ExecMsg e: HandleExec(e); return true;
            case SuspendMsg: HandleSuspend(); return true;
            case GraphicsReplyMsg g: HandleGraphicsReply(g); return true;
            case WorkDrainedMsg: return true;
            case DrawFailedMsg f: ExceptionDispatchInfo.Throw(f.Error); return true;
            case HotReloadMsg: HandleHotReload(); return true;
            default: return false;
        }
    }

    /// <summary>
    /// <c>dotnet watch</c> prints "changes applied" to the same terminal just after the delta
    /// lands, which scrolls the frame drawn for it by a row while the renderer still trusts its
    /// copy of the screen. A second full redraw after this long puts the frame back.
    /// </summary>
    internal static readonly TimeSpan HotReloadSettle = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Ask the loop to redraw after a hot reload delta: now, for the new code, and again after
    /// <see cref="HotReloadSettle"/>, for whatever <c>dotnet watch</c> wrote meanwhile. Safe from
    /// any thread.
    /// </summary>
    internal void RequestHotReloadRedraw()
    {
        _channel.Writer.TryWrite(new HotReloadMsg());
        // The timer starts here, on the caller's thread, so a fake clock advanced right after
        // this returns cannot miss it. Cancelled with the app, which ends the wait unanswered.
        _ = Task.Delay(HotReloadSettle, _time, _cts.Token).ContinueWith(
            t => { if (t.IsCompletedSuccessfully) _channel.Writer.TryWrite(new HotReloadMsg()); },
            CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    /// <summary>
    /// An edited <c>View</c> or widget <c>Render</c> body draws differently from what the
    /// renderer cached, and the cache cannot tell: the widgets compare equal. Drop the
    /// renderer's context and previous frame so the next frame is built from the new code,
    /// with the model as it is. Not drawn when nothing is: the terminal has gone, or a
    /// process or the shell has it.
    /// </summary>
    private void HandleHotReload()
    {
        if (!Drawing) return;
        lock (_renderLock) _renderer.Invalidate();
    }

    /// <summary>
    /// Run a process with the terminal, on the loop: nothing is drawn and no message is
    /// handled until it exits, so the model cannot change under a screen nobody sees.
    /// </summary>
    private void HandleExec(ExecMsg e)
    {
        ExecResult result;
        if (!Drawing)
        {
            // The terminal has gone, or is about to: nothing to hand over or take back.
            result = new ExecResult(null, new InvalidOperationException(
                "The app is ending; no process was started."));
        }
        else if (_terminal is AnsiTerminal { IsProcessConsole: false })
        {
            result = new ExecResult(null, new NotSupportedException(
                "A terminal on host streams belongs to its client, which a child process cannot reach."));
        }
        else
        {
            ReleaseTerminal();
            try { result = _runProcess(e.StartInfo); }
            finally { RestoreTerminal(); }
        }
        _channel.Writer.TryWrite(e.OnExit(result));
    }

    /// <summary>
    /// Stop the process with the terminal restored, and take it back once the shell
    /// continues it. Synchronous: the stop takes effect before the signal call returns, and
    /// it returns only when the process runs again.
    /// </summary>
    private void HandleSuspend()
    {
        if (_stopProcess is null || !Drawing || _terminal is AnsiTerminal { IsProcessConsole: false })
            return;

        bool stopped;
        ReleaseTerminal();
        try { stopped = _stopProcess(); }
        finally { RestoreTerminal(); }
        if (stopped) _channel.Writer.TryWrite(new ResumeMsg());
    }

    private static Func<bool>? StopProcess =>
#if WINDOWS
        null;
#else
        OperatingSystem.IsWindows() ? null : JobControl.StopProcessGroup;
#endif

    private static ExecResult RunProcess(ProcessStartInfo startInfo)
    {
        try
        {
            using var process = Process.Start(startInfo)
                ?? throw new InvalidOperationException($"'{startInfo.FileName}' did not start a process.");
            process.WaitForExit();
            return new ExecResult(process.ExitCode, null);
        }
        catch (Exception ex)
        {
            return new ExecResult(null, ex);
        }
    }

    /// <summary>Put the terminal back the way the app found it, for a child process.</summary>
    private void ReleaseTerminal()
    {
        var terminal = _terminal!; // HandleExec runs only once RunInternal has set it
        lock (_renderLock)
        {
            // Under the lock, so a frame being written finishes first and no other starts.
            _released = true;

            // Pixel graphics are not cells: the alternate screen leaving does not take them.
            var rawCleanup = _viewport.IsInline ? null : _renderer.BuildRawCleanup();
            if (rawCleanup is not null) terminal.Write(rawCleanup);
            // Inline, the child writes where the viewport stood; a new one goes under it.
            if (_renderer.EndInlineViewport(clear: true) is { } endInline) terminal.Write(endInline);
            terminal.Flush();

            if (_enableMouse) terminal.DisableMouse();
            if (_enableBracketedPaste) terminal.DisableBracketedPaste();
            if (_enableFocusReporting) terminal.DisableFocusReporting();
            // Flushed by the call after it, so the child finds the terminal's own cursor.
            _renderer.ResetCursorShape(terminal);
            terminal.SetCursorVisible(true);
            if (!_viewport.IsInline) terminal.ExitAlternateScreen();
            terminal.ExitRawMode();
        }
    }

    /// <summary>Take the terminal back from a child process and redraw everything.</summary>
    private void RestoreTerminal()
    {
        var terminal = _terminal!; // HandleExec runs only once RunInternal has set it
        lock (_renderLock)
        {
            terminal.EnterRawMode();
            if (!_viewport.IsInline) terminal.EnterAlternateScreen();
            terminal.SetCursorVisible(false);
            if (_enableMouse) terminal.EnableMouse();
            if (_enableBracketedPaste) terminal.EnableBracketedPaste();
            if (_enableFocusReporting) terminal.EnableFocusReporting();

            // The child drew over everything the frame diff thinks is on screen.
            _renderer.Invalidate();
            _released = false;
        }
        // The window may have been resized while the child had it, with nobody listening.
        _channel.Writer.TryWrite(new WindowResizeMsg(terminal.Width, ViewHeight(terminal.Height)));
    }

    private void HandlePrintAbove(PrintAboveMsg p)
    {
        // Queued on the renderer, which writes it with the next frame: written alone, the
        // viewport would be erased and the lines shown before a frame put it back.
        lock (_renderLock)
        {
            if (!_viewport.IsInline || !Drawing) return;
            _renderer.PrintAbove(p.Text, ColorProfile, HasDarkBackground);
        }
    }

    private void HandleSetClipboard(SetClipboardMsg c)
    {
        // Under the render lock, like the other direct writes: the sequence must not land
        // in the middle of a frame the frame timer is writing.
        lock (_renderLock)
        {
            if (_terminal is null || !Drawing) return;
            _terminal.SetClipboard(c.Text);
        }
    }

    private void HandleRequestClipboard()
    {
        // Under the render lock for the same reason as HandleSetClipboard.
        lock (_renderLock)
        {
            if (_terminal is null || !Drawing) return;
            // Before the request goes out, so a reply that comes at once is expected.
            Volatile.Write(ref _clipboardRequested, 1);
            _terminal.RequestClipboard();
        }
    }

    private void HandlePreload(PreloadMsg p)
    {
        // Under the render lock: the upload must not interleave with a frame being
        // written, and the frame state it updates is the renderer's.
        lock (_renderLock)
        {
            if (_terminal is null || !Drawing) return;
            _renderer.Preload(p.Payload, _terminal);
        }
    }

    // Re-uploads granted per image id. Eviction is the terminal reclaiming its quota, so
    // the same image can legitimately be evicted again later; but an upload the terminal
    // keeps rejecting without saying why must not turn into an upload every frame.
    private const int MaxGraphicsRecoveries = 3;
    private readonly Dictionary<uint, int> _graphicsRecoveries = new();

    // Images whose upload the terminal rejected (EBADPNG, EINVAL, ENOMEM, …). A placement
    // of one then fails with ENOENT too, and uploading it again would only fail again.
    private readonly HashSet<uint> _graphicsRejected = new();

    /// <summary>
    /// A Kitty graphics error. <c>ENOENT</c> on a placement means the terminal evicted the
    /// image; the renderer forgets it held one, and the next frame uploads it again.
    /// Any other error is an upload the terminal rejected, and that image is left alone.
    /// </summary>
    private void HandleGraphicsReply(GraphicsReplyMsg g)
    {
        if (!g.Message.StartsWith("ENOENT", StringComparison.Ordinal))
        {
            _graphicsRejected.Add(g.ImageId);
            return;
        }

        if (_graphicsRejected.Contains(g.ImageId)) return;
        _graphicsRecoveries.TryGetValue(g.ImageId, out int attempts);
        if (attempts >= MaxGraphicsRecoveries) return;
        _graphicsRecoveries[g.ImageId] = attempts + 1;

        lock (_renderLock)
        {
            if (_terminal is null || _quitting) return;
            // A Kitty payload's ContentHash is its image id.
            _renderer.ForgetRawPayload(unchecked((int)g.ImageId));
        }
    }

    private void DispatchCmd(ICmd? cmd)
    {
        if (cmd is null) return;

        // Fast path: if the cmd completes synchronously (e.g. Cmd.Msg, Cmd.Quit),
        // write the result directly to the channel — no Task.Run scheduling delay.
        // This ensures follow-up messages (like ThemeChangedMsg) arrive before the
        // next frame timer tick, preventing stale-cache frames.
        Task<IMsg> task;
        try
        {
            task = cmd();
        }
        catch (Exception ex)
        {
            _channel.Writer.TryWrite(new CmdErrorMsg(ex));
            return;
        }

        if (task.IsCompletedSuccessfully)
        {
            // A preload is sent here rather than queued. ProcessMsg marks the model dirty
            // only after dispatching its cmd, so doing it now puts the upload ahead of any
            // frame — the frame timer's included — that could show the new model.
            if (task.Result is PreloadMsg preload)
            {
                HandlePreload(preload);
                return;
            }

            _channel.Writer.TryWrite(task.Result);
            return;
        }

        // Slow path: await the already-started task — do NOT re-invoke the cmd
        // (that would execute its side effects twice).
        Interlocked.Increment(ref _commandsRunning);
        _ = Task.Run(async () =>
        {
            try
            {
                _channel.Writer.TryWrite(await task);
            }
            catch (OperationCanceledException) when (_cts.IsCancellationRequested)
            {
                // Suppress cancellation on clean shutdown.
            }
            catch (Exception ex)
            {
                _channel.Writer.TryWrite(new CmdErrorMsg(ex));
            }
            finally
            {
                // After the write: the loop must see the message before it sees the count fall.
                Interlocked.Decrement(ref _commandsRunning);
                WakeIfDrained();
            }
        }, _cts.Token);
    }

    private void ReconcileSubscriptions(IModel model)
    {
        if (_inputClosed) return; // stopped for good once the terminal has gone
        if (model is not IHasSubscriptions hasSubs) return;

        var desired = hasSubs.Subscriptions();
        var desiredKeys = new HashSet<string>(desired.Select(s => s.Key));

        // Stop removed subscriptions
        foreach (var key in _activeSubs.Keys.ToList())
        {
            if (!desiredKeys.Contains(key))
            {
                _activeSubs[key].Cancel();
                _activeSubs[key].Dispose();
                _activeSubs.Remove(key);
            }
        }

        // Start new subscriptions
        foreach (var (key, sub) in desired)
        {
            if (_activeSubs.ContainsKey(key)) continue;

            var subCts = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
            _activeSubs[key] = subCts;

            _ = Task.Run(async () =>
            {
                try
                {
                    await foreach (var msg in sub(subCts.Token).WithCancellation(subCts.Token))
                    {
                        _channel.Writer.TryWrite(msg);
                    }
                }
                catch (OperationCanceledException) { /* clean shutdown */ }
                catch (Exception ex)
                {
                    _channel.Writer.TryWrite(new CmdErrorMsg(ex, $"sub:{key}"));
                }
            }, subCts.Token);
        }
    }

    private void StopAllSubscriptions()
    {
        foreach (var cts in _activeSubs.Values)
        {
            cts.Cancel();
            cts.Dispose();
        }
        _activeSubs.Clear();
    }

    private void HandleRateLimit(RateLimitDispatchMsg m)
    {
        if (m.Mode == RateLimitMode.Throttle)
        {
            var now = _time.GetUtcNow();
            lock (_rateLimitLock)
            {
                if (_throttleGates.TryGetValue(m.Key, out var last) && now - last < m.Interval)
                {
                    return;
                }
                _throttleGates[m.Key] = now;
            }
            _channel.Writer.TryWrite(m.Fn(now));
            return;
        }

        CancellationTokenSource cts;
        lock (_rateLimitLock)
        {
            if (_pendingDebounces.TryGetValue(m.Key, out var prior))
            {
                prior.Cancel();
                prior.Dispose();
            }

            cts = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
            _pendingDebounces[m.Key] = cts;
        }

        // Not Task.Run: an async method runs inline up to its first await, so the
        // timer is registered against the clock before this returns. Off the loop
        // thread the registration would race a caller that advances time.
        _ = RunWindow();

        async Task RunWindow()
        {
            try
            {
                await Task.Delay(m.Interval, _time, cts.Token);

                lock (_rateLimitLock)
                {
                    if (!_pendingDebounces.TryGetValue(m.Key, out var current) || !ReferenceEquals(current, cts))
                    {
                        return;
                    }

                    _pendingDebounces.Remove(m.Key);
                    // Still running until its message is posted: a loop that drained the
                    // queue in between would otherwise see no work and quit without it.
                    Interlocked.Increment(ref _commandsRunning);
                }

                try
                {
                    _channel.Writer.TryWrite(m.Fn(_time.GetUtcNow()));
                }
                finally
                {
                    Interlocked.Decrement(ref _commandsRunning);
                    cts.Dispose();
                    WakeIfDrained();
                }
            }
            catch (OperationCanceledException)
            {
                // Superseded by a later dispatch, or the app is shutting down.
                // Either way no message, and disposal belongs to whoever cancelled.
            }
        }
    }

    // ── Color profile detection ───────────────────────────────────────

    /// <summary>
    /// The caller's answer, else the terminal's, else, for a terminal on the process console
    /// (before it enters raw mode, so the reply has the input to itself), the terminal's reply
    /// to an OSC 11 query. A terminal on host streams is never asked here:
    /// <see cref="TerminalCapabilities.Detect(AnsiTerminal, TerminalCapabilities?)"/> is the
    /// way, and its answer comes in through <paramref name="requested"/> or the options.
    /// </summary>
    internal static bool? ResolveHasDarkBackground(bool? requested, ITerminal terminal, Func<bool?>? ask = null)
    {
        if (requested is not null) return requested;
        if (terminal.HasDarkBackground is { } stated) return stated;
        if (terminal is AnsiTerminal { UsesHostStreams: false })
            return (ask ?? (() => TerminalCapabilities.DetectBackground(TerminalCapabilities.DefaultProbeTimeout)))();
        return null;
    }

    /// <summary>
    /// The terminal's own profile when it states one. Otherwise this process's environment,
    /// read through <paramref name="getEnvironmentVariable"/> so tests need not change it.
    /// </summary>
    internal static ColorProfile ResolveColorProfile(ITerminal terminal, Func<string, string?> getEnvironmentVariable)
    {
        if (terminal.ColorProfile is { } stated) return stated;

        // Windows Terminal sets WT_SESSION but no COLORTERM. Only ever local: it says
        // which window this process runs in, which no remote client can tell us.
        if (OperatingSystem.IsWindows() && getEnvironmentVariable("WT_SESSION") is { Length: > 0 })
            return ColorProfile.TrueColor;

        return ColorProfiles.FromEnvironment(getEnvironmentVariable("TERM"), getEnvironmentVariable("COLORTERM"));
    }
}