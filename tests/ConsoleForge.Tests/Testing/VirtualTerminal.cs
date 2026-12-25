using System.Reactive.Subjects;
using ConsoleForge.Core;
using ConsoleForge.Terminal;

namespace ConsoleForge.Testing;

/// <summary>
/// In-memory ITerminal for use in unit and integration tests.
/// Captures all Write() calls into a 2D char buffer.
/// Allows synthetic key events to be injected.
/// </summary>
public sealed class VirtualTerminal : ITerminal
{
    private readonly Subject<InputEvent> _input = new();
    private readonly List<string> _writeHistory = new();
    // Guards _screen: the render thread writes while the test thread reads.
    private readonly object _screenGate = new();
    private readonly VirtualScreen _screen;
    private bool _rawMode;
    private bool _alternateScreen;
    private bool _exitedCleanly;
    private bool _disposed;

    // Frame signalling. Renderer.Flush ends every drawn frame with ITerminal.Flush, so a
    // flush is the one observable "a frame reached the terminal" event a test can wait on
    // without a clock. App.Run exposes no such signal itself, and sleeping instead makes
    // a test that is slow when it passes and flaky when the machine is busy.
    private readonly object _frameGate = new();
    private readonly List<(int Threshold, TaskCompletionSource Signal)> _frameWaiters = [];
    private readonly List<(Func<string, bool> Match, TaskCompletionSource Signal)> _writeWaiters = [];
    private int _framesFlushed;

    /// <summary>
    /// Initialises a virtual terminal with the given dimensions.
    /// The screen buffer is filled with spaces.
    /// </summary>
    /// <param name="width">Terminal width in columns. Default 80.</param>
    /// <param name="height">Terminal height in rows. Default 24.</param>
    public VirtualTerminal(int width = 80, int height = 24)
    {
        Width = width;
        Height = height;
        _screen = new VirtualScreen(width, height);
    }

    // ── ITerminal: Dimensions ─────────────────────────────────────────
    /// <summary>Terminal width in columns. Updated by <see cref="SimulateResize"/>.</summary>
    public int Width
    {
        get { SizeRead?.Invoke(); return field; }
        private set;
    }
    /// <summary>Terminal height in rows. Updated by <see cref="SimulateResize"/>.</summary>
    public int Height { get; private set; }

    // ── ITerminal: Output ─────────────────────────────────────────────
    /// <summary>
    /// Appends <paramref name="ansiText"/> to the write history and applies it to the
    /// internal screen buffer via the ANSI decoder.
    /// </summary>
    /// <param name="ansiText">Raw ANSI text (may contain escape sequences).</param>
    public void Write(string ansiText)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        Writing?.Invoke();
        List<TaskCompletionSource>? ready = null;
        lock (_frameGate)
        {
            _writeHistory.Add(ansiText);
            for (var i = _writeWaiters.Count - 1; i >= 0; i--)
            {
                if (!_writeWaiters[i].Match(ansiText)) continue;
                (ready ??= []).Add(_writeWaiters[i].Signal);
                _writeWaiters.RemoveAt(i);
            }
        }
        lock (_screenGate) _screen.Apply(ansiText);
        if (ready is not null)
            foreach (var signal in ready) signal.TrySetResult();
    }

    /// <summary>Clears the screen buffer, filling every cell with a space character.</summary>
    public void Clear()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        lock (_screenGate) _screen.ClearScreen();
    }

    /// <summary>No-op for the virtual terminal — writes are applied immediately in <see cref="Write"/>.</summary>
    public void Flush()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        // Writes are captured immediately, so there is nothing to flush — but this is
        // where a frame ends, so it is where waiters are released.
        List<TaskCompletionSource>? ready = null;
        lock (_frameGate)
        {
            _framesFlushed++;
            for (var i = _frameWaiters.Count - 1; i >= 0; i--)
            {
                if (_frameWaiters[i].Threshold > _framesFlushed) continue;
                (ready ??= []).Add(_frameWaiters[i].Signal);
                _frameWaiters.RemoveAt(i);
            }
        }
        if (ready is not null)
            foreach (var signal in ready) signal.TrySetResult();
    }

    // ── ITerminal: Cursor ─────────────────────────────────────────────
    /// <summary>Sets DECTCEM (mode 25), as <c>AnsiTerminal</c> does by writing <c>ESC[?25h/l</c>.</summary>
    public void SetCursorVisible(bool visible)
    {
        lock (_screenGate) _screen.SetDecMode(25, visible);
    }

    /// <summary>Updates the internal cursor position used by the ANSI decoder for subsequent writes.</summary>
    /// <param name="col">Zero-based column.</param>
    /// <param name="row">Zero-based row.</param>
    public void SetCursorPosition(int col, int row)
    {
        lock (_screenGate) _screen.MoveCursor(row, col);
    }

    /// <summary>Every <see cref="SetCursorShape"/> call, in order, so a test can see what was sent and what was not.</summary>
    public List<(Layout.CursorShape Shape, bool Blink)> CursorShapeCalls { get; } = [];

    /// <summary>
    /// Records the call and applies DECSCUSR to the screen, as <c>AnsiTerminal</c> writes it:
    /// 0 for the default, then 1/2 block, 3/4 underline, 5/6 bar, odd blinking.
    /// </summary>
    public void SetCursorShape(Layout.CursorShape shape, bool blink)
    {
        lock (_screenGate)
        {
            CursorShapeCalls.Add((shape, blink));
            int ps = shape == Layout.CursorShape.Default ? 0 : ((int)shape * 2) - (blink ? 1 : 0);
            _screen.Apply($"\x1b[{ps} q");
        }
    }

    // ── ITerminal: Title ──────────────────────────────────────────────
    /// <summary>Sets the title, as <c>AnsiTerminal</c> does with OSC 0.</summary>
    public void SetTitle(string title)
    {
        lock (_screenGate) _screen.Title = title;
    }

    // ── ITerminal: Screen mode ────────────────────────────────────────
    /// <summary>
    /// Switches to a cleared alternate screen, saving the cursor (mode 1049). Checked by
    /// <see cref="ExitedCleanly"/>.
    /// </summary>
    public void EnterAlternateScreen()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _alternateScreen = true;
        lock (_screenGate) _screen.SetDecMode(1049, true);
    }

    /// <summary>
    /// Switches back to the primary screen, which still shows what it did before, and
    /// restores the cursor. Checked by <see cref="ExitedCleanly"/>.
    /// </summary>
    public void ExitAlternateScreen()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _alternateScreen = false;
        lock (_screenGate) _screen.SetDecMode(1049, false);
    }

    // ── ITerminal: Input mode ─────────────────────────────────────────
    /// <summary>True between <see cref="EnterRawMode"/> and <see cref="ExitRawMode"/>.</summary>
    public bool InRawMode => _rawMode;

    /// <summary>Records that raw mode has been entered. Checked by <see cref="ExitedCleanly"/>.</summary>
    public void EnterRawMode()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _rawMode = true;
    }

    /// <summary>Records that raw mode has been exited. Checked by <see cref="ExitedCleanly"/>.</summary>
    public void ExitRawMode()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _rawMode = false;
    }

    /// <summary>Sets the tracking modes <c>AnsiTerminal</c> enables: 1000 or 1003, plus SGR encoding (1006).</summary>
    public void EnableMouse(MouseMode mode = ConsoleForge.Terminal.MouseMode.ButtonEvents)
    {
        lock (_screenGate)
        {
            _screen.SetDecMode(mode == ConsoleForge.Terminal.MouseMode.AllMotion ? 1003 : 1000, true);
            _screen.SetDecMode(1006, true);
        }
    }

    /// <summary>Clears the modes <c>AnsiTerminal</c> clears: 1003, 1000 and 1006.</summary>
    public void DisableMouse()
    {
        lock (_screenGate)
        {
            _screen.SetDecMode(1003, false);
            _screen.SetDecMode(1000, false);
            _screen.SetDecMode(1006, false);
        }
    }

    /// <summary>Sets mode 1004, as <c>AnsiTerminal</c> does.</summary>
    public void EnableFocusReporting()
    {
        lock (_screenGate) _screen.SetDecMode(1004, true);
    }

    /// <summary>Clears mode 1004.</summary>
    public void DisableFocusReporting()
    {
        lock (_screenGate) _screen.SetDecMode(1004, false);
    }

    /// <summary>True between <see cref="EnableBracketedPaste"/> and <see cref="DisableBracketedPaste"/>.</summary>
    public bool BracketedPasteEnabled { get; private set; }

    /// <summary>Records that bracketed paste was requested.</summary>
    public void EnableBracketedPaste()
    {
        BracketedPasteEnabled = true;
        lock (_screenGate) _screen.SetDecMode(2004, true);
    }

    /// <summary>Records that bracketed paste was turned off.</summary>
    public void DisableBracketedPaste()
    {
        BracketedPasteEnabled = false;
        lock (_screenGate) _screen.SetDecMode(2004, false);
    }

    /// <summary>
    /// TrueColor unless a test says otherwise, so an app run here never draws with
    /// whatever terminal the developer or CI happens to run the tests in. Null asks
    /// <c>App</c> to detect from the environment, as the console does.
    /// </summary>
    public Styling.ColorProfile? ColorProfile { get; init; } = Styling.ColorProfile.TrueColor;

    /// <summary>Synchronized updates begun, and ended; equal outside a frame.</summary>
    public int SynchronizedUpdatesBegun { get; private set; }

    /// <inheritdoc cref="SynchronizedUpdatesBegun"/>
    public int SynchronizedUpdatesEnded { get; private set; }

    /// <summary>
    /// Counts the call. Nothing reaches the screen: a terminal holding a frame shows the
    /// same result once it ends, and mode 2026 is off between frames, as ghostty's is.
    /// </summary>
    public void BeginSynchronizedUpdate() => SynchronizedUpdatesBegun++;

    /// <summary>Counts the call; see <see cref="BeginSynchronizedUpdate"/>.</summary>
    public void EndSynchronizedUpdate() => SynchronizedUpdatesEnded++;

    /// <summary>Texts passed to <see cref="SetClipboard"/>, in order. Nothing reaches the screen.</summary>
    public IReadOnlyList<string> ClipboardWrites
    {
        get { lock (_frameGate) return [.. _clipboard]; }
    }

    private readonly List<string> _clipboard = [];

    /// <summary>Records the text in <see cref="ClipboardWrites"/>.</summary>
    public void SetClipboard(string text)
    {
        lock (_frameGate) _clipboard.Add(text);
    }

    /// <summary>How many times the loop called <see cref="RequestClipboard"/>.</summary>
    public int ClipboardRequests { get { lock (_frameGate) return _clipboardRequests; } }

    private int _clipboardRequests;

    /// <summary>Counts the call in <see cref="ClipboardRequests"/>.</summary>
    public void RequestClipboard()
    {
        lock (_frameGate) _clipboardRequests++;
    }

    // ── ITerminal: Input stream ───────────────────────────────────────
    /// <summary>Observable stream of input events. Inject events via <see cref="EnqueueKey"/> or <see cref="SimulateResize"/>.</summary>
    public IObservable<InputEvent> Input => _input;

    // ── ITerminal: Resize events ──────────────────────────────────────
    /// <summary>Raised when <see cref="SimulateResize"/> is called.</summary>
    public event EventHandler<TerminalResizedEventArgs>? Resized;

    // ── IDisposable ───────────────────────────────────────────────────
    /// <summary>
    /// Exits raw mode and alternate screen if active, then completes the input observable.
    /// Sets <see cref="ExitedCleanly"/> to <see langword="true"/> if either mode was active.
    /// Safe to call multiple times.
    /// </summary>
    public void Dispose()
    {
        if (_disposed) return;

        // Capture states before exiting so ExitedCleanly reflects whether
        // cleanup was needed (i.e., we were actually in those modes).
        bool wasRaw = _rawMode;
        bool wasAlt = _alternateScreen;

        if (_rawMode) ExitRawMode();
        if (_alternateScreen) ExitAlternateScreen();
        _disposed = true; // after the exits above, which refuse to run once disposed

        // What AnsiTerminal.Dispose also undoes on the terminal itself.
        lock (_screenGate)
        {
            foreach (var mode in (int[])[1003, 1000, 1006, 1004, 2004]) _screen.SetDecMode(mode, false);
            _screen.SetDecMode(25, true);
        }

        _exitedCleanly = wasRaw || wasAlt; // true if cleanup was performed
        _input.OnCompleted();
    }

    // ── Test inspection surface ───────────────────────────────────────

    /// <summary>
    /// The active screen as an array of row strings, one per row. Each cell contributes its
    /// grapheme; the right half of a wide character contributes nothing.
    /// </summary>
    public string[] Lines
    {
        get
        {
            lock (_screenGate) return _screen.Lines();
        }
    }

    /// <summary>The screen, cursor, title and modes as an immutable <see cref="ScreenSnapshot"/>.</summary>
    public ScreenSnapshot Snapshot()
    {
        lock (_screenGate) return _screen.Snapshot();
    }

    /// <summary>
    /// Returns a string containing the full rendered screen content (all rows joined with newlines).
    /// Useful for simple assertions: <c>Assert.Contains("Hello", terminal.ScreenContent)</c>.
    /// </summary>
    public string ScreenContent => string.Join("\n", Lines);

    /// <summary>True if ExitRawMode + ExitAlternateScreen were called on Dispose.</summary>
    public bool ExitedCleanly => _exitedCleanly;

    /// <summary>
    /// True if any ANSI escape sequences remain in the write history that suggest
    /// incomplete cleanup (e.g., alternate screen not exited).
    /// </summary>
    public bool HasArtifacts => _writeHistory.Any(w => w.Contains("\x1b[?1049h") && !_writeHistory.Any(w2 => w2.Contains("\x1b[?1049l")));

    /// <summary>History of all Write() calls, in order.</summary>
    public IReadOnlyList<string> WriteHistory => _writeHistory.AsReadOnly();

    // ── Frame signalling ──────────────────────────────────────────────

    /// <summary>Frames flushed to this terminal since it was created.</summary>
    public int FramesFlushed
    {
        get { lock (_frameGate) return _framesFlushed; }
    }

    /// <summary>
    /// A task completing once at least <paramref name="count"/> frames have been flushed,
    /// already complete if that many have. Await it instead of sleeping: a frame is drawn
    /// only after the event loop has drained what it had, so a frame arriving after an
    /// injected event means that event has been applied.
    /// <para>
    /// Take <see cref="FramesFlushed"/> as a baseline <em>before</em> injecting, then wait
    /// for <c>baseline + 1</c>. Reading it afterwards races the frame you are waiting for.
    /// </para>
    /// <para>
    /// A model whose <c>Update</c> returns the same instance does not mark the renderer
    /// dirty, so it draws no frame and nothing will arrive. To observe a message that
    /// changes nothing, inject a following event that does change the model and wait on
    /// that frame — messages are processed in order, so the earlier one has been applied.
    /// </para>
    /// </summary>
    public Task WaitForFrames(int count)
    {
        lock (_frameGate)
        {
            if (_framesFlushed >= count) return Task.CompletedTask;

            // RunContinuationsAsynchronously: completion happens on the render path, and a
            // waiter resuming inline there would run test code inside the loop.
            var signal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _frameWaiters.Add((count, signal));
            return signal.Task;
        }
    }

    /// <summary>
    /// A task completing once a write matching <paramref name="match"/> has arrived, already
    /// complete if one has. Wait on this rather than <see cref="WaitForFrames"/> when the
    /// test is about a particular write: a flush count also counts frames that are not it.
    /// </summary>
    public Task WaitForWrite(Func<string, bool> match)
    {
        lock (_frameGate)
        {
            if (_writeHistory.Any(match)) return Task.CompletedTask;

            // As in WaitForFrames: complete off the render path.
            var signal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _writeWaiters.Add((match, signal));
            return signal.Task;
        }
    }

    // ── Test injection surface ────────────────────────────────────────

    /// <summary>Enqueue a synthetic mouse event to be delivered to the Input observable.</summary>
    public void EnqueueMouse(MouseMsg mouse)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _input.OnNext(new MouseInputEvent(mouse));
    }

    /// <summary>Enqueue a synthetic key event to be delivered to the Input observable.</summary>
    public void EnqueueKey(KeyMsg key)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _input.OnNext(new KeyInputEvent(key));
    }

    /// <summary>
    /// Enqueue any <see cref="InputEvent"/> on the Input observable — for events no
    /// keyboard or mouse produces, such as a terminal's reply to a graphics command.
    /// </summary>
    public void EnqueueInput(InputEvent ev)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _input.OnNext(ev);
    }

    /// <summary>
    /// Complete the Input observable, as an <see cref="AnsiTerminal"/> on host streams does
    /// when its client disconnects.
    /// </summary>
    public void CloseInput()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _input.OnCompleted();
    }

    /// <summary>Enqueue a synthetic bracketed paste to be delivered to the Input observable.</summary>
    public void EnqueuePaste(string text)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _input.OnNext(new PasteInputEvent(text));
    }

    /// <summary>Called at the start of each <see cref="Write"/>: a terminal that takes its time.</summary>
    public Action? Writing { get; set; }

    /// <summary>
    /// Called on each read of <see cref="Width"/>: a way into the middle of a frame, between the moment <c>App</c> reads
    /// the model and the moment it draws.
    /// </summary>
    public Action? SizeRead { get; set; }

    /// <summary>Change size as a terminal that reports nothing does: only <see cref="Width"/> and <see cref="Height"/> tell.</summary>
    public void ResizeSilently(int newWidth, int newHeight)
    {
        Width = newWidth;
        Height = newHeight;
        lock (_screenGate) _screen.Resize(newWidth, newHeight);
    }

    /// <summary>Trigger a synthetic resize event.</summary>
    public void SimulateResize(int newWidth, int newHeight)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        Width = newWidth;
        Height = newHeight;
        lock (_screenGate) _screen.Resize(newWidth, newHeight);
        _input.OnNext(new ResizeInputEvent(newWidth, newHeight));
        Resized?.Invoke(this, new TerminalResizedEventArgs(newWidth, newHeight));
    }
}
