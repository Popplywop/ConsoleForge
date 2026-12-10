namespace ConsoleForge.Core;

/// <summary>
/// Where an app draws: the whole terminal on the alternate screen
/// (<see cref="FullScreen"/>), or a few rows under the shell prompt (<see cref="Inline"/>).
/// Passed to <see cref="App.Run"/>.
/// </summary>
/// <remarks>
/// <para>
/// An inline viewport starts on the line the cursor is on and pushes the screen up if
/// there are not enough rows below it. Its rows stay part of the terminal's normal output,
/// so the last frame is left in scrollback when the app ends, unless
/// <see cref="ClearOnExit"/> is set.
/// </para>
/// <para>
/// Inline, the model's <see cref="WindowResizeMsg"/> carries the terminal's width and the
/// viewport's height — for one sized to content, the most it can grow to. Mouse tracking
/// is not available, since mouse reports give screen rows and the viewport does not know
/// which screen row it starts on. For the same reason a Kitty graphics image is not drawn:
/// give <c>ImageWidget</c> capabilities without <see cref="Terminal.TerminalCapabilities.SupportsKittyGraphics"/>
/// (or none) and an RGBA image, and it draws in half-block cells instead.
/// </para>
/// <para>
/// After a window resize the viewport is erased and redrawn. Between frames the cursor
/// waits at its top-left, which stays on the viewport's first line whether the terminal
/// re-wraps the rows it holds or cuts them off. A visible text cursor waits elsewhere: then
/// the frame's top is taken to be as many rows up as the cursor was, so narrowing a
/// terminal that re-wraps rows can leave stale rows above the redrawn frame.
/// </para>
/// </remarks>
public sealed record Viewport
{
    private Viewport(bool isInline, int? height, bool clearOnExit)
    {
        IsInline = isInline;
        Height = height;
        ClearOnExit = clearOnExit;
    }

    /// <summary>The whole terminal, on the alternate screen. The default.</summary>
    public static Viewport FullScreen { get; } = new(false, null, false);

    /// <summary>A viewport under the shell prompt instead of the alternate screen.</summary>
    /// <param name="height">
    /// Rows to draw, capped at the terminal's height. Null sizes the viewport to its
    /// content: each frame is as tall as the root widget measures
    /// (<see cref="Layout.IMeasurable"/>), up to the terminal's height, growing and
    /// shrinking with it. A root that cannot measure itself takes the terminal's height.
    /// </param>
    /// <param name="clearOnExit">
    /// Erase the viewport when the app ends, instead of leaving its last frame in place —
    /// for a picker or prompt that should leave nothing behind.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="height"/> is less than 1.</exception>
    public static Viewport Inline(int? height = null, bool clearOnExit = false)
    {
        if (height is < 1)
            throw new ArgumentOutOfRangeException(nameof(height), height, "An inline viewport needs at least one row.");
        return new(true, height, clearOnExit);
    }

    /// <summary>True for a viewport made by <see cref="Inline"/>.</summary>
    public bool IsInline { get; }

    /// <summary>The inline viewport's rows, or null to size it to content. Null for <see cref="FullScreen"/>.</summary>
    public int? Height { get; }

    /// <summary>Whether an inline viewport is erased when the app ends.</summary>
    public bool ClearOnExit { get; }

    /// <summary>
    /// The rows this viewport may draw on a terminal <paramref name="terminalHeight"/> rows
    /// tall; one sized to content may use fewer.
    /// </summary>
    internal int RowsOn(int terminalHeight) =>
        IsInline && Height is { } rows ? Math.Min(rows, terminalHeight) : terminalHeight;
}
