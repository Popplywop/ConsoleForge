namespace ConsoleForge.Core;

/// <summary>Factory for creating common command values.</summary>
public static class Cmd
{
    /// <summary>No-op command. Framework skips dispatch.</summary>
    public static readonly ICmd? None = null;

    /// <summary>Returns QuitMsg immediately, ending the program loop.</summary>
    public static ICmd Quit() => () => Task.FromResult<IMsg>(new QuitMsg());

    /// <summary>
    /// Returns the given message immediately (synchronous, no async gap).
    /// Useful when a model update needs to dispatch a follow-up message
    /// (e.g. <see cref="ThemeChangedMsg"/>) in the same event-loop tick.
    /// </summary>
    public static ICmd Msg(IMsg msg) => () => Task.FromResult(msg);

    /// <summary>
    /// Wrap an async function as a command.
    /// <paramref name="fn"/> receives a <see cref="CancellationToken"/> that is cancelled
    /// when the program is shutting down.
    /// </summary>
    public static ICmd Run(Func<CancellationToken, Task<IMsg>> fn) =>
        () => fn(CancellationToken.None);

    /// <summary>
    /// Wrap an async function as a command, binding a specific
    /// <see cref="CancellationToken"/> at creation time.
    /// </summary>
    public static ICmd Run(Func<CancellationToken, Task<IMsg>> fn, CancellationToken cancellationToken) =>
        () => fn(cancellationToken);

    /// <summary>
    /// Run all commands concurrently. Null commands filtered out.
    /// Returns null if zero cmds remain; the single cmd if one remains.
    /// Each command's message is delivered as soon as that command completes —
    /// batching is NOT a barrier (a slow fetch doesn't delay a fast tick).
    /// Nesting is safe: an inner Batch dispatches its own children the same way.
    /// </summary>
    public static ICmd? Batch(params ICmd?[] cmds)
    {
        var active = cmds.Where(c => c is not null).Cast<ICmd>().ToArray();
        if (active.Length == 0) return null;
        if (active.Length == 1) return active[0];

        // Resolve immediately to a dispatch request; the event loop fires each
        // child independently so results stream in as they complete.
        return () => Task.FromResult<IMsg>(new BatchDispatchMsg(active));
    }

    /// <summary>
    /// Send a raw-escape payload's content to the terminal now, ahead of the frame it
    /// first appears in, so that frame only has to place it.
    /// <para>
    /// For pixel graphics whose upload latency would otherwise land on the frame the image
    /// is meant to appear — visible under tmux, which forwards a large upload after the
    /// cells around it. Issue it from the <c>Update</c> that receives the bytes:
    /// <code>
    /// var cmd = caps.SupportsKittyGraphics
    ///     ? Cmd.Preload(KittyProtocol.CreatePayload(png, caps))
    ///     : Cmd.None;
    /// </code>
    /// The payload must have the same <see cref="Layout.IRawEscapePayload.ContentHash"/> as
    /// the one the widget will draw; for Kitty that means the same bytes and capabilities
    /// as the <see cref="Widgets.ImageWidget"/> gets.
    /// </para>
    /// <para>
    /// Best-effort, and never needed for correctness. Nothing is sent when the payload is
    /// on screen already, was preloaded already, has no transmit step
    /// (<see cref="Layout.IRawEscapePayload.Transmit"/> returns null), or no frame has been
    /// drawn yet; the image is then encoded in full when it first appears, as it would be
    /// without this. Produces no message.
    /// </para>
    /// </summary>
    /// <param name="payload">The payload a widget will later pass to <c>WriteRawEscape</c>.</param>
    public static ICmd Preload(Layout.IRawEscapePayload payload) =>
        () => Task.FromResult<IMsg>(new PreloadMsg(payload));

    /// <summary>
    /// Print <paramref name="text"/> as permanent lines above an inline viewport
    /// (<see cref="Viewport.Inline"/>): they scroll up with the terminal's output and stay
    /// in its scrollback, while the viewport stays below them. Each <c>'\n'</c> starts a
    /// new line, and a line wider than the terminal wraps as the terminal wraps it.
    /// </summary>
    /// <remarks>
    /// Written with the next frame, so the lines and the viewport under them appear
    /// together. Control characters other than <c>'\n'</c> are dropped, and a tab is a
    /// space. Does nothing on the alternate screen (<see cref="Viewport.FullScreen"/>),
    /// so a model can print in either mode. Produces no message.
    /// </remarks>
    /// <param name="text">The text to print.</param>
    public static ICmd Println(string text) => Println(Styling.StyledText.Of(text));

    /// <summary>
    /// <see cref="Println(string)"/> for text whose spans each have a style. A span's style
    /// is used as it is, without the theme: the lines outlive the app and its theme.
    /// </summary>
    /// <param name="text">The text to print.</param>
    public static ICmd Println(Styling.StyledText text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return () => Task.FromResult<IMsg>(new PrintAboveMsg(text));
    }

    /// <summary>
    /// Put <paramref name="text"/> on the system clipboard, by asking the terminal to with
    /// an OSC 52 escape sequence. That works over SSH and on a terminal over host streams,
    /// where it sets the clipboard of the client, which a platform clipboard API could
    /// not reach. An empty string is sent as it is and clears the clipboard on terminals
    /// that accept it.
    /// </summary>
    /// <remarks>
    /// Best effort: a terminal does not report whether it obeyed. Some ask the user first
    /// or refuse by default, and some limit the size of what they accept. tmux passes the
    /// request on only with <c>set -g set-clipboard on</c>. Works on the alternate screen
    /// and inline. Nothing is sent once the input has closed or while
    /// <see cref="Exec"/> has the terminal. Produces no message, changes no model and
    /// draws no frame.
    /// </remarks>
    /// <param name="text">The text for the clipboard.</param>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    public static ICmd SetClipboard(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return () => Task.FromResult<IMsg>(new SetClipboardMsg(text));
    }

    /// <summary>
    /// Ask the terminal for the text on the system clipboard, with an OSC 52 query. If it
    /// answers, <c>Update</c> receives a <see cref="ClipboardMsg"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Most terminals do not answer: reading the clipboard lets any program that can print
    /// to the terminal steal it, so they refuse, ignore the request or ask the user first.
    /// There is no timeout and no failure message, so the app may never hear back and must
    /// work without the reply. The text is untrusted input, like a paste.
    /// </para>
    /// <para>
    /// Only a reply to a request is delivered: a reply when none is outstanding is
    /// dropped, and a request allows one reply, however many were made before it came. A
    /// request nobody answers keeps allowing a reply until one arrives. Nothing is sent once
    /// the input has closed or while <see cref="Exec"/> has the terminal. The request
    /// produces no message itself and draws no frame.
    /// </para>
    /// </remarks>
    public static ICmd RequestClipboard() =>
        () => Task.FromResult<IMsg>(new RequestClipboardMsg());

    /// <summary>
    /// Suspend the app the way Ctrl+Z suspends a program in the shell: restore the
    /// terminal, stop the process, and when the shell continues it (<c>fg</c>) take the
    /// terminal back, redraw, and send <see cref="ResumeMsg"/>.
    /// </summary>
    /// <remarks>
    /// In raw mode Ctrl+Z reaches the model as a <see cref="KeyMsg"/> with
    /// <c>Ctrl</c> set rather than as a signal, so nothing suspends unless the model asks:
    /// map the key to this command, as an app maps Ctrl+C to <see cref="Quit"/>.
    /// Unix only. On Windows, which has no job control, and on a terminal over host
    /// streams, whose client the shell cannot see, it does nothing and no
    /// <see cref="ResumeMsg"/> follows.
    /// </remarks>
    public static ICmd Suspend() => static () => Task.FromResult<IMsg>(new SuspendMsg());

    /// <summary>
    /// Hand the terminal to another process — <c>$EDITOR</c>, <c>less</c>, a shell — and
    /// take it back when the process exits. The app leaves raw mode and the alternate
    /// screen (or erases its inline viewport), runs the process with the real terminal,
    /// restores everything, redraws in full, and sends
    /// <paramref name="onExit"/>'s message.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Nothing is drawn and no message is handled while the process runs; messages that
    /// arrive meanwhile wait in the queue. The process's standard streams must not be
    /// redirected — it needs the terminal itself — and it is not started through the
    /// shell, so to run a command line pass the shell as <c>FileName</c>.
    /// </para>
    /// <para>
    /// The process runs on this process's own console. A terminal on host streams (see
    /// <c>AnsiTerminalOptions</c>) is somebody else's, so there the process is not started
    /// and <see cref="ExecResult.Error"/> says why. Inline, the viewport is erased first,
    /// the process writes where it stood, and a fresh viewport is drawn under whatever it
    /// printed.
    /// </para>
    /// </remarks>
    /// <param name="startInfo">The process to run.</param>
    /// <param name="onExit">Maps how the process ended to the message <c>Update</c> receives.</param>
    public static ICmd Exec(System.Diagnostics.ProcessStartInfo startInfo, Func<ExecResult, IMsg> onExit)
    {
        ArgumentNullException.ThrowIfNull(startInfo);
        ArgumentNullException.ThrowIfNull(onExit);
        return () => Task.FromResult<IMsg>(new ExecMsg(startInfo, onExit));
    }

    /// <summary>
    /// Run commands serially: each waits for the previous to complete.
    /// Null commands filtered out.
    /// </summary>
    public static ICmd? Sequence(params ICmd?[] cmds)
    {
        var active = cmds.Where(c => c is not null).Cast<ICmd>().ToArray();
        if (active.Length == 0) return null;
        if (active.Length == 1) return active[0];

        return async () =>
        {
            var msgs = new IMsg[active.Length];
            for (var i = 0; i < active.Length; i++)
                msgs[i] = await active[i]();
            return new SequenceMsg(msgs);
        };
    }

    /// <summary>
    /// Fire once after <paramref name="interval"/>. Returns <c>fn(timestamp)</c> as the message.
    /// Pass a <see cref="CancellationToken"/> to allow cancellation on program shutdown.
    /// </summary>
    public static ICmd Tick(TimeSpan interval, Func<DateTimeOffset, IMsg> fn,
        CancellationToken cancellationToken = default) =>
        async () =>
        {
            await Task.Delay(interval, cancellationToken);
            return fn(DateTimeOffset.UtcNow);
        };

    /// <summary>
    /// Invokes <paramref name="fn"/> once <paramref name="interval"/> has passed without
    /// another dispatch under <paramref name="key"/>. Re-dispatching inside the window
    /// supersedes the pending invocation and restarts it; the superseded one produces no
    /// message at all.
    /// <para>
    /// The window belongs to <paramref name="key"/> and is held by the running
    /// <see cref="App"/>, not by the returned cmd, so a cmd built fresh in
    /// <c>Update</c> — the only way the Elm loop builds one — debounces correctly. The
    /// most recent <paramref name="fn"/> under a key is the one that runs, so a closure
    /// that varies per item is safe.
    /// </para>
    /// <para>
    /// Keys are namespaced by the application, as subscription keys are. A window still
    /// open when the program exits is cancelled rather than fired.
    /// </para>
    /// </summary>
    /// <param name="key">Identifies the window. Dispatches sharing it supersede one another.</param>
    /// <param name="interval">Quiet period that must elapse before <paramref name="fn"/> runs.</param>
    /// <param name="fn">Builds the message to dispatch, given the time the window elapsed.</param>
    public static ICmd Debounce(string key, TimeSpan interval, Func<DateTimeOffset, IMsg> fn) =>
        () => Task.FromResult<IMsg>(new RateLimitDispatchMsg(key, interval, RateLimitMode.Debounce, fn));

    /// <summary>
    /// Invokes <paramref name="fn"/> at most once per <paramref name="interval"/> under
    /// <paramref name="key"/>, on the leading edge. Dispatches inside the window are
    /// dropped rather than delayed, and produce no message.
    /// <para>
    /// As with <see cref="Debounce"/>, the window is held by the running
    /// <see cref="App"/> against <paramref name="key"/>, so a cmd built fresh in
    /// <c>Update</c> throttles correctly. Keys persist for the life of the program —
    /// throttle against a fixed key, not a per-item identifier.
    /// </para>
    /// </summary>
    /// <param name="key">Identifies the window. Dispatches sharing it share one rate limit.</param>
    /// <param name="interval">Minimum time between runs of <paramref name="fn"/>.</param>
    /// <param name="fn">Builds the message to dispatch, given the time of the leading edge.</param>
    public static ICmd Throttle(string key, TimeSpan interval, Func<DateTimeOffset, IMsg> fn) =>
        () => Task.FromResult<IMsg>(new RateLimitDispatchMsg(key, interval, RateLimitMode.Throttle, fn));
}