using ConsoleForge.Layout;

namespace ConsoleForge.Terminal;

/// <summary>
/// Where an <see cref="AnsiTerminal"/> created with
/// <see cref="AnsiTerminal(AnsiTerminalOptions)"/> sends output, reads input and gets its
/// size from, in place of the process console: an SSH channel, a pseudo-terminal, a test
/// harness.
/// </summary>
/// <remarks>
/// <para>
/// The terminal still does its own encoding: it writes UTF-8 to <see cref="Output"/> and
/// decodes <see cref="Input"/> as UTF-8 with the same decoder the console uses, so keys,
/// mouse reports, bracketed paste and terminal replies all arrive as they do from a real
/// terminal.
/// </para>
/// <para>
/// The terminal does not dispose either stream; the host owns them. See
/// <see cref="AnsiTerminal.Dispose"/> for what happens to a read still waiting on
/// <see cref="Input"/>.
/// </para>
/// </remarks>
public sealed class AnsiTerminalOptions
{
    /// <summary>
    /// Receives everything the terminal draws: UTF-8 text and escape sequences, written
    /// when the terminal flushes. A write that throws <see cref="IOException"/>,
    /// <see cref="ObjectDisposedException"/> or <see cref="NotSupportedException"/> means the client has gone: the terminal ends
    /// input, as end of stream on <see cref="Input"/> does, and drops every later write.
    /// </summary>
    public required Stream Output { get; init; }

    /// <summary>
    /// What the user's terminal sends: key presses, mouse reports, pastes and replies to
    /// queries, as UTF-8 bytes. Read on a background thread from
    /// <see cref="AnsiTerminal.EnterRawMode"/> until <see cref="AnsiTerminal.ExitRawMode"/>
    /// or <see cref="AnsiTerminal.Dispose"/>. A read returning 0 (end of stream), or
    /// throwing, ends input: <see cref="AnsiTerminal.Input"/> completes, and an app running
    /// on the terminal gets <see cref="Core.InputClosedMsg"/> and ends.
    /// </summary>
    public required Stream Input { get; init; }

    /// <summary>
    /// The current size in columns and rows, read whenever the framework asks for
    /// <see cref="AnsiTerminal.Width"/> or <see cref="AnsiTerminal.Height"/>. When it
    /// changes, call <see cref="AnsiTerminal.NotifyResize"/> so the app redraws.
    /// </summary>
    public required Func<Size> GetSize { get; init; }

    /// <summary>
    /// Whether <see cref="AnsiTerminal.EnterRawMode"/> should switch the process console
    /// into raw mode (termios on stdin, or the Windows console modes and code page), and
    /// restore it on exit. False by default: a host serving an SSH channel or a
    /// pseudo-terminal has already set raw mode on its side, and the process console, if
    /// there is one, is not the terminal being drawn on. Set it only when
    /// <see cref="Output"/> and <see cref="Input"/> are the process console.
    /// </summary>
    public bool OwnsRawMode { get; init; }

    /// <summary>
    /// The colours the remote terminal can show, usually from the <c>TERM</c> and
    /// <c>COLORTERM</c> it reported, through
    /// <see cref="Styling.ColorProfiles.FromEnvironment"/>. Null means
    /// <see cref="Styling.ColorProfile.Ansi"/>: this process's own environment describes
    /// the server, not the client, so it is never consulted, and 16 colours is what almost
    /// every terminal shows.
    /// </summary>
    public Styling.ColorProfile? ColorProfile { get; init; }

    /// <summary>
    /// Whether the remote terminal's background is dark, if the host knows: from
    /// <see cref="TerminalCapabilities.Detect(AnsiTerminal, TerminalCapabilities?)"/>
    /// (<see cref="TerminalCapabilities.HasDarkBackground"/>), or from what the client reported.
    /// Null, the default, is unknown, which <see cref="Styling.Color.Adaptive"/> draws as dark.
    /// This process's own environment is never consulted: it describes the server.
    /// </summary>
    public bool? HasDarkBackground { get; init; }

    /// <summary>
    /// How often to ask the remote terminal its size (<c>CSI 18 t</c>), for a transport that
    /// cannot report a resize itself — a raw socket relayed by <c>socat</c>, say. Null, the
    /// default, never asks: a host that hears of resizes (an SSH window-change request)
    /// calls <see cref="AnsiTerminal.NotifyResize"/> instead.
    /// </summary>
    /// <remarks>
    /// <para>
    /// While in raw mode the terminal asks once at once and then every interval, and also
    /// sets mode 2048, under which a terminal that supports it reports every resize without
    /// being asked. Once the terminal has answered, <see cref="AnsiTerminal.Width"/> and
    /// <see cref="AnsiTerminal.Height"/> are its answer rather than <see cref="GetSize"/>, and
    /// an answer that differs from the size being drawn at raises a resize, as
    /// <see cref="AnsiTerminal.NotifyResize"/> would. The replies never reach the model.
    /// </para>
    /// <para>
    /// A terminal that does not answer (some disable window reports) keeps the size
    /// <see cref="GetSize"/> gives. Each query is six bytes and each answer about a dozen;
    /// half a second is a reasonable interval.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">Not positive, when the terminal is created.</exception>
    public TimeSpan? SizeQueryInterval { get; init; }

    /// <summary>
    /// The clock behind <see cref="SizeQueryInterval"/>. Defaults to
    /// <see cref="System.TimeProvider.System"/>; tests pass a fake.
    /// </summary>
    public TimeProvider? TimeProvider { get; init; }
}
