using System.Diagnostics;

namespace ConsoleForge.Terminal;

/// <summary>What the terminal answered to the Kitty graphics probe.</summary>
internal enum KittyProbeResult
{
    /// <summary>No answer: the terminal could not be asked, or did not reply in time.</summary>
    Unknown,
    /// <summary>The terminal answered the graphics query.</summary>
    Supported,
    /// <summary>The terminal answered the attributes request and not the graphics query.</summary>
    Unsupported,
}

/// <summary>What the terminal answered to the probe's queries.</summary>
/// <param name="Kitty">The Kitty graphics verdict.</param>
/// <param name="DarkBackground">Whether the background colour it reported is dark; null when it reported none.</param>
internal readonly record struct TerminalProbeResult(KittyProbeResult Kitty, bool? DarkBackground);

/// <summary>
/// Asks the terminal what it supports, by writing queries and reading the replies from
/// stdin in a short raw-mode session. Used by <see cref="TerminalCapabilities.Detect(TimeSpan)"/>.
/// </summary>
internal static class TerminalProbe
{
    // Primary device attributes. Every VT-compatible terminal answers it, and answers in
    // order, so it marks the point by which any reply to the queries before it has arrived.
    internal const string DeviceAttributesQuery = "\x1b[c";

    /// <summary>The queries one probe writes, ahead of the device attributes request that bounds them.</summary>
    internal static string BuildQueries() => KittyProtocol.BuildDetectProbe() + TerminalBackground.Query;

    /// <summary>Ask whether the terminal implements the Kitty graphics protocol.</summary>
    internal static KittyProbeResult QueryKittyGraphics(TimeSpan timeout) => Query(timeout).Kitty;

    /// <summary>
    /// Ask the process console for its Kitty graphics support and its background colour in
    /// one round trip.
    /// </summary>
    internal static TerminalProbeResult Query(TimeSpan timeout)
    {
        var none = new TerminalProbeResult(KittyProbeResult.Unknown, null);
#if WINDOWS
        return none;
#else
        if (OperatingSystem.IsWindows()) return none;
        if (Console.IsInputRedirected || Console.IsOutputRedirected) return none;
        if (StdinReader.Open() is not { } reader) return none;

        if (Termios.GetAttr() is not { } saved) return none;

        // Already raw: something — an AnsiTerminal, most likely, inside App.Run — owns the
        // terminal and is reading stdin. Asking now would race it for the answer and steal
        // the user's keys, so do not ask.
        if (Termios.IsRaw(saved)) return none;

        // Raw mode: the replies must neither echo on screen nor wait for a newline.
        if (!Termios.MakeRaw(saved)) return none;

        try
        {
            Console.Out.Write(BuildQueries() + DeviceAttributesQuery);
            Console.Out.Flush();
            return AwaitReplies(reader, timeout);
        }
        finally
        {
            Termios.Restore(saved);
        }
#endif
    }

    /// <summary>
    /// Read until the device attributes reply, the end of input, or
    /// <paramref name="timeout"/>, and report whether a graphics reply came first.
    /// Anything else that arrives meanwhile — keys typed during startup — is discarded.
    /// </summary>
    /// <param name="reader">Where the replies arrive.</param>
    /// <param name="timeout">Longest wait for the device attributes reply.</param>
    /// <param name="elapsed">
    /// Time since the probe was sent. Null uses a stopwatch; tests pass a clock that has
    /// already run out, to take the timeout path without waiting.
    /// </param>
    internal static KittyProbeResult AwaitKittyReply(StdinReader reader, TimeSpan timeout, Func<TimeSpan>? elapsed = null) =>
        AwaitReplies(reader, timeout, elapsed).Kitty;

    /// <summary>
    /// <see cref="AwaitKittyReply"/> for every query the probe sends: also reports the
    /// background colour if its reply came before the device attributes reply.
    /// </summary>
    internal static TerminalProbeResult AwaitReplies(StdinReader reader, TimeSpan timeout, Func<TimeSpan>? elapsed = null)
    {
        var decoder = new InputDecoder();
        var events  = new List<InputEvent>();
        var chars   = new char[StdinReader.MinBufferSize];
        if (elapsed is null)
        {
            var clock = Stopwatch.StartNew();
            elapsed = () => clock.Elapsed;
        }
        bool graphics = false;
        bool? dark = null;

        while (true)
        {
            int remaining = (int)Math.Ceiling((timeout - elapsed()).TotalMilliseconds);

            // Read once more when the time is up: an answer already waiting is still an
            // answer, and a read that finds nothing returns at once. On a host stream the
            // read stays pending in the terminal's reader, so a late answer reaches the
            // input loop as a reply instead of being lost or read as keys.
            int n = reader.Read(chars, Math.Max(0, remaining));
            if (n == StdinReader.Closed) break;
            if (n > 0) decoder.Feed(chars.AsSpan(0, n), events);

            foreach (var ev in events)
            {
                if (ev is KittyGraphicsReplyEvent { ImageId: KittyProtocol.ProbeImageId })
                    graphics = true;
                else if (ev is BackgroundColorEvent background)
                    dark = background.IsDark;
                else if (ev is DeviceAttributesEvent)
                    return new(graphics ? KittyProbeResult.Supported : KittyProbeResult.Unsupported, dark);
            }
            events.Clear();

            if (remaining <= 0) break;
        }

        return new(graphics ? KittyProbeResult.Supported : KittyProbeResult.Unknown, dark);
    }
}
