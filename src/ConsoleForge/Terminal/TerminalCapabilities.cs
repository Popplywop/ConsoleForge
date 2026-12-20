using System.Diagnostics;

namespace ConsoleForge.Terminal;

/// <summary>
/// Detected capabilities of the host terminal. Injected into widgets that need to
/// adapt their rendering strategy at runtime (e.g. <c>ImageWidget</c> choosing between
/// Kitty graphics and half-block Unicode fallback).
/// <para>
/// Obtain an instance via <see cref="Detect()"/> at application startup (before entering
/// raw mode and the alternate screen) — or, for a terminal on host streams such as an SSH
/// channel, via <see cref="Detect(AnsiTerminal, TerminalCapabilities?)"/> — or construct a known configuration with
/// <see cref="None"/> / <see cref="WithKitty"/> for tests or explicit overrides.
/// </para>
/// </summary>
public sealed class TerminalCapabilities
{
    /// <summary>
    /// True when the terminal supports the Kitty graphics protocol
    /// (<c>ESC _ G … ESC \</c> APC sequences for pixel image rendering).
    /// </summary>
    public bool SupportsKittyGraphics { get; init; }

    /// <summary>
    /// True when running inside a tmux session, which means Kitty graphics sequences must
    /// be wrapped in DCS passthrough blocks and stationary placements renewed each frame
    /// against tmux's re-render cursor drift.
    /// <para>
    /// <see cref="Detect()"/> sets this from <c>TMUX</c> and <c>TERM</c>. Set it explicitly
    /// to state the mode rather than inherit it from the ambient environment — which is
    /// what tests should do, so a suite does not pass or fail according to whether the
    /// developer happens to be running inside tmux.
    /// </para>
    /// </summary>
    public bool InsideTmux { get; init; }

    /// <summary>
    /// When running inside tmux, the number of terminal rows above the active pane
    /// (i.e. the height of status bars positioned at the top of the window).
    /// 0 when not in tmux or when the status bar is at the bottom.
    /// <para>
    /// Used to convert pane-relative row coordinates to absolute terminal coordinates
    /// when embedding cursor-positioning escapes inside DCS passthrough blocks for
    /// Kitty graphics placement.
    /// </para>
    /// </summary>
    public int TmuxPaneRowOffset { get; init; }

    /// <summary>
    /// When running inside tmux, the number of terminal columns to the left of the
    /// active pane (non-zero when panes are arranged side-by-side).
    /// 0 when not in tmux or pane starts at the left edge.
    /// </summary>
    public int TmuxPaneColOffset { get; init; }

    /// <summary>
    /// Whether the terminal's background is dark: true for dark, false for light, null when
    /// it could not be learned. <see cref="Detect()"/> asks the terminal (OSC 11) and falls
    /// back to <c>COLORFGBG</c>; <see cref="None"/>, <see cref="WithKitty"/> and
    /// <see cref="FromEnvironment"/> without that variable leave it null.
    /// <para>
    /// Pass it to <see cref="Core.App.Run"/> as <c>hasDarkBackground</c> to choose what
    /// <see cref="Styling.Color.Adaptive"/> colours draw as. Null is treated as dark, the
    /// common case, so an unanswered query never makes text unreadable on a dark terminal.
    /// </para>
    /// </summary>
    public bool? HasDarkBackground { get; init; }

    // ── Well-known instances ──────────────────────────────────────────────────

    /// <summary>No optional capabilities — all flags false. Suitable as a safe default.</summary>
    public static readonly TerminalCapabilities None = new();

    /// <summary>Kitty graphics supported, no tmux offsets. Useful for tests and explicit overrides.</summary>
    public static readonly TerminalCapabilities WithKitty = new() { SupportsKittyGraphics = true };

    // ── Detection ─────────────────────────────────────────────────────────────

    /// <summary>
    /// How long <see cref="Detect()"/> waits for the terminal to answer its probe. Only a
    /// terminal that answers nothing at all costs this much: every other one answers the
    /// device attributes request that bounds the probe, usually within a millisecond or two
    /// locally and one round trip over SSH. Generous on purpose: an answer that arrives
    /// after the wait is over lands in a terminal back in normal mode, which echoes it
    /// onto the screen.
    /// </summary>
    public static readonly TimeSpan DefaultProbeTimeout = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Return a <see cref="TerminalCapabilities"/> instance reflecting what the current
    /// terminal supports, asking the terminal itself where it can.
    /// <para>
    /// <b>Kitty graphics</b> are detected by asking: a graphics query
    /// (<see cref="KittyProtocol.BuildDetectProbe"/>) followed by a device attributes request,
    /// both of which a supporting terminal answers in order. That finds support in terminals
    /// no environment variable identifies, and correctly finds none when a variable such as
    /// <c>KITTY_WINDOW_ID</c> was inherited by a session that is now somewhere else — over
    /// SSH, say. When the terminal cannot be asked (input or output redirected, Windows) or
    /// does not answer within <see cref="DefaultProbeTimeout"/>, and always inside tmux,
    /// which does not answer for the terminal outside it, the result falls back to
    /// <see cref="FromEnvironment"/>.
    /// </para>
    /// <para>
    /// <b>The background colour</b> is asked for in the same round trip (OSC 11,
    /// <see cref="HasDarkBackground"/>); a terminal that does not answer it leaves the
    /// <c>COLORFGBG</c> guess, or null.
    /// </para>
    /// <para>
    /// <b>tmux pane offsets:</b> When inside tmux the method runs <c>tmux display</c>
    /// once to determine the pane's absolute position in the terminal window, including
    /// status-bar height. These offsets correct Kitty image placement when the status
    /// bar is positioned above the pane.
    /// </para>
    /// <para>
    /// Call once at startup, before <see cref="Core.App.Run"/> — before
    /// <see cref="ITerminal.EnterRawMode"/> and <see cref="ITerminal.EnterAlternateScreen"/>.
    /// The probe reads the terminal's answer from stdin, so it must not run while
    /// something else is reading it: when the terminal is already in raw mode — an app is
    /// running — it does not ask, and returns <see cref="FromEnvironment"/>.
    /// </para>
    /// </summary>
    public static TerminalCapabilities Detect() => Detect(DefaultProbeTimeout);

    /// <summary>
    /// <see cref="Detect()"/> with an explicit wait for the terminal's answer.
    /// <see cref="TimeSpan.Zero"/> skips asking, which is the same as <see cref="FromEnvironment"/>.
    /// </summary>
    /// <param name="probeTimeout">Longest wait for the terminal to answer.</param>
    public static TerminalCapabilities Detect(TimeSpan probeTimeout)
    {
        var env = FromEnvironment();

        // Inside tmux the probe would reach tmux, not the terminal displaying it.
        if (probeTimeout <= TimeSpan.Zero || env.InsideTmux || OperatingSystem.IsWindows())
            return env;

        var probe = TerminalProbe.Query(probeTimeout);
        return new TerminalCapabilities
        {
            SupportsKittyGraphics = ResolveKittyGraphics(env.SupportsKittyGraphics, probe.Kitty),
            InsideTmux            = env.InsideTmux,
            TmuxPaneRowOffset     = env.TmuxPaneRowOffset,
            TmuxPaneColOffset     = env.TmuxPaneColOffset,
            HasDarkBackground     = probe.DarkBackground ?? env.HasDarkBackground,
        };
    }

    /// <summary>
    /// Whether the process console's background is dark, asking the terminal (OSC 11) and
    /// falling back to <c>COLORFGBG</c>; null when neither knows. Used by
    /// <see cref="Core.App"/> when neither the caller nor the terminal states it. Never asks
    /// inside tmux (it would answer for itself) or when the terminal is already in raw mode.
    /// </summary>
    internal static bool? DetectBackground(TimeSpan probeTimeout)
    {
        bool? fromEnvironment = TerminalBackground.FromColorFgBg(Environment.GetEnvironmentVariable("COLORFGBG"));
        var term = Environment.GetEnvironmentVariable("TERM") ?? "";
        if (probeTimeout <= TimeSpan.Zero || OperatingSystem.IsWindows()
            || Environment.GetEnvironmentVariable("TMUX") is not null
            || term.StartsWith("tmux", StringComparison.Ordinal))
            return fromEnvironment;
        return TerminalProbe.Query(probeTimeout).DarkBackground ?? fromEnvironment;
    }

    /// <summary>
    /// Return the capabilities of the terminal behind <paramref name="terminal"/>, asking it
    /// where it can — the way to detect a terminal served over an SSH channel, a socket or
    /// a pseudo-terminal, which <see cref="Detect()"/> cannot see.
    /// <para>
    /// For a terminal built on host streams (<see cref="AnsiTerminal(AnsiTerminalOptions)"/>)
    /// the Kitty graphics query and the device attributes request that bounds it are written
    /// to <see cref="AnsiTerminalOptions.Output"/> and the answers read from
    /// <see cref="AnsiTerminalOptions.Input"/>. This process's environment is never
    /// consulted: it describes the local console, not the remote one. What the probe cannot
    /// learn — tmux and its pane offsets, and Kitty support when the peer does not answer —
    /// comes from <paramref name="fallback"/>, which the host fills from what it knows (an
    /// SSH session's <c>TERM</c>, say). Inside tmux, as <paramref name="fallback"/> states
    /// it, nothing is asked, since tmux would answer instead of the terminal.
    /// </para>
    /// <para>
    /// For a terminal on the process console (<see cref="AnsiTerminal()"/>) this is
    /// <see cref="Detect()"/>, and <paramref name="fallback"/> is not used.
    /// </para>
    /// <para>
    /// Call it after creating the terminal and before <see cref="Core.App.Run"/>. The
    /// answers must not be echoed or held for a newline, so the peer's terminal has to be in
    /// raw mode already — an SSH client that requested a pseudo-terminal puts it there. An
    /// answer arriving after the wait has ended is not lost and is not read as keys: the
    /// terminal's input loop decodes it as a reply and drops it.
    /// </para>
    /// </summary>
    /// <param name="terminal">The terminal to ask.</param>
    /// <param name="fallback">
    /// What to assume where the terminal does not say. Null is <see cref="None"/>.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="terminal"/> is null.</exception>
    /// <exception cref="InvalidOperationException">
    /// The terminal is in raw mode: its input loop is reading, and a probe beside it would
    /// race the loop for the answer.
    /// </exception>
    /// <exception cref="ObjectDisposedException"><paramref name="terminal"/> is disposed.</exception>
    public static TerminalCapabilities Detect(AnsiTerminal terminal, TerminalCapabilities? fallback = null) =>
        Detect(terminal, fallback, DefaultProbeTimeout);

    /// <summary>
    /// <see cref="Detect(AnsiTerminal, TerminalCapabilities?)"/> with an explicit wait for
    /// the terminal's answer. <see cref="TimeSpan.Zero"/> skips asking and returns
    /// <paramref name="fallback"/> (or, on the console, <see cref="FromEnvironment"/>).
    /// </summary>
    /// <param name="terminal">The terminal to ask.</param>
    /// <param name="fallback">What to assume where the terminal does not say. Null is <see cref="None"/>.</param>
    /// <param name="probeTimeout">Longest wait for the terminal to answer.</param>
    /// <exception cref="ArgumentNullException"><paramref name="terminal"/> is null.</exception>
    /// <exception cref="InvalidOperationException">The terminal is in raw mode.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="terminal"/> is disposed.</exception>
    public static TerminalCapabilities Detect(AnsiTerminal terminal, TerminalCapabilities? fallback, TimeSpan probeTimeout) =>
        Detect(terminal, fallback, probeTimeout, elapsed: null);

    /// <summary>The public overload with the probe's clock injectable, for tests.</summary>
    internal static TerminalCapabilities Detect(
        AnsiTerminal terminal, TerminalCapabilities? fallback, TimeSpan probeTimeout, Func<TimeSpan>? elapsed)
    {
        ArgumentNullException.ThrowIfNull(terminal);
        terminal.ThrowIfCannotProbe();

        if (!terminal.UsesHostStreams) return Detect(probeTimeout);

        var baseline = fallback ?? None;
        if (probeTimeout <= TimeSpan.Zero || baseline.InsideTmux) return baseline;

        var probe = terminal.Probe(probeTimeout, elapsed);
        return new TerminalCapabilities
        {
            SupportsKittyGraphics = ResolveKittyGraphics(baseline.SupportsKittyGraphics, probe.Kitty),
            InsideTmux            = baseline.InsideTmux,
            TmuxPaneRowOffset     = baseline.TmuxPaneRowOffset,
            TmuxPaneColOffset     = baseline.TmuxPaneColOffset,
            HasDarkBackground     = probe.DarkBackground ?? baseline.HasDarkBackground,
        };
    }

    /// <summary>
    /// Combine what the environment suggests with what the terminal answered: an answer
    /// either way wins, and no answer leaves the environment's guess standing.
    /// </summary>
    internal static bool ResolveKittyGraphics(bool fromEnvironment, KittyProbeResult probe) => probe switch
    {
        KittyProbeResult.Supported   => true,
        KittyProbeResult.Unsupported => false,
        _                            => fromEnvironment,
    };

    /// <summary>
    /// Capabilities from environment variables alone, without writing to or reading from
    /// the terminal. This is what <see cref="Detect()"/> returned before it learned to ask.
    /// <para>
    /// <b>Kitty detection</b> checks a prioritised set of well-known environment
    /// variables. Variables that propagate through tmux sessions are tried first
    /// (e.g. <c>WEZTERM_PANE</c> is set by WezTerm and survives inside tmux).
    /// </para>
    /// <list type="bullet">
    ///   <item>Kitty: <c>TERM=xterm-kitty</c> or <c>KITTY_WINDOW_ID</c></item>
    ///   <item>WezTerm: <c>WEZTERM_PANE</c>, <c>WEZTERM_UNIX_SOCKET</c>, or <c>TERM_PROGRAM=WezTerm</c></item>
    ///   <item>Ghostty: <c>TERM=xterm-ghostty</c> or <c>GHOSTTY_RESOURCES_DIR</c></item>
    ///   <item>foot: <c>TERM=foot</c> or <c>TERM=foot-extra</c></item>
    /// </list>
    /// <para>
    /// Inside tmux this also runs <c>tmux display</c> once for the pane offsets, as
    /// <see cref="Detect()"/> describes.
    /// </para>
    /// </summary>
    public static TerminalCapabilities FromEnvironment()
    {
        var term        = Environment.GetEnvironmentVariable("TERM")        ?? "";
        var termProgram = Environment.GetEnvironmentVariable("TERM_PROGRAM") ?? "";

        bool kitty =
            term == "xterm-kitty"
            || Environment.GetEnvironmentVariable("KITTY_WINDOW_ID")     is not null
            || Environment.GetEnvironmentVariable("WEZTERM_PANE")         is not null
            || Environment.GetEnvironmentVariable("WEZTERM_UNIX_SOCKET")  is not null
            || string.Equals(termProgram, "WezTerm", StringComparison.OrdinalIgnoreCase)
            || term == "xterm-ghostty"
            || Environment.GetEnvironmentVariable("GHOSTTY_RESOURCES_DIR") is not null
            || term == "foot"
            || term == "foot-extra";

        bool insideTmux = Environment.GetEnvironmentVariable("TMUX") is not null
                       || term.StartsWith("tmux", StringComparison.Ordinal);

        int rowOffset = 0;
        int colOffset = 0;
        if (insideTmux)
            (rowOffset, colOffset) = QueryTmuxPaneAbsoluteOffset();

        return new TerminalCapabilities
        {
            SupportsKittyGraphics = kitty,
            InsideTmux            = insideTmux,
            TmuxPaneRowOffset     = rowOffset,
            TmuxPaneColOffset     = colOffset,
            HasDarkBackground     = TerminalBackground.FromColorFgBg(Environment.GetEnvironmentVariable("COLORFGBG")),
        };
    }

    /// <summary>
    /// Query tmux for the pane's absolute position in the outer terminal window.
    /// <para>
    /// tmux's <c>#{pane_top}</c> and <c>#{pane_left}</c> are relative to the window
    /// content area and do not include status bar rows. We add the status bar height
    /// (when positioned at the top) to get the true terminal-absolute row coordinate.
    /// </para>
    /// </summary>
    private static (int rowOffset, int colOffset) QueryTmuxPaneAbsoluteOffset()
    {
        try
        {
            var paneId = Environment.GetEnvironmentVariable("TMUX_PANE") ?? "";

            var psi = new ProcessStartInfo
            {
                FileName               = "tmux",
                RedirectStandardOutput = true,
                UseShellExecute        = false,
                CreateNoWindow         = true,
            };

            // Target the specific pane when TMUX_PANE is available so nested
            // tmux sessions or split-pane scenarios return the right values.
            psi.ArgumentList.Add("display");
            psi.ArgumentList.Add("-p");
            if (!string.IsNullOrEmpty(paneId))
            {
                psi.ArgumentList.Add("-t");
                psi.ArgumentList.Add(paneId);
            }
            // Returns e.g. "0 0 2 top" for pane_top=0, pane_left=0, status=2, status-position=top
            psi.ArgumentList.Add("#{pane_top} #{pane_left} #{status} #{status-position}");

            using var proc = Process.Start(psi);
            if (proc is null) return (0, 0);

            var output = proc.StandardOutput.ReadToEnd().Trim();
            proc.WaitForExit(2000);

            var parts = output.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 4) return (0, 0);

            int paneTop      = int.TryParse(parts[0], out var pt) ? pt : 0;
            int paneLeft     = int.TryParse(parts[1], out var pl) ? pl : 0;
            int statusRows   = int.TryParse(parts[2], out var sr) ? sr : 0;
            bool statusAtTop = parts[3].Equals("top", StringComparison.OrdinalIgnoreCase);

            // Absolute terminal row = pane's window-row + status bar height (if at top).
            // pane_left is already in terminal-absolute column coordinates.
            int rowOffset = paneTop + (statusAtTop ? statusRows : 0);
            int colOffset = paneLeft;

            return (rowOffset, colOffset);
        }
        catch
        {
            // tmux not found, permission error, unexpected output, etc.
            // Safe fallback — images may be slightly mispositioned but won't crash.
            return (0, 0);
        }
    }
}
