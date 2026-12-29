using ConsoleForge.Layout;

namespace ConsoleForge.Core;

/// <summary>Signals the program loop to exit cleanly.</summary>
public sealed record QuitMsg : IMsg;

/// <summary>
/// The terminal has gone: its input reached end of stream, or a write to it failed — an
/// SSH client disconnected, a socket closed. Sent once, by a terminal on host streams
/// (<see cref="Terminal.AnsiTerminal(Terminal.AnsiTerminalOptions)"/>); the console never
/// sends it.
/// </summary>
/// <remarks>
/// <para>
/// The app is ending, whatever <c>Update</c> returns. It stops drawing, since nobody can see
/// a frame, and stops subscriptions, but it still runs the command <c>Update</c> returns
/// for this message, and the commands those messages lead to, so a model can save its
/// state on the way out:
/// </para>
/// <code>
/// case InputClosedMsg:
///     return (this, Cmd.Run(async ct => { await SaveAsync(ct); return new SavedMsg(); }));
/// </code>
/// <para>
/// <c>App.Run</c> returns once no command is left running, or at most
/// <see cref="App.InputClosedGrace"/> after this message, whichever comes first. Returning
/// <see cref="Cmd.Quit"/> ends it at once. A model that ignores the message needs nothing:
/// the app still ends, which is the point — a host serving many connections must not keep
/// one app alive per client that has left.
/// </para>
/// </remarks>
public sealed record InputClosedMsg : IMsg;

/// <summary>A keyboard input event.</summary>
public sealed record KeyMsg(
    ConsoleKey Key,
    char? Character,
    bool Shift = false,
    bool Alt = false,
    bool Ctrl = false) : IMsg;

/// <summary>
/// Text pasted into the terminal, delivered whole. Sent only when the app runs with
/// bracketed paste enabled (<c>App.Run(…, enableBracketedPaste: true)</c>); otherwise a paste
/// arrives as one <see cref="KeyMsg"/> per character, as typing does.
/// </summary>
/// <remarks>
/// Line breaks are normalised to <c>\n</c>. Feed the text to the focused editor's reducer,
/// e.g. <c>TextInputState.Insert(paste.Text)</c> — a single-line input will usually want
/// the line breaks removed first.
/// </remarks>
/// <param name="Text">The pasted text.</param>
public sealed record PasteMsg(string Text) : IMsg;

/// <summary>
/// The terminal window gained or lost focus. Sent only when the app runs with focus
/// reporting enabled (<c>App.Run(…, enableFocusReporting: true)</c>). Not related to
/// <see cref="FocusRequestedMsg"/>, which moves focus between widgets.
/// </summary>
/// <remarks>
/// Off by default. A terminal that does not support focus reporting sends nothing, so an
/// app must assume it is focused until told otherwise. Inside tmux the option
/// <c>set -g focus-events on</c> is needed for the reports to reach the app.
/// </remarks>
/// <param name="Focused">True when the window gained focus, false when it lost it.</param>
public sealed record TerminalFocusChangedMsg(bool Focused) : IMsg;

/// <summary>
/// The terminal's answer to <see cref="Cmd.RequestClipboard"/>: what the system clipboard
/// holds, as text.
/// </summary>
/// <remarks>
/// <para>
/// Most terminals refuse to report the clipboard, or ask the user first, or ignore the
/// request, so an app may never receive this. There is no timeout and no failure message:
/// do not make anything depend on it arriving.
/// </para>
/// <para>
/// Treat the text as untrusted input, like <see cref="PasteMsg"/>: whoever controls the
/// clipboard controls it, and it can hold control characters and line breaks, which are
/// not normalised. It is UTF-8 decoded; bytes that are not valid UTF-8 become U+FFFD.
/// </para>
/// </remarks>
/// <param name="Text">The clipboard's text; empty when the clipboard is.</param>
public sealed record ClipboardMsg(string Text) : IMsg;

/// <summary>
/// The region a focusable widget occupies, reported after the frame that first placed it
/// there — when it appears, and whenever layout moves or resizes it. Keyed by the widget's
/// <see cref="Layout.IFocusable.FocusKey"/>; widgets without one are not reported.
/// </summary>
/// <remarks>
/// <para>
/// Scrolling depends on how many rows a widget shows, and only layout knows that. Store the
/// height in the model rather than hard-coding a guess:
/// </para>
/// <code>
/// case RegionChangedMsg { FocusKey: "results" } r:
///     return (this with { Results = Results.WithViewport(r.Region.Height) }, null);
/// </code>
/// <para>
/// The framework reports what only it can know and the model decides what it means, as
/// with <see cref="FocusRequestedMsg"/>. Reports follow frames, so a model that changes
/// its layout in response gets a second report only if the region actually changed —
/// which settles as long as the response does not keep resizing the widget. Give each
/// focusable a distinct key: with two, only the first in declaration order is reported.
/// </para>
/// </remarks>
/// <param name="FocusKey">The <see cref="Layout.IFocusable.FocusKey"/> of the widget.</param>
/// <param name="Region">Its allocated region, in absolute terminal cells.</param>
public sealed record RegionChangedMsg(string FocusKey, Layout.Region Region) : IMsg;

/// <summary>
/// The <see cref="Layout.IFocusable.FocusKey"/>s of the last frame, in the order Tab should
/// visit them: the order the widgets appear in the tree, each key once. Sent after a frame
/// whose keys differ from the frame before, and so after the first frame with any.
/// </summary>
/// <remarks>
/// <see cref="FocusState"/> keeps the order from it, so the order a model tabs through
/// cannot drift from the view. A widget that has a key but no region in the layout is left
/// out, as it is from <see cref="RegionChangedMsg"/>.
/// </remarks>
/// <param name="Keys">The keys, first to last.</param>
public sealed record FocusOrderMsg(IReadOnlyList<string> Keys) : IMsg
{
    /// <inheritdoc/>
    public bool Equals(FocusOrderMsg? other) =>
        other is not null && Keys.SequenceEqual(other.Keys, StringComparer.Ordinal);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var key in Keys) hash.Add(key, StringComparer.Ordinal);
        return hash.ToHashCode();
    }
}

/// <summary>Terminal was resized.</summary>
public sealed record WindowResizeMsg(int Width, int Height) : IMsg;

/// <summary>Focus moved from one widget to another.</summary>
public sealed record FocusChangedMsg(IWidget? Previous, IWidget? Next) : IMsg;

/// <summary>Focus was requested for a given widget by a mouse click event. </summary>
public sealed record FocusRequestedMsg(string Key) : IMsg;

/// <summary>Internal: aggregates results from Cmd.Batch concurrent execution.</summary>
internal sealed record BatchMsg(IMsg[] Messages) : IMsg;

/// <summary>Carries the children of a <see cref="Cmd.Batch"/> to the event
/// loop, which dispatches each independently so every message is delivered
/// as soon as its command completes (no barrier).</summary>
internal sealed record BatchDispatchMsg(IReadOnlyList<ICmd> Cmds) : IMsg;

/// <summary>Carries a <see cref="Cmd.Preload"/> request to the event loop, which owns
/// the terminal and the frame state that records what it holds.</summary>
internal sealed record PreloadMsg(Layout.IRawEscapePayload Payload) : IMsg;

/// <summary>Carries a <see cref="Cmd.Println(Styling.StyledText)"/> to the event loop,
/// which writes it above the inline viewport with the next frame.</summary>
internal sealed record ExecMsg(System.Diagnostics.ProcessStartInfo StartInfo, Func<ExecResult, IMsg> OnExit) : IMsg;

internal sealed record PrintAboveMsg(Styling.StyledText Text) : IMsg;

/// <summary>Carries a <see cref="Cmd.SetClipboard"/> to the event loop, which writes it
/// to the terminal. Never reaches the model.</summary>
internal sealed record SetClipboardMsg(string Text) : IMsg;

/// <summary>Carries a <see cref="Cmd.RequestClipboard"/> to the event loop, which asks the
/// terminal for the clipboard. Never reaches the model.</summary>
internal sealed record RequestClipboardMsg : IMsg;

/// <summary>
/// A Kitty graphics error reply from the terminal, for the event loop. Never reaches the
/// model: the loop handles it (see <c>App.HandleGraphicsReply</c>).
/// </summary>
internal sealed record GraphicsReplyMsg(uint ImageId, string Message) : IMsg;

/// <summary>Internal: aggregates results from Cmd.Sequence serial execution.</summary>
/// <summary>
/// Wakes the event loop after the terminal has gone, when the last running command or
/// debounce window has finished, so it can see there is nothing left to wait for.
/// </summary>
internal sealed record WorkDrainedMsg : IMsg;

/// <summary>
/// Drawing a frame failed on a timer's thread. The event loop throws <paramref name="Error"/> again, so the app ends as it
/// does when a frame fails on the loop.
/// </summary>
internal sealed record DrawFailedMsg(Exception Error) : IMsg;

/// <summary>
/// A hot reload delta was applied: redraw with the current model. Never reaches the model:
/// the loop handles it (see <c>App.HandleHotReload</c>).
/// </summary>
internal sealed record HotReloadMsg : IMsg;

internal sealed record SequenceMsg(IMsg[] Messages) : IMsg;

/// <summary>Triggers a re-render without changing model state (e.g., theme swap).</summary>
public sealed record RedrawMsg : IMsg;

/// <summary>
/// The app was suspended by <see cref="Cmd.Suspend"/> and the shell has continued it
/// (<c>fg</c>). The terminal is back and the frame redrawn; anything that went stale while
/// the process was stopped — a clock, a connection — can be refreshed here.
/// </summary>
public sealed record ResumeMsg : IMsg;

internal sealed record SuspendMsg : IMsg;

/// <summary>Dispatched by <c>List</c> when the user presses Enter on a selected item.</summary>
/// <param name="Index">Zero-based index of the selected item.</param>
/// <param name="Item">The item value (string for built-in <c>List</c>).</param>
public sealed record ListItemSelectedMsg(int Index, object Item) : IMsg;

/// <summary>
/// Dispatched to change the active theme at runtime.
/// <see cref="App"/> intercepts this message and calls
/// <see cref="App.SetTheme"/> before forwarding to the model.
/// The model should update any theme-tracking state in its own Update handler.
/// </summary>
public sealed record ThemeChangedMsg(Styling.Theme NewTheme) : IMsg;

/// <summary>
/// Dispatched when a command throws an unhandled exception.
/// Models may handle this to display error state; unhandled it is silently dropped.
/// </summary>
/// <param name="Exception">The exception thrown by the command.</param>
/// <param name="Source">Optional label identifying which command failed (for logging).</param>
public sealed record CmdErrorMsg(Exception Exception, string? Source = null) : IMsg;

// ── Mouse ────────────────────────────────────────────────────────────────

/// <summary>Which mouse button was involved in an event.</summary>
public enum MouseButton
{
    /// <summary>Primary (left) button.</summary>
    Left,
    /// <summary>Middle button or scroll-wheel click.</summary>
    Middle,
    /// <summary>Secondary (right) button.</summary>
    Right,
    /// <summary>Scroll wheel rotated upward (away from user).</summary>
    ScrollUp,
    /// <summary>Scroll wheel rotated downward (toward user).</summary>
    ScrollDown,
    /// <summary>No button — motion-only event.</summary>
    None,
}

/// <summary>The type of mouse action represented by a <see cref="MouseMsg"/>.</summary>
public enum MouseAction
{
    /// <summary>Button pressed down.</summary>
    Press,
    /// <summary>Button released.</summary>
    Release,
    /// <summary>Cursor moved (button may or may not be held).</summary>
    Move,
}

/// <summary>
/// A mouse input event. Zero-based <see cref="Col"/> and <see cref="Row"/> give the
/// terminal cell under the pointer when the event occurred.
/// </summary>
public sealed record MouseMsg(
    MouseButton Button,
    MouseAction Action,
    int Col,
    int Row,
    bool Shift = false,
    bool Alt = false,
    bool Ctrl = false) : IMsg;

// ── Debounce / Throttle ────────────────────────────────────────────────────────────────
internal enum RateLimitMode
{
    Debounce,
    Throttle,
}

/// <summary>Carries a keyed <see cref="Cmd.Debounce"/>/<see cref="Cmd.Throttle"/>
/// request to the event loop, which owns the per-key state.</summary>
internal sealed record RateLimitDispatchMsg(
    string Key,
    TimeSpan Interval,
    RateLimitMode Mode,
    Func<DateTimeOffset, IMsg> Fn) : IMsg;