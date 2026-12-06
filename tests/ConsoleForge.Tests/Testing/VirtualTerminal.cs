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
    private readonly char[,] _screen;
    private int _cursorRow;
    private int _cursorCol;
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
        _screen = new char[height, width];
        for (var r = 0; r < height; r++)
            for (var c = 0; c < width; c++)
                _screen[r, c] = ' ';
    }

    // ── ITerminal: Dimensions ─────────────────────────────────────────
    /// <summary>Terminal width in columns. Updated by <see cref="SimulateResize"/>.</summary>
    public int Width { get; private set; }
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
        ApplyAnsiToScreen(ansiText);
        if (ready is not null)
            foreach (var signal in ready) signal.TrySetResult();
    }

    /// <summary>Clears the screen buffer, filling every cell with a space character.</summary>
    public void Clear()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        for (var r = 0; r < Height; r++)
            for (var c = 0; c < Width; c++)
                _screen[r, c] = ' ';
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
    /// <summary>No-op — cursor visibility is not tracked by the virtual terminal.</summary>
    public void SetCursorVisible(bool visible) { }

    /// <summary>Updates the internal cursor position used by the ANSI decoder for subsequent writes.</summary>
    /// <param name="col">Zero-based column.</param>
    /// <param name="row">Zero-based row.</param>
    public void SetCursorPosition(int col, int row)
    {
        _cursorRow = row;
        _cursorCol = col;
    }

    // ── ITerminal: Title ──────────────────────────────────────────────
    /// <summary>No-op — window title changes are not tracked by the virtual terminal.</summary>
    public void SetTitle(string title) { }

    // ── ITerminal: Screen mode ────────────────────────────────────────
    /// <summary>Records that the alternate screen has been entered. Checked by <see cref="ExitedCleanly"/>.</summary>
    public void EnterAlternateScreen()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _alternateScreen = true;
    }

    /// <summary>Records that the alternate screen has been exited. Checked by <see cref="ExitedCleanly"/>.</summary>
    public void ExitAlternateScreen()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _alternateScreen = false;
    }

    // ── ITerminal: Input mode ─────────────────────────────────────────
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

    /// <summary>No-op — mouse mode is not simulated by the virtual terminal.</summary>
    public void EnableMouse(MouseMode mode = ConsoleForge.Terminal.MouseMode.ButtonEvents) { }

    /// <summary>No-op.</summary>
    public void DisableMouse() { }

    /// <summary>True between <see cref="EnableBracketedPaste"/> and <see cref="DisableBracketedPaste"/>.</summary>
    public bool BracketedPasteEnabled { get; private set; }

    /// <summary>Records that bracketed paste was requested.</summary>
    public void EnableBracketedPaste() => BracketedPasteEnabled = true;

    /// <summary>Records that bracketed paste was turned off.</summary>
    public void DisableBracketedPaste() => BracketedPasteEnabled = false;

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
        _disposed = true;

        // Capture states before exiting so ExitedCleanly reflects whether
        // cleanup was needed (i.e., we were actually in those modes).
        bool wasRaw = _rawMode;
        bool wasAlt = _alternateScreen;

        if (_rawMode) ExitRawMode();
        if (_alternateScreen) ExitAlternateScreen();

        _exitedCleanly = wasRaw || wasAlt; // true if cleanup was performed
        _input.OnCompleted();
    }

    // ── Test inspection surface ───────────────────────────────────────

    /// <summary>The current rendered screen as an array of row strings.</summary>
    public string[] Lines
    {
        get
        {
            var lines = new string[Height];
            for (var r = 0; r < Height; r++)
            {
                var chars = new char[Width];
                for (var c = 0; c < Width; c++)
                    chars[c] = _screen[r, c];
                lines[r] = new string(chars);
            }
            return lines;
        }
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

    /// <summary>Enqueue a synthetic bracketed paste to be delivered to the Input observable.</summary>
    public void EnqueuePaste(string text)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _input.OnNext(new PasteInputEvent(text));
    }

    /// <summary>Trigger a synthetic resize event.</summary>
    public void SimulateResize(int newWidth, int newHeight)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        Width = newWidth;
        Height = newHeight;
        _input.OnNext(new ResizeInputEvent(newWidth, newHeight));
        Resized?.Invoke(this, new TerminalResizedEventArgs(newWidth, newHeight));
    }

    // ── ANSI decoder ─────────────────────────────────────────────────────────

    /// <summary>
    /// Parse <paramref name="ansi"/> and write printable characters into <see cref="_screen"/>,
    /// respecting cursor-movement sequences (<c>ESC[row;colH</c>) and erase-line sequences.
    /// All other escape sequences are consumed without writing.
    /// </summary>
    private void ApplyAnsiToScreen(string ansi)
    {
        int i = 0;
        while (i < ansi.Length)
        {
            if (ansi[i] == '\x1b' && i + 1 < ansi.Length && ansi[i + 1] == '[')
            {
                // CSI sequence: ESC [ <params> <final>
                int j = i + 2;
                while (j < ansi.Length && (ansi[j] < 0x40 || ansi[j] > 0x7E)) j++;

                if (j < ansi.Length)
                {
                    var final = ansi[j];
                    var param = ansi[(i + 2)..j];

                    switch (final)
                    {
                        case 'H': // cursor position ESC[row;colH or ESC[H
                        {
                            var parts = param.Split(';');
                            if (parts.Length == 2 &&
                                int.TryParse(parts[0], out int r) &&
                                int.TryParse(parts[1], out int c))
                            {
                                _cursorRow = r - 1;
                                _cursorCol = c - 1;
                            }
                            else
                            {
                                _cursorRow = 0;
                                _cursorCol = 0;
                            }
                            break;
                        }
                        case 'K': // erase in line: ESC[K or ESC[0K = erase to end; ESC[2K = erase whole line
                        {
                            if (param is "2")
                            {
                                for (var c = 0; c < Width; c++)
                                    if (_cursorRow >= 0 && _cursorRow < Height)
                                        _screen[_cursorRow, c] = ' ';
                            }
                            else // 0 or empty = erase to end of line
                            {
                                for (var c = _cursorCol; c < Width; c++)
                                    if (_cursorRow >= 0 && _cursorRow < Height && c >= 0)
                                        _screen[_cursorRow, c] = ' ';
                            }
                            break;
                        }
                        case 'J': // erase in display: ESC[2J = clear screen
                        {
                            if (param is "2" or "")
                            {
                                for (var r = 0; r < Height; r++)
                                    for (var c = 0; c < Width; c++)
                                        _screen[r, c] = ' ';
                            }
                            break;
                        }
                        // All other sequences (color, bold, etc.) — skip
                    }
                    i = j + 1;
                }
                else { i++; }
            }
            else if (ansi[i] == '\x1b')
            {
                // Non-CSI escape — skip until end of sequence
                int j = i + 1;
                while (j < ansi.Length && ansi[j] < '@') j++;
                i = j + 1;
            }
            else
            {
                var ch = ansi[i];
                if (ch == '\n')
                {
                    _cursorRow++;
                    _cursorCol = 0;
                }
                else if (ch == '\r')
                {
                    _cursorCol = 0;
                }
                else
                {
                    if (_cursorRow >= 0 && _cursorRow < Height &&
                        _cursorCol >= 0 && _cursorCol < Width)
                        _screen[_cursorRow, _cursorCol] = ch;
                    _cursorCol++;
                }
                i++;
            }
        }
    }
}