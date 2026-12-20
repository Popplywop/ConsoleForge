using ConsoleForge.Core;

namespace ConsoleForge.Terminal;

/// <summary>
/// Thin abstraction over a physical terminal.
/// Production implementation: AnsiTerminal (uses System.Console + ANSI codes).
/// Test implementation: VirtualTerminal (in-memory buffer, injectable input).
/// </summary>
public interface ITerminal : IDisposable
{
    // ── Dimensions ───────────────────────────────────────────────────
    /// <summary>Current terminal width in columns.</summary>
    int Width { get; }

    /// <summary>Current terminal height in rows.</summary>
    int Height { get; }

    // ── Output ───────────────────────────────────────────────────────
    /// <summary>
    /// Write a pre-rendered ANSI string to the terminal output buffer.
    /// Does not flush to the physical terminal until Flush() is called.
    /// </summary>
    void Write(string ansiText);

    /// <summary>Clear the internal output buffer (not the physical terminal).</summary>
    void Clear();

    /// <summary>
    /// Flush the buffered output to the physical terminal.
    /// Called by the renderer at most once per frame (≤60 fps).
    /// </summary>
    void Flush();

    // ── Cursor ───────────────────────────────────────────────────────
    /// <summary>Show or hide the terminal hardware cursor.</summary>
    void SetCursorVisible(bool visible);
    /// <summary>Move the terminal cursor to the given zero-based column and row.</summary>
    void SetCursorPosition(int col, int row);

    /// <summary>
    /// Set the cursor's shape (DECSCUSR). <paramref name="blink"/> is ignored with
    /// <see cref="Layout.CursorShape.Default"/>, which returns the cursor to the terminal's
    /// own setting. The renderer calls it only when the shape it last sent changes, inside
    /// the frame's synchronized update, and with <see cref="Layout.CursorShape.Default"/>
    /// whenever the app gives the terminal back. The default does nothing, for terminals
    /// with no cursor shape to set.
    /// </summary>
    void SetCursorShape(Layout.CursorShape shape, bool blink) { }

    // ── Title ────────────────────────────────────────────────────────
    /// <summary>Set the terminal window title. No-op if not supported.</summary>
    void SetTitle(string title);

    // ── Screen mode ──────────────────────────────────────────────────
    /// <summary>Enter alternate screen buffer (saves scroll-back).</summary>
    void EnterAlternateScreen();

    /// <summary>Exit alternate screen buffer and restore previous content.</summary>
    void ExitAlternateScreen();

    // ── Input mode ───────────────────────────────────────────────────
    /// <summary>
    /// Enter raw / no-echo mode. Keyboard events are delivered via Input
    /// without waiting for newline. Ctrl+C is delivered as KeyMsg, not SIGINT.
    /// </summary>
    void EnterRawMode();

    /// <summary>Restore cooked (normal) input mode.</summary>
    void ExitRawMode();

    // ── Mouse ──────────────────────────────────────────────
    /// <summary>
    /// Enable terminal mouse tracking. Events arrive via <see cref="Input"/> as
    /// <see cref="MouseInputEvent"/>. No-op if already enabled or not supported.
    /// </summary>
    void EnableMouse(MouseMode mode = MouseMode.ButtonEvents);

    /// <summary>Disable mouse tracking. No-op if not enabled.</summary>
    void DisableMouse();

    // ── Paste ──────────────────────────────────────────────
    /// <summary>
    /// Enable bracketed paste: pasted text arrives as one <see cref="PasteInputEvent"/>
    /// instead of a key event per character, so a pasted newline cannot press Enter.
    /// The default does nothing, for terminals that cannot distinguish a paste.
    /// </summary>
    void EnableBracketedPaste() { }

    /// <summary>Disable bracketed paste. The default does nothing.</summary>
    void DisableBracketedPaste() { }

    // ── Focus ──────────────────────────────────────────────
    /// <summary>
    /// Ask the terminal to report when its window gains or loses focus (mode 1004), as a
    /// <see cref="FocusInputEvent"/>. The default does nothing, for terminals that cannot.
    /// </summary>
    void EnableFocusReporting() { }

    /// <summary>Stop focus reports. The default does nothing.</summary>
    void DisableFocusReporting() { }

    /// <summary>
    /// The colours this terminal can show, when it knows better than the process
    /// environment. Null, the default, leaves <see cref="Core.App"/> to detect the profile
    /// from this process's own <c>COLORTERM</c> and <c>TERM</c>, which is right only when
    /// the terminal is the one the process was started in. A terminal on a remote
    /// client's streams states it, because those variables describe the server.
    /// </summary>
    Styling.ColorProfile? ColorProfile => null;

    /// <summary>
    /// Whether the terminal's background is dark, when the terminal states it; null, the
    /// default, lets <see cref="Core.App"/> find out (on the process console it asks the
    /// terminal) or, failing that, treat it as dark. See <see cref="Styling.Color.Adaptive"/>.
    /// </summary>
    bool? HasDarkBackground => null;

    // ── Synchronized output ─────────────────────────────────────────
    /// <summary>
    /// Mark the start of a frame: the terminal holds what follows off the screen until
    /// <see cref="EndSynchronizedUpdate"/>, so a frame that reaches it in several writes
    /// (over SSH, under tmux) is never shown half drawn. Called by the renderer before the
    /// first write of every frame, always paired with <see cref="EndSynchronizedUpdate"/>.
    /// The default does nothing, for terminals that cannot hold output.
    /// </summary>
    void BeginSynchronizedUpdate() { }

    /// <summary>
    /// Mark the end of a frame begun with <see cref="BeginSynchronizedUpdate"/>, before
    /// <see cref="Flush"/>; the terminal then shows the whole frame at once. The renderer
    /// calls it even when writing the frame throws. The default does nothing.
    /// </summary>
    void EndSynchronizedUpdate() { }

    // ── Clipboard ───────────────────────────────────────────────────
    /// <summary>
    /// Ask the terminal to put <paramref name="text"/> on the system clipboard (OSC 52).
    /// Called by the event loop for <see cref="Core.Cmd.SetClipboard"/>, never during a
    /// frame. Best effort: the terminal does not say whether it obeyed. The default does
    /// nothing, for terminals that cannot.
    /// </summary>
    /// <param name="text">The text for the clipboard; may be empty.</param>
    void SetClipboard(string text) { }

    /// <summary>
    /// Ask the terminal to report the system clipboard (OSC 52 with <c>?</c> as the data).
    /// A terminal that answers does so on <see cref="Input"/> as a
    /// <see cref="ClipboardInputEvent"/>. Called by the event loop for
    /// <see cref="Core.Cmd.RequestClipboard"/>, never during a frame. Most terminals
    /// refuse or ignore it, and nothing says so. The default does nothing, for terminals
    /// that cannot.
    /// </summary>
    void RequestClipboard() { }

    // ── Input stream ─────────────────────────────────────────────────
    /// <summary>
    /// Observable stream of input events (keypresses, resize events).
    /// The runtime subscribes to this; application code does not.
    /// </summary>
    IObservable<InputEvent> Input { get; }

    // ── Resize events ────────────────────────────────────────────────
    /// <summary>
    /// Raised when the terminal is resized. On Unix, triggered by SIGWINCH.
    /// The runtime re-queries Width/Height and sends WindowResizeMsg.
    /// </summary>
    event EventHandler<TerminalResizedEventArgs> Resized;
}

// ── Supporting types ─────────────────────────────────────────────────────────

/// <summary>Base discriminated union for all terminal input events.</summary>
public abstract record InputEvent;
/// <summary>Input event wrapping a keyboard keypress.</summary>
public sealed record KeyInputEvent(KeyMsg Key) : InputEvent;
/// <summary>Input event raised when the terminal is resized.</summary>
public sealed record ResizeInputEvent(int Width, int Height) : InputEvent;
/// <summary>Input event raised by a mouse action.</summary>
public sealed record MouseInputEvent(MouseMsg Mouse) : InputEvent;
/// <summary>
/// Input event carrying text pasted while bracketed paste was enabled
/// (see <see cref="ITerminal.EnableBracketedPaste"/>). Line breaks are normalised to <c>\n</c>.
/// </summary>
public sealed record PasteInputEvent(string Text) : InputEvent;
/// <summary>
/// Input event raised when the terminal window gains or loses focus while focus reporting
/// was enabled (see <see cref="ITerminal.EnableFocusReporting"/>).
/// </summary>
public sealed record FocusInputEvent(TerminalFocusChangedMsg Focus) : InputEvent;
/// <summary>
/// Input event carrying a terminal's reply to <see cref="ITerminal.RequestClipboard"/>.
/// It reaches the model only if the app has a request outstanding.
/// </summary>
public sealed record ClipboardInputEvent(ClipboardMsg Clipboard) : InputEvent;

/// <summary>
/// Mouse tracking mode passed to <see cref="ITerminal.EnableMouse"/>.
/// </summary>
public enum MouseMode
{
    /// <summary>Report button press and release events only.</summary>
    ButtonEvents,
    /// <summary>Report button events AND all mouse movement.</summary>
    AllMotion,
}

/// <summary>
/// Event arguments carrying the new terminal dimensions after a resize.
/// </summary>
public sealed class TerminalResizedEventArgs(int width, int height) : EventArgs
{
    /// <summary>New terminal width in columns.</summary>
    public int Width { get; } = width;
    /// <summary>New terminal height in rows.</summary>
    public int Height { get; } = height;
}