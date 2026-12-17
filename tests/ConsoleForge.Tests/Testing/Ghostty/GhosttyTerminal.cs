using System.IO.Pipes;
using System.Text;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Terminal;

namespace ConsoleForge.Testing.Ghostty;

/// <summary>
/// An <see cref="ITerminal"/> for tests that runs the production byte path into a real
/// terminal engine: a host-stream <see cref="AnsiTerminal"/> does all the encoding, and its
/// output stream feeds libghostty-vt. The test surface mirrors <see cref="VirtualTerminal"/>
/// (<see cref="Lines"/>, <see cref="ScreenContent"/>, <see cref="WaitForFrames"/>,
/// <see cref="EnqueueKey"/>, <see cref="SimulateResize"/>), so a test can switch hosts.
/// </summary>
/// <remarks>
/// <para>
/// Every <see cref="ITerminal"/> call is forwarded to the inner <see cref="AnsiTerminal"/>;
/// this class adds only frame counting and the test surface. Bytes reach ghostty
/// synchronously inside <see cref="AnsiTerminal.Flush"/>, so once a frame is counted the
/// screen already shows it.
/// </para>
/// <para>
/// Replies the terminal sends back (cursor reports, device attributes, Kitty graphics
/// acknowledgements) are queued, not fed to input: <see cref="TakeReplies"/> returns them,
/// and <see cref="DeliverReplies"/> hands them to the input pipe when a test wants the
/// application to read them, or <see cref="AutoDeliverReplies"/> does so after every write,
/// as a real terminal answers. Keys from <see cref="EnqueueKey"/> are injected as events,
/// as <see cref="VirtualTerminal"/> does; <see cref="SendInput"/> and <see cref="PressKey"/>
/// instead write bytes to the input pipe, which the real <c>InputDecoder</c> decodes.
/// </para>
/// </remarks>
public sealed class GhosttyTerminal : ITerminal
{
    private readonly GhosttyScreen _screen;
    private readonly AnsiTerminal _terminal;
    private readonly AnonymousPipeServerStream _inputWriter = new(PipeDirection.Out);
    private readonly AnonymousPipeClientStream _inputReader;
    private readonly Subject<InputEvent> _injected = new();
    private readonly IObservable<InputEvent> _input;
    private Size _size;
    private bool _disposed;

    // Frame signalling, as in VirtualTerminal: a frame is one ITerminal.Flush.
    private readonly object _frameGate = new();
    private readonly List<(int Threshold, TaskCompletionSource Signal)> _frameWaiters = [];
    private int _framesFlushed;

    /// <summary>Creates a terminal of <paramref name="width"/> × <paramref name="height"/> cells.</summary>
    /// <param name="width">Columns.</param>
    /// <param name="height">Rows.</param>
    /// <param name="graphemeClustering">
    /// Starts with mode 2027 (grapheme clustering) set, as Ghostty the app does by default.
    /// libghostty-vt's own default is off, which measures each codepoint on its own: an
    /// emoji with VS16 stays one column, a ZWJ sequence takes two per emoji.
    /// </param>
    /// <param name="kittyKeyboard">
    /// <see cref="AnsiTerminal.KittyKeyboard"/>: whether raw mode asks for the Kitty
    /// keyboard protocol, which changes what ghostty's key encoder sends.
    /// </param>
    /// <param name="colorProfile">
    /// What the terminal reports to the app, as a host would from the client's
    /// <c>TERM</c>/<c>COLORTERM</c>. TrueColor, which ghostty shows, so frames never depend
    /// on the terminal the tests run in.
    /// </param>
    /// <param name="sizeQueryInterval">
    /// <see cref="AnsiTerminalOptions.SizeQueryInterval"/>: asks ghostty its size, as a host
    /// without resize notifications would. Null, the default, never asks.
    /// </param>
    /// <param name="time">The clock behind <paramref name="sizeQueryInterval"/>.</param>
    /// <exception cref="InvalidOperationException">libghostty-vt cannot be loaded.</exception>
    public GhosttyTerminal(int width = 80, int height = 24, bool graphemeClustering = false, bool kittyKeyboard = true,
        Styling.ColorProfile colorProfile = Styling.ColorProfile.TrueColor,
        TimeSpan? sizeQueryInterval = null, TimeProvider? time = null)
    {
        _size = new Size(width, height);
        _screen = new GhosttyScreen(width, height);
        if (graphemeClustering) _screen.SetModeDefault(2027, true);
        _inputReader = new AnonymousPipeClientStream(PipeDirection.In, _inputWriter.ClientSafePipeHandle);
        _terminal = new AnsiTerminal(new AnsiTerminalOptions
        {
            Output = new ScreenStream(_screen, AfterWrite),
            Input = _inputReader,
            GetSize = () => _size,
            ColorProfile = colorProfile,
            SizeQueryInterval = sizeQueryInterval,
            TimeProvider = time,
        })
        {
            KittyKeyboard = kittyKeyboard,
        };
        _input = _terminal.Input.Merge(_injected);
    }

    // ── ITerminal ─────────────────────────────────────────────────────

    /// <inheritdoc/>
    public int Width => _terminal.Width;

    /// <inheritdoc/>
    public int Height => _terminal.Height;

    /// <inheritdoc/>
    public void Write(string ansiText) => _terminal.Write(ansiText);

    /// <inheritdoc/>
    public void Clear() => _terminal.Clear();

    /// <summary>Flushes to ghostty and counts a frame, releasing <see cref="WaitForFrames"/> waiters.</summary>
    public void Flush()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _terminal.Flush();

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

    /// <inheritdoc/>
    public void SetCursorVisible(bool visible) => _terminal.SetCursorVisible(visible);

    /// <inheritdoc/>
    public void SetCursorPosition(int col, int row) => _terminal.SetCursorPosition(col, row);

    /// <inheritdoc/>
    public void SetCursorShape(ConsoleForge.Layout.CursorShape shape, bool blink) => _terminal.SetCursorShape(shape, blink);

    /// <inheritdoc/>
    public void SetTitle(string title) => _terminal.SetTitle(title);

    /// <inheritdoc/>
    public void EnterAlternateScreen() => _terminal.EnterAlternateScreen();

    /// <inheritdoc/>
    public void ExitAlternateScreen() => _terminal.ExitAlternateScreen();

    /// <inheritdoc/>
    public void EnterRawMode() => _terminal.EnterRawMode();

    /// <inheritdoc/>
    public void ExitRawMode() => _terminal.ExitRawMode();

    /// <inheritdoc/>
    public void EnableMouse(MouseMode mode = MouseMode.ButtonEvents) => _terminal.EnableMouse(mode);

    /// <inheritdoc/>
    public void DisableMouse() => _terminal.DisableMouse();

    /// <inheritdoc/>
    public void EnableBracketedPaste() => _terminal.EnableBracketedPaste();

    /// <inheritdoc/>
    public void DisableBracketedPaste() => _terminal.DisableBracketedPaste();

    /// <inheritdoc/>
    public void EnableFocusReporting() => _terminal.EnableFocusReporting();

    /// <inheritdoc/>
    public void DisableFocusReporting() => _terminal.DisableFocusReporting();

    /// <inheritdoc/>
    public Styling.ColorProfile? ColorProfile => _terminal.ColorProfile;

    /// <inheritdoc/>
    public void BeginSynchronizedUpdate() => _terminal.BeginSynchronizedUpdate();

    /// <inheritdoc/>
    public void EndSynchronizedUpdate() => _terminal.EndSynchronizedUpdate();

    /// <summary>Events decoded from the input pipe, merged with those injected by the test.</summary>
    public IObservable<InputEvent> Input => _input;

    /// <inheritdoc/>
    public event EventHandler<TerminalResizedEventArgs>? Resized
    {
        add => _terminal.Resized += value;
        remove => _terminal.Resized -= value;
    }

    /// <summary>
    /// Disposes the inner <see cref="AnsiTerminal"/>, whose cleanup sequences (leave the
    /// alternate screen, show the cursor) reach ghostty. The screen stays readable
    /// afterwards, as <see cref="VirtualTerminal"/>'s does, so a test can assert on what
    /// teardown left behind; its native state is freed when this object is collected.
    /// </summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _terminal.Dispose();
        _injected.OnCompleted();
        _inputWriter.Dispose();
        _inputReader.Dispose();
    }

    // ── Test inspection surface ───────────────────────────────────────

    /// <summary>The ghostty screen, for state <see cref="VirtualTerminal"/> has no equivalent of.</summary>
    internal GhosttyScreen Screen => _screen;

    /// <summary>
    /// The active screen, one string per row. A wide character is one string element
    /// covering two columns; see <see cref="GhosttyScreen.Lines"/>.
    /// </summary>
    public string[] Lines => _screen.Lines();

    /// <summary>The screen, cursor, title and modes as an immutable <see cref="ScreenSnapshot"/>.</summary>
    public ScreenSnapshot Snapshot() => _screen.Snapshot();

    /// <summary>All rows joined with newlines.</summary>
    public string ScreenContent => string.Join("\n", Lines);

    /// <summary>Frames flushed to this terminal since it was created.</summary>
    public int FramesFlushed
    {
        get { lock (_frameGate) return _framesFlushed; }
    }

    /// <summary>
    /// A task completing once at least <paramref name="count"/> frames have been flushed.
    /// Same contract as <see cref="VirtualTerminal.WaitForFrames"/>: take
    /// <see cref="FramesFlushed"/> as a baseline before injecting, then wait for baseline + 1.
    /// </summary>
    public Task WaitForFrames(int count)
    {
        lock (_frameGate)
        {
            if (_framesFlushed >= count) return Task.CompletedTask;

            // Complete off the render path, so test code never runs inside the loop.
            var signal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _frameWaiters.Add((count, signal));
            return signal.Task;
        }
    }

    /// <summary>The production terminal every call is forwarded to, for APIs that take one.</summary>
    internal AnsiTerminal Inner => _terminal;

    /// <summary>Bytes the terminal has written back since the last call.</summary>
    public byte[] TakeReplies() => _screen.TakeReplies();

    /// <summary>
    /// Writes the terminal's replies into the input pipe after every write to it, as a real
    /// terminal answers a query: what a probe needs, since it reads the answer inside the
    /// call that wrote the question. Off by default, because nothing may be reading the
    /// pipe, and a write to a full pipe would block.
    /// </summary>
    public bool AutoDeliverReplies { get; set; }

    /// <summary>
    /// Writes the terminal's queued replies into the input pipe, where the
    /// <see cref="AnsiTerminal"/> reads them as it would a real terminal's. Explicit, so a
    /// test decides when the application sees them.
    /// </summary>
    /// <returns>The reply text delivered, for assertions.</returns>
    public string DeliverReplies()
    {
        var replies = _screen.TakeReplies();
        SendInput(replies);
        return Encoding.UTF8.GetString(replies);
    }

    /// <summary>Writes <paramref name="text"/> as UTF-8 to the input pipe, as typed keys.</summary>
    public void SendInput(string text) => SendInput(Encoding.UTF8.GetBytes(text));

    /// <summary>
    /// Sends the bytes ghostty's key encoder produces for <paramref name="key"/> under the
    /// modes currently set, which is what a user pressing it in Ghostty would send.
    /// </summary>
    /// <returns>The bytes sent, for failure messages.</returns>
    internal byte[] PressKey(GhosttyKey key, GhosttyMods mods = GhosttyMods.None, string? text = null, char unshifted = '\0')
    {
        var bytes = _screen.EncodeKey(key, mods, text, unshifted);
        SendInput(bytes);
        return bytes;
    }

    /// <summary>Sends the bytes ghostty's mouse encoder produces for an event at a cell.</summary>
    /// <returns>The bytes sent; empty when the modes set report nothing.</returns>
    internal byte[] SendMouse(
        GhosttyMouseAction action, GhosttyMouseButton? button, int column, int row,
        GhosttyMods mods = GhosttyMods.None, bool anyButtonPressed = false)
    {
        var bytes = _screen.EncodeMouse(action, button, column, row, mods, anyButtonPressed);
        SendInput(bytes);
        return bytes;
    }

    private void SendInput(byte[] bytes)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (bytes.Length == 0) return;
        _inputWriter.Write(bytes);
        _inputWriter.Flush();
    }

    // Outside ghostty's write callback, which must not block or re-enter the terminal.
    private void AfterWrite()
    {
        if (AutoDeliverReplies && !_disposed) SendInput(_screen.TakeReplies());
    }

    // ── Test injection surface ────────────────────────────────────────

    /// <summary>Delivers a key event to <see cref="Input"/>, as <see cref="VirtualTerminal.EnqueueKey"/> does.</summary>
    public void EnqueueKey(KeyMsg key)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _injected.OnNext(new KeyInputEvent(key));
    }

    /// <summary>
    /// Resizes the ghostty grid and tells nobody, as a client's window changing behind a
    /// transport that does not carry resizes: the host's size stays what it was.
    /// </summary>
    public void ResizeScreenOnly(int newWidth, int newHeight)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _screen.Resize(newWidth, newHeight);
    }

    /// <summary>
    /// Resizes the ghostty grid, then tells the <see cref="AnsiTerminal"/>, which raises
    /// <see cref="Resized"/> and a <see cref="ResizeInputEvent"/> as for a real window.
    /// </summary>
    public void SimulateResize(int newWidth, int newHeight)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _screen.Resize(newWidth, newHeight);
        _size = new Size(newWidth, newHeight);
        _terminal.NotifyResize(newWidth, newHeight);
    }

    /// <summary>Write-only stream handing every byte straight to the ghostty screen.</summary>
    private sealed class ScreenStream(GhosttyScreen screen, Action afterWrite) : Stream
    {
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            screen.Write(buffer);
            afterWrite();
        }

        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }
}
