using Shape = ConsoleForge.Layout.CursorShape;
using System.Reactive.Subjects;
using System.Runtime.InteropServices;
using System.Text;
using ConsoleForge.Core;
using ConsoleForge.Layout;

namespace ConsoleForge.Terminal;

/// <summary>
/// Production <see cref="ITerminal"/>: ANSI output, raw mode, alternate screen, input and
/// resize events. Created with <see cref="AnsiTerminal()"/> it drives the process console —
/// on Unix raw mode via termios and resize via SIGWINCH, on Windows raw mode via the
/// kernel32 console modes and resize via a polling thread. Created with
/// <see cref="AnsiTerminal(AnsiTerminalOptions)"/> it drives whatever streams the host
/// supplies, such as an SSH channel or a pseudo-terminal, over the same byte path.
/// <para>
/// Input is read as raw characters from stdin and decoded by the framework, not by
/// <c>Console.ReadKey</c>, on both platforms. That is what lets it understand modified
/// keys, the Kitty keyboard protocol, bracketed paste and SGR mouse reports everywhere,
/// and keep replies the terminal sends to queries from ever reaching the model as keys.
/// </para>
/// </summary>
public sealed class AnsiTerminal : ITerminal
{
    // Kitty keyboard protocol flags pushed while in raw mode: 1 (disambiguate escape
    // codes) + 4 (report alternate keys, so Alt+Shift+1 carries '!'). Key presses without
    // Ctrl/Alt/Super still arrive as plain text, so typing is unchanged.
    private const string KittyKeyboardPush = "\x1b[>5u";
    private const string KittyKeyboardPop  = "\x1b[<u";

    // Synchronized output (mode 2026): DECRQM asks whether the terminal knows the mode,
    // and frames are wrapped in set/reset only once it has said yes.
    private const int SynchronizedOutputMode = 2026;
    internal const string SynchronizedOutputQuery = "\x1b[?2026$p";
    private const string SynchronizedUpdateBegin = "\x1b[?2026h";
    private const string SynchronizedUpdateEnd   = "\x1b[?2026l";

    // Asking the terminal its size: CSI 18 t is answered with CSI 8 ; rows ; cols t. Mode
    // 2048 has a terminal that knows it send CSI 48 ; rows ; cols ; … t on every resize by
    // itself, so where it is supported the polling only confirms what was already pushed.
    internal const string SizeQuery = "\x1b[18t";
    internal const string ResizeReportsOn  = "\x1b[?2048h";
    internal const string ResizeReportsOff = "\x1b[?2048l";

    // How often an idle input loop wakes to notice Dispose.
    private const int IdlePollMs = 100;

    private readonly Subject<InputEvent> _inputSubject = new();
    private readonly StringBuilder _outputBuffer = new();
    private readonly TextWriter _out;
    private readonly Func<Size> _getSize;
    private readonly bool _ownsRawMode;

    // Host streams only, and only when the host asked for it: see AnsiTerminalOptions.SizeQueryInterval.
    private readonly TimeSpan? _sizeQueryInterval;
    private readonly TimeProvider _timeProvider = TimeProvider.System;
    private ITimer? _sizeQueryTimer;
    private readonly object _sizeGate = new();
    private Size? _reportedSize; // the terminal's own answer, once it has given one

    // Null on the console, where each raw-mode session opens the platform's stdin reader.
    private readonly StreamInputReader? _streamInput;

    /// <summary>
    /// Whether this terminal is the process's own console, which a child process inherits.
    /// Not on host streams: those belong to a client the child could never reach.
    /// </summary>
    internal bool IsProcessConsole => _streamInput is null;
    private Thread? _inputThread;

    /// <summary>The current input thread, for tests that check it ends.</summary>
    internal Thread? InputThread => _inputThread;
    private PosixSignalRegistration? _sigwinchRegistration;

    // Windows resize polling
    private Thread? _resizePollingThread;
    private volatile bool _stopResizePolling;

#if !WINDOWS
    private byte[]? _savedTermios;
#endif
    private bool _rawMode;
    private int _inputGeneration;

    private volatile bool _disposed;

    // Set by the input thread when the DECRPM reply says mode 2026 can be set and reset;
    // read by whichever thread draws. Frames drawn before the reply go out unwrapped.
    private volatile bool _synchronizedOutput;
    private bool _synchronizedOutputQueried;
    private bool _inSynchronizedUpdate;
    // A shape other than the terminal's default was sent and not yet taken back.
    private bool _cursorShapeSet;

    private bool _mouseEnabled;
    private bool _pasteEnabled;
    private bool _focusReportingEnabled;

    // The Kitty keyboard flag stack is kept per screen, so the push has to be made, and
    // undone, separately on the main and the alternate screen.
    private bool _onAlternateScreen;
    private bool _keyboardPushedMain;
    private bool _keyboardPushedAlternate;

    /// <summary>
    /// Create a terminal on the process console: stdout, stdin and the console window's
    /// size. Raw mode is set on the console and restored on exit, and resizes are picked
    /// up by the terminal itself (SIGWINCH on Unix, polling on Windows).
    /// </summary>
    public AnsiTerminal()
    {
        _out = CreateWriter(Console.OpenStandardOutput());
        _getSize = static () => new Size(Console.WindowWidth, Console.WindowHeight);
        _ownsRawMode = true;
    }

    /// <summary>
    /// Create a terminal on host-supplied streams — an SSH channel, a pseudo-terminal, a
    /// test harness — instead of the process console. Output and input go through the same
    /// UTF-8 encoding and input decoding as on the console. The terminal neither watches
    /// for resizes nor touches the process console unless
    /// <see cref="AnsiTerminalOptions.OwnsRawMode"/> is set: report size changes with
    /// <see cref="NotifyResize"/>.
    /// </summary>
    /// <param name="options">The streams and size source to use.</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> or one of its members is null.</exception>
    public AnsiTerminal(AnsiTerminalOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(options.Output);
        ArgumentNullException.ThrowIfNull(options.Input);
        ArgumentNullException.ThrowIfNull(options.GetSize);

        _streamInput = new StreamInputReader(options.Input);
        // A write that fails means the client has gone as surely as end of input does, and
        // ends the app the same way: stopping the reader closes Input. The guard also drops
        // every later write, so the frames and teardown still on their way cannot throw.
        var input = _streamInput;
        _out = CreateWriter(new HostOutputStream(options.Output, input.Stop));
        _getSize = options.GetSize;
        _ownsRawMode = options.OwnsRawMode;
        ColorProfile = options.ColorProfile ?? Styling.ColorProfile.Ansi;
        HasDarkBackground = options.HasDarkBackground;
        if (options.SizeQueryInterval is { } interval)
        {
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(interval, TimeSpan.Zero, nameof(options.SizeQueryInterval));
            _sizeQueryInterval = interval;
        }
        _timeProvider = options.TimeProvider ?? TimeProvider.System;
    }

    private static TextWriter CreateWriter(Stream output) =>
        // UTF-8 always, never Console.OutputEncoding: under a non-UTF-8 locale or a Windows
        // code page a wide glyph became '?', one column where the frame diff counted two.
        // No BOM: it would reach the terminal as a stray character. Synchronized, as
        // Console.Out was, since the quit path and the render loop can both write.
        TextWriter.Synchronized(
            new StreamWriter(output, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), 4096, leaveOpen: true));

    /// <summary>
    /// Ask the terminal for the Kitty keyboard protocol while in raw mode. On by default.
    /// Terminals that support it report Escape without a timeout, and keys such as
    /// Ctrl+Enter, Shift+Enter, Ctrl+Tab, Ctrl+Backspace and Ctrl+I unambiguously; others
    /// ignore the request. Turn it off to receive only legacy encodings.
    /// <para>
    /// Setting it means constructing the terminal yourself and passing it to
    /// <see cref="Core.App.Run"/>, which then does not dispose it — dispose it yourself
    /// (<c>using var terminal = new AnsiTerminal { KittyKeyboard = false };</c>), or raw
    /// mode and the alternate screen outlive the app.
    /// </para>
    /// </summary>
    public bool KittyKeyboard { get; init; } = true;

    /// <summary>
    /// On host streams, <see cref="AnsiTerminalOptions.ColorProfile"/>, or
    /// <see cref="Styling.ColorProfile.Ansi"/> when the host gave none. On the console,
    /// null, so <see cref="Core.App"/> detects it from this process's environment.
    /// </summary>
    public Styling.ColorProfile? ColorProfile { get; }

    /// <summary>
    /// On host streams, <see cref="AnsiTerminalOptions.HasDarkBackground"/>; on the console,
    /// null, so <see cref="Core.App"/> asks the terminal itself.
    /// </summary>
    public bool? HasDarkBackground { get; }

    /// <inheritdoc/>
    /// <remarks>
    /// On host streams with <see cref="AnsiTerminalOptions.SizeQueryInterval"/> set, the size
    /// the terminal last reported, once it has answered; until then, and otherwise,
    /// <see cref="AnsiTerminalOptions.GetSize"/>.
    /// </remarks>
    public int Width => CurrentSize.Width;
    /// <inheritdoc/>
    /// <remarks>As for <see cref="Width"/>.</remarks>
    public int Height => CurrentSize.Height;

    private Size CurrentSize
    {
        get
        {
            lock (_sizeGate)
                if (_reportedSize is { } reported) return reported;
            return _getSize();
        }
    }

    /// <inheritdoc/>
    public IObservable<InputEvent> Input => _inputSubject;
    /// <summary>
    /// Raised when the terminal is resized: on the console, on SIGWINCH (Unix) or when
    /// polling sees the window change (Windows); on host streams, by
    /// <see cref="NotifyResize"/>.
    /// </summary>
    public event EventHandler<TerminalResizedEventArgs>? Resized;

    /// <summary>
    /// Report that the terminal is now <paramref name="width"/> × <paramref name="height"/>
    /// cells: raises <see cref="Resized"/> and posts a <see cref="ResizeInputEvent"/> on
    /// <see cref="Input"/>, exactly as a resize of the console does, so the app redraws at
    /// the new size. Call it after <see cref="AnsiTerminalOptions.GetSize"/> starts
    /// returning the new size — an SSH window-change request or a pty resize is the usual
    /// trigger. Ignored after <see cref="Dispose"/>.
    /// </summary>
    /// <param name="width">New width in columns.</param>
    /// <param name="height">New height in rows.</param>
    public void NotifyResize(int width, int height) => RaiseResize(width, height);

    private void RaiseResize(int width, int height)
    {
        if (_disposed) return;
        _inputSubject.OnNext(new ResizeInputEvent(width, height));
        Resized?.Invoke(this, new TerminalResizedEventArgs(width, height));
    }

    // ── Output ───────────────────────────────────────────────────────

    /// <inheritdoc/>
    public void Write(string ansiText)
    {
        _outputBuffer.Append(ansiText);
    }

    /// <inheritdoc/>
    public void Clear()
    {
        _outputBuffer.Clear();
    }

    /// <inheritdoc/>
    public void Flush()
    {
        if (_outputBuffer.Length == 0) return;
        _out.Write(_outputBuffer);
        _out.Flush();
        _outputBuffer.Clear();
    }

    /// <summary>Whether the terminal has said it supports synchronized output, for tests.</summary>
    internal bool SynchronizedOutputSupported => _synchronizedOutput;

    /// <summary>
    /// Starts a frame the terminal holds until <see cref="EndSynchronizedUpdate"/>, by
    /// buffering <c>CSI ? 2026 h</c> ahead of it — once the terminal has answered, after
    /// <see cref="EnterRawMode"/>, that it supports synchronized output. Until then, and on
    /// terminals that do not, it does nothing and frames go out as before.
    /// </summary>
    public void BeginSynchronizedUpdate()
    {
        if (!_synchronizedOutput || _inSynchronizedUpdate) return;
        _outputBuffer.Append(SynchronizedUpdateBegin);
        _inSynchronizedUpdate = true;
    }

    /// <summary>
    /// Ends a frame begun with <see cref="BeginSynchronizedUpdate"/> by buffering
    /// <c>CSI ? 2026 l</c>, so the frame and its end reach the terminal in the same flush.
    /// Does nothing when no update was begun.
    /// </summary>
    public void EndSynchronizedUpdate()
    {
        if (!_inSynchronizedUpdate) return;
        _outputBuffer.Append(SynchronizedUpdateEnd);
        _inSynchronizedUpdate = false;
    }

    /// <summary>
    /// Writes <c>ESC ] 52 ; c ; &lt;base64 of the UTF-8 text&gt; BEL</c> and flushes. The
    /// caller holds off frames, so the sequence is not inside one.
    /// </summary>
    public void SetClipboard(string text)
    {
        _outputBuffer.Append("\x1b]52;c;").Append(Convert.ToBase64String(Encoding.UTF8.GetBytes(text))).Append('\a');
        Flush();
    }

    /// <summary>
    /// Writes <c>ESC ] 52 ; c ; ? BEL</c> and flushes. The caller holds off frames, so the
    /// sequence is not inside one.
    /// </summary>
    public void RequestClipboard()
    {
        _outputBuffer.Append("\x1b]52;c;?\a");
        Flush();
    }

    // ── Cursor ───────────────────────────────────────────────────────

    /// <summary>
    /// Shows or hides the hardware cursor. The sequence goes into the output buffer behind
    /// whatever is already there, and the buffer is flushed at once.
    /// </summary>
    public void SetCursorVisible(bool visible)
    {
        // Buffered, so it reaches the terminal in order with the frame around it — inside a
        // synchronized update, not ahead of it at the cursor's old place, as a direct write
        // did. Flushed here because the quit path calls this after the render loop has
        // stopped, and nothing else would flush the buffer. An early flush inside a
        // synchronized update is harmless: the terminal holds everything until its end.
        _outputBuffer.Append(visible ? "\x1b[?25h" : "\x1b[?25l");
        Flush();
    }

    /// <summary>
    /// Buffers DECSCUSR (<c>CSI Ps SP q</c>) behind whatever is already there, so the shape
    /// reaches the terminal in order with the frame around it, inside its synchronized
    /// update. Not flushed here: the renderer calls it mid-frame. The terminal's default
    /// comes back with <c>CSI 0 SP q</c> from <see cref="Dispose"/> if the shape was left set.
    /// </summary>
    public void SetCursorShape(Shape shape, bool blink)
    {
        // Odd values blink, even are steady; 0 is the terminal's own setting, blink included.
        int ps = shape == Shape.Default ? 0 : ((int)shape * 2) - (blink ? 1 : 0);
        _outputBuffer.Append("\x1b[").Append(ps).Append(" q");
        _cursorShapeSet = shape != Shape.Default;
    }

    /// <summary>Appends an ANSI cursor-position escape sequence (converts 0-based col/row to 1-based ANSI).</summary>
    public void SetCursorPosition(int col, int row)
    {
        // ANSI cursor position is 1-indexed
        _outputBuffer.Append($"\x1b[{row + 1};{col + 1}H");
    }

    // ── Title ────────────────────────────────────────────────────────

    /// <inheritdoc/>
    public void SetTitle(string title)
    {
        _outputBuffer.Append($"\x1b]0;{title}\x07");
    }

    // ── Screen mode ──────────────────────────────────────────────────

    /// <inheritdoc/>
    public void EnterAlternateScreen()
    {
        _out.Write("\x1b[?1049h");
        _onAlternateScreen = true;
        if (_rawMode) PushKeyboardFlags();
        _out.Flush();
    }

    /// <inheritdoc/>
    public void ExitAlternateScreen()
    {
        // Off the alternate screen, ?1049l still restores the saved cursor — to the
        // top-left when none was saved — which would move an inline app's cursor off the
        // line under its last frame as the app ends. Dispose calls this regardless.
        if (!_onAlternateScreen) return;
        PopKeyboardFlags();
        _out.Write("\x1b[?1049l");
        _onAlternateScreen = false;
        // Raw mode already ended while on the alternate screen: the main screen's push is
        // still on its stack, and this is the first chance to undo it.
        if (!_rawMode) PopKeyboardFlags();
        _out.Flush();
    }

    // ── Capability probe ─────────────────────────────────────────────

    /// <summary>True when the terminal runs over host streams rather than the process console.</summary>
    internal bool UsesHostStreams => _streamInput is not null;

    /// <summary>
    /// Refuses a probe the input loop would race: once raw mode is on, the loop owns the
    /// input reader, and a probe reading beside it would take the user's keys or lose the
    /// answer to the loop.
    /// </summary>
    internal void ThrowIfCannotProbe()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_rawMode)
            throw new InvalidOperationException(
                "Detect capabilities before EnterRawMode (before App.Run): once raw mode is on, the input loop owns the terminal's input.");
    }

    /// <summary>
    /// Ask a host-stream terminal whether it implements Kitty graphics, writing the query to
    /// its output and reading the answer through its own input reader. Sharing the reader is
    /// the point: a stream read cannot be cancelled, so one that times out stays pending,
    /// and only in this reader does whatever it returns later reach the input loop.
    /// </summary>
    internal KittyProbeResult ProbeKittyGraphics(TimeSpan timeout, Func<TimeSpan>? elapsed = null) =>
        Probe(timeout, elapsed).Kitty;

    /// <summary><see cref="ProbeKittyGraphics"/> that also asks for the background colour.</summary>
    internal TerminalProbeResult Probe(TimeSpan timeout, Func<TimeSpan>? elapsed = null)
    {
        ThrowIfCannotProbe();
        if (_streamInput is null)
            throw new InvalidOperationException("Only a host-stream terminal is probed through its own reader.");

        _out.Write(TerminalProbe.BuildQueries() + TerminalProbe.DeviceAttributesQuery);
        _out.Flush();
        return TerminalProbe.AwaitReplies(_streamInput, timeout, elapsed);
    }

    // ── Input mode ───────────────────────────────────────────────────

    /// <inheritdoc/>
    public void EnterRawMode()
    {
        if (_rawMode) return;

        if (!_ownsRawMode)
        {
            // The host set raw mode on its side; the process console is not this terminal.
        }
        else if (OperatingSystem.IsWindows())
        {
            WindowsConsole.TryEnableRawMode();
        }
#if !WINDOWS
        else if (Termios.GetAttr() is { } saved && Termios.MakeRaw(saved))
        {
            _savedTermios = saved;
        }
#endif
        _rawMode = true;

        PushKeyboardFlags();
        _out.Flush();

        StartInputThread();
        // Host streams have no window to watch: their host calls NotifyResize.
        if (_streamInput is null) RegisterSigwinch();

        // Ask once the input loop is reading, so the answer is taken in like any reply.
        // Nothing waits for it: frames drawn before it arrives are simply not wrapped.
        if (!_synchronizedOutputQueried)
        {
            _synchronizedOutputQueried = true;
            _out.Write(SynchronizedOutputQuery);
            _out.Flush();
        }

        if (_streamInput is not null && _sizeQueryInterval is { } interval)
        {
            _out.Write(ResizeReportsOn);
            _out.Flush();
            // The first query at once: the size the host started with may already be stale.
            _sizeQueryTimer = _timeProvider.CreateTimer(_ => QuerySize(), null, TimeSpan.Zero, interval);
        }
    }

    private void QuerySize()
    {
        if (_disposed || !_rawMode) return;
        try
        {
            // One write, through the synchronized writer: it lands between frames, never
            // inside one, since a frame also reaches the writer as a single write.
            _out.Write(SizeQuery);
            _out.Flush();
        }
        catch
        {
            // A timer thread has no one to report to; a gone client ends input anyway.
        }
    }

    /// <summary>
    /// The terminal said how big it is. A size different from the one the app is drawing at
    /// is a resize, raised as one; the same size, which is most polls, changes nothing.
    /// </summary>
    private void OnSizeReport(WindowSizeReportEvent report)
    {
        var size = new Size(report.Width, report.Height);
        Size previous;
        lock (_sizeGate)
        {
            previous = _reportedSize ?? _getSize();
            _reportedSize = size;
        }
        if (size != previous) RaiseResize(size.Width, size.Height);
    }

    /// <inheritdoc/>
    public void ExitRawMode()
    {
        if (!_rawMode) return;

        if (_sizeQueryTimer is not null)
        {
            _sizeQueryTimer.Dispose();
            _sizeQueryTimer = null;
            _out.Write(ResizeReportsOff);
        }
        PopKeyboardFlags();
        _out.Flush();
        Interlocked.Increment(ref _inputGeneration); // retire the reader

        if (!_ownsRawMode)
        {
            // Nothing was changed on the process console.
        }
        else if (OperatingSystem.IsWindows())
        {
            WindowsConsole.TryRestoreMode();
        }
#if !WINDOWS
        else if (_savedTermios is { } saved)
        {
            Termios.Restore(saved);
            _savedTermios = null;
        }
#endif
        _rawMode = false;
    }

    private void PushKeyboardFlags()
    {
        if (!KittyKeyboard) return;
        ref bool pushed = ref (_onAlternateScreen ? ref _keyboardPushedAlternate : ref _keyboardPushedMain);
        if (pushed) return;
        _out.Write(KittyKeyboardPush);
        pushed = true;
    }

    private void PopKeyboardFlags()
    {
        ref bool pushed = ref (_onAlternateScreen ? ref _keyboardPushedAlternate : ref _keyboardPushedMain);
        if (!pushed) return;
        _out.Write(KittyKeyboardPop);
        pushed = false;
    }

    // ── Mouse ─────────────────────────────────────────────────────

    /// <inheritdoc/>
    public void EnableMouse(MouseMode mode = MouseMode.ButtonEvents)
    {
        if (_mouseEnabled) return;
        _mouseEnabled = true;
        // SGR extended mouse (1006) gives unlimited col/row range.
        // Basic tracking (1000) is the compatibility fallback.
        var seq = mode == MouseMode.AllMotion
            ? "\x1b[?1003h\x1b[?1006h"   // all-motion + SGR
            : "\x1b[?1000h\x1b[?1006h";  // button-events + SGR
        if (_ownsRawMode && OperatingSystem.IsWindows()) WindowsConsole.SetMouseCapture(true);
        _out.Write(seq);
        _out.Flush();
    }

    /// <inheritdoc/>
    public void DisableMouse()
    {
        if (!_mouseEnabled) return;
        _mouseEnabled = false;
        _out.Write("\x1b[?1003l\x1b[?1000l\x1b[?1006l");
        _out.Flush();
        if (_ownsRawMode && OperatingSystem.IsWindows()) WindowsConsole.SetMouseCapture(false);
    }

    // ── Paste ─────────────────────────────────────────────────────

    /// <inheritdoc/>
    public void EnableBracketedPaste()
    {
        if (_pasteEnabled) return;
        _pasteEnabled = true;
        _out.Write("\x1b[?2004h");
        _out.Flush();
    }

    /// <inheritdoc/>
    public void DisableBracketedPaste()
    {
        if (!_pasteEnabled) return;
        _pasteEnabled = false;
        _out.Write("\x1b[?2004l");
        _out.Flush();
    }

    // ── Focus ─────────────────────────────────────────────────────

    /// <inheritdoc/>
    public void EnableFocusReporting()
    {
        if (_focusReportingEnabled) return;
        _focusReportingEnabled = true;
        _out.Write("\x1b[?1004h");
        _out.Flush();
    }

    /// <inheritdoc/>
    public void DisableFocusReporting()
    {
        if (!_focusReportingEnabled) return;
        _focusReportingEnabled = false;
        _out.Write("\x1b[?1004l");
        _out.Flush();
    }

    // ── Input thread ─────────────────────────────────────────────────

    private void StartInputThread()
    {
        // Each raw-mode session gets its own reader; ExitRawMode retires it by moving the
        // generation on, so stdin is never read while the terminal is back in cooked mode
        // (a child process run in between would otherwise lose keystrokes to it).
        int generation = Interlocked.Increment(ref _inputGeneration);
        _inputThread = new Thread(() => ReadInputLoop(generation))
        {
            IsBackground = true,
            Name = "ConsoleForge.Input"
        };
        _inputThread.Start();
    }

    private void ReadInputLoop(int generation)
    {
        var reader = _streamInput ?? StdinReader.Open();
        if (reader is null) return; // stdin redirected or not a console: no keyboard

        var decoder = new InputDecoder();
        var chars   = new char[StdinReader.MinBufferSize];
        var events  = new List<InputEvent>();

        while (!_disposed && generation == Volatile.Read(ref _inputGeneration))
        {
            int pending = decoder.PendingTimeoutMs;
            int n = reader.Read(chars, pending > 0 ? pending : IdlePollMs);

            if (n == StdinReader.Closed)
            {
                // On host streams the client has gone: end of input, a failed read, or a
                // failed write (which stops the reader). Completing Input tells App, which
                // lets the model finish up and then quits. Not on the console, where stdin
                // closing means the session is already gone, and not when Dispose stopped
                // the reader, which completes Input itself.
                if (_streamInput is not null && !_disposed)
                    _inputSubject.OnCompleted();
                break;
            }
            if (n == 0)
            {
                // Quiet for the whole timeout: a held ESC is the Escape key after all.
                if (pending > 0) decoder.Flush(events);
            }
            else if (n > 0)
            {
                decoder.Feed(chars.AsSpan(0, n), events);
            }

            foreach (var ev in events)
            {
                // Replies to terminal queries are the framework's business; a model must
                // never see one as keys. Graphics errors go on to App, which acts on an
                // evicted image (ENOENT); OK replies, device attributes and mode reports
                // go nowhere.
                if (ev is DeviceAttributesEvent) continue;
                // A background colour that arrived after the probe gave up: the answer is
                // lost, and typed as keys it would be worse.
                if (ev is BackgroundColorEvent) continue;
                if (ev is WindowSizeReportEvent sizeReport)
                {
                    OnSizeReport(sizeReport);
                    continue;
                }
                if (ev is ModeReportEvent report)
                {
                    // 1 set or 2 reset: the terminal can hold frames. 0 unknown and 4
                    // permanently reset cannot; 3 permanently set already holds every
                    // frame, so wrapping would change nothing.
                    if (report.Mode == SynchronizedOutputMode)
                        _synchronizedOutput = report.Value is 1 or 2;
                    continue;
                }
                if (ev is KittyGraphicsReplyEvent { Message: "OK" }) continue;
                if (_disposed) break;
                _inputSubject.OnNext(ev);
            }
            events.Clear();
        }
    }

    // ── SIGWINCH / resize polling ─────────────────────────────────────

    private void RegisterSigwinch()
    {
        if (_sigwinchRegistration is not null || _resizePollingThread is not null) return;

        if (OperatingSystem.IsWindows())
        {
            StartResizePolling();
            return;
        }

        try
        {
            _sigwinchRegistration = PosixSignalRegistration.Create(
                PosixSignal.SIGWINCH,
                _ =>
                {
                    var size = _getSize();
                    RaiseResize(size.Width, size.Height);
                });
        }
        catch
        {
            // Not available on all platforms — ignore
        }
    }

    /// <summary>
    /// Windows fallback: polls the console window size every 100 ms and fires resize
    /// events on change.
    /// </summary>
    private void StartResizePolling()
    {
        var (lastW, lastH) = _getSize();

        _resizePollingThread = new Thread(() =>
        {
            while (!_stopResizePolling && !_disposed)
            {
                Thread.Sleep(100);
                try
                {
                    var (w, h) = _getSize();
                    if (w != lastW || h != lastH)
                    {
                        lastW = w;
                        lastH = h;
                        RaiseResize(w, h);
                    }
                }
                catch
                {
                    // Console may be unavailable during shutdown — stop quietly
                    break;
                }
            }
        })
        {
            IsBackground = true,
            Name = "ConsoleForge.ResizePoller"
        };
        _resizePollingThread.Start();
    }

    // ── IDisposable ──────────────────────────────────────────────────

    /// <summary>
    /// Restores raw mode and alternate screen, completes the input observable, and
    /// disposes the SIGWINCH registration. Safe to call multiple times.
    /// <para>
    /// On host streams (<see cref="AnsiTerminal(AnsiTerminalOptions)"/>) the input thread
    /// has ended by the time this returns, even if <see cref="AnsiTerminalOptions.Input"/>
    /// is blocked waiting for data: the read is cancelled, and the thread stops waiting for
    /// it. A stream that ignores cancellation keeps that one read pending inside the stream
    /// until data arrives, the stream ends, or the host closes it; whatever it then
    /// returns is discarded. Neither stream is disposed — the host owns both, and closing
    /// <see cref="AnsiTerminalOptions.Input"/> after this is what releases such a read.
    /// </para>
    /// </summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        _stopResizePolling = true;

        // Never leave the terminal holding frames: a render that died between Begin and End
        // may already have sent the set. Written directly; the buffer may never be flushed.
        if (_synchronizedOutput)
        {
            try { _out.Write(SynchronizedUpdateEnd); _out.Flush(); } catch { /* ensure cleanup */ }
        }
        try { DisableMouse(); } catch { /* ensure cleanup */ }
        try { DisableBracketedPaste(); } catch { /* ensure cleanup */ }
        try { DisableFocusReporting(); } catch { /* ensure cleanup */ }
        try { ExitRawMode(); } catch { /* ensure cleanup */ }
        try { ExitAlternateScreen(); } catch { /* ensure cleanup */ }
        // Before the cursor is shown, and in the same flush: a shape left behind outlives
        // the process, in the shell the user returns to.
        try { if (_cursorShapeSet) SetCursorShape(Shape.Default, blink: false); } catch { /* ensure cleanup */ }
        // After ExitAlternateScreen: ?1049l restores saved cursor state on
        // some terminals (VTE, tmux), which would re-hide a cursor shown
        // while still on the alternate screen.
        try { SetCursorVisible(true); } catch { /* ensure cleanup */ }

        _sigwinchRegistration?.Dispose();

        if (_streamInput is not null)
        {
            _streamInput.Stop();
            // The reader returns at once once stopped; the bound only guards against a
            // subscriber blocking the input thread inside OnNext. Joining means no event is
            // published after Dispose returns, and a test host can rely on the thread being
            // gone. Not from the input thread itself: a subscriber may dispose on a key.
            var thread = _inputThread;
            if (thread is not null && thread != Thread.CurrentThread)
                thread.Join(TimeSpan.FromSeconds(1));
        }

        _inputSubject.OnCompleted();
        _inputSubject.Dispose();
    }
}