# ConsoleForge Wishlist

Gaps and improvement ideas found while building real Elm-loop applications on
top of ConsoleForge, grouped by the release they are scheduled for:

- PlexTui — a Plex client with drill-down navigation, long scrolling lists and
  poster artwork, which is what surfaced the renderer and event-loop entries in
  the Fixed section below.

**Design target: Elm-correct in C#, with helpers** — see `AGENTS.md`. Not
`bubbles` parity. Several items below cite `bubbles` as prior art; take the
ergonomic goal from it, never the stateful-component mechanism. Where the two
conflict, Elm wins and the gap closes with a pure helper. `TextInputState` is the
worked example — see the 0.4.0 rows in Fixed — and item 8 carries the rest.

## 0.4.0

The release that finishes the Elm-purity migration. `OnKeyEvent` is gone, `HasFocus`
is immutable, focus has moved out of the framework, and the reducers that keep widget
and model from drifting are in. It was meant to carry every remaining breaking change, but 0.5.0 has
two more: non-PNG image bytes are rejected, and Windows key values now match Unix.

Item numbers are stable identifiers, not priorities or ordering — they never get
reused or renumbered.

**Every item is resolved** — see the Fixed table. **Done when:** `CHANGELOG.md` has its
`[Unreleased]` section promoted to `0.4.0`, and the tag is pushed.

## 0.5.0

Planned as 0.4.1 and released as 0.5.0, together with the items below it in the Fixed
table, because two of those changes are breaking. Found by running PlexTui against a real
Plex server on 0.4.0. All three are in the pixel
path, which 0.4.0 changed more than any other — and which nothing benchmarks, so what its
frames actually cost has never been measured, only reasoned about.

All three have landed — see the Fixed table.

## Later

Additive, so deferring costs no one a migration.

Items 14–31 came from a survey of what Bubble Tea, `bubbles`, Lip Gloss and ratatui offer
beyond widgets. Each is taken as a goal, not a mechanism: state stays in the model,
effects go out as a `Cmd`, and what the terminal tells us comes back as a message.

Follow-ups noticed while closing the last batch, done in 0.6.1: the Gallery's text area and
list scroll by the height their `RegionChangedMsg` reports instead of a hard-coded 12 and 8,
and its status line is a `HelpBar` over the bindings each state really handles. The
hand-written line had drifted twice over: content pages promised "Esc Quit", which only the
sidebar does, and the theme key it advertised on the text pages swallowed every typed `t`.
Its `Enabled` is now off while a text field has focus.

### Runtime and terminal control

### 14. Inline mode — a UI without the alternate screen

`App.Run` always enters the alternate screen, so a ConsoleForge program can only be a
full-screen app. A CLI that shows a progress view, a prompt or a picker wants to draw a
few rows under the shell prompt and leave its final frame in scrollback. Bubble Tea
makes the alt screen opt-in; ratatui has `Viewport::Inline(height)`.

**Proposal:** an `App.Run` option for inline rendering at a fixed or `Auto` height. The
renderer addresses rows relative to where the viewport starts instead of the screen
origin, and on exit leaves the last frame in place rather than restoring the screen.

**Landed (0.7.0):** `App.Run(model, viewport: Viewport.Inline(height))` draws under
the prompt, rows addressed relative to the cursor so it needs no cursor-position query; the
last frame stays in scrollback, or `clearOnExit` erases it. `Inline()` with no height sizes
each frame to the root's measured height. A resize erases the viewport from its top-left,
where the cursor waits between frames, and redraws. Not done: with a visible text cursor
the frame's top is found by assuming rows did not re-wrap, so narrowing on ghostty or kitty
can leave stale rows above the frame; mouse and Kitty graphics images are unavailable inline (half-block images work: pass
`ImageWidget` capabilities without Kitty).
`samples/ConsoleForge.InlineBuild` shows it.

### 15. Print permanent lines above an inline UI

The partner to item 14. An inline progress view wants to emit "✓ built X" lines that
scroll away above the live area and stay in the terminal's history — Bubble Tea's
`tea.Println`, ratatui's `Terminal::insert_before`.

**Proposal:** `Cmd.Println(string)` (and a styled-span overload once item 22 lands). The
renderer scrolls the inline region down, writes the line above it, and repaints. A
no-op, or documented as unsupported, on the alternate screen.

**Landed (0.7.0):** `Cmd.Println(string)` and `Cmd.Println(StyledText)`. The lines are
written with the next frame: it erases the viewport, writes them where it began, and draws
the viewport afresh below, so the two appear together. A no-op on the alternate screen.

### 16. Hand the terminal to another process

Opening `$EDITOR`, `less` or a shell from a TUI means leaving raw mode and the
alternate screen, running the child with the real terminal, and restoring everything
afterwards. Nothing does that today, so an application cannot do it without reaching
past `ITerminal`. Bubble Tea's `tea.ExecProcess` is the precedent.

**Proposal:** `Cmd.Exec(ProcessStartInfo, Func<int, IMsg> onExit)`. The event loop
pauses input and rendering, tears the terminal down, runs the process, restores the
terminal, forces a full repaint, and dispatches the exit message. The effect lives in
the runtime; the model only sees the result.

**Landed:** `Cmd.Exec(ProcessStartInfo, Func<ExecResult, IMsg>)`. `ExecResult` carries
the exit code, or the `Error` that kept the process from starting, which an `int` could
not. The process runs on the event loop, so no message is handled while it has the
terminal. Inline, the viewport is erased and a fresh one drawn under the child's output.
On host streams it is refused: the child would get the server's console, not the client.

### 17. Suspend and resume on Ctrl+Z

Ctrl+Z (`SIGTSTP`) is either ignored or stops the process with the terminal still in
raw mode and on the alternate screen, which leaves the shell unusable until `reset`.
Bubble Tea handles it with `tea.Suspend` and a `ResumeMsg`.

**Proposal:** `Cmd.Suspend` and an opt-in default binding. Restore the terminal,
raise `SIGSTOP`, and on `SIGCONT` re-enter, repaint, and dispatch `ResumeMsg`. Shares the
teardown/restore path with item 16. Unix only; a documented no-op on Windows.

**Landed:** `Cmd.Suspend()` and `ResumeMsg`, without a default binding: in raw mode Ctrl+Z
is a `KeyMsg`, and the framework already leaves Ctrl+C to the model. `kill(0, SIGSTOP)`
stops the process group on the loop and returns once continued, so restore follows it
directly, with no `SIGCONT` handler. Checked on a real pty: cooked mode and the primary
screen while stopped, raw mode back after `SIGCONT` and kept (the runtime's own `SIGCONT`
handling does not undo it). No-op on Windows and on host streams.

### 18. Terminal focus reporting

An application cannot tell whether its window has focus, so a spinner or a polling
subscription keeps running in a background tab. Terminals report it with mode `?1004`.

**Proposal:** an `App.Run` option that enables `?1004`, `InputDecoder` support for
`CSI I` / `CSI O`, and `TerminalFocusChangedMsg(bool Focused)`. The name keeps it apart
from `FocusRequestedMsg`, which is about widgets.

**Landed (0.8.0):** `App.Run(..., enableFocusReporting: true)`, as proposed, wired
like `enableBracketedPaste`: on at start, off at exit, on an exception and in
`AnsiTerminal.Dispose`, and off before and on again after `Cmd.Exec` and `Cmd.Suspend`.
It works in an inline viewport and on host streams. The decoder yields a new public
`FocusInputEvent` carrying the `TerminalFocusChangedMsg`, which goes to `Update` through
the filter; the framework does nothing else with it. `CSI I` and `CSI O` take no
parameters, so `CSI 1 I` is not a focus report. `ITerminal` gains
`EnableFocusReporting` and `DisableFocusReporting`, default no-ops.

### 19. A message filter before `Update`

Some policies apply to every message: confirm before a `Cmd.Quit` lands, drop mouse
motion in a state that ignores it, log everything. Today each one is a case at the top of
`Update`. Bubble Tea's `WithFilter` is the precedent.

**Proposal:** an optional pure `Func<IModel, IMsg, IMsg?>` on `App.Run`, applied before
`Update`; returning null drops the message. It cannot change state, so it does not open a
second update path.

**Landed (0.8.0):** `App.Run(..., filter: Func<IModel, IMsg, IMsg?>)`, as proposed.
It runs on the event loop with the current model, once per message that would reach
`Update`; a replacement is not filtered again. `QuitMsg` goes through it, so null holds a
quit back. Not filtered: the loop's own messages (batch, sequence, rate-limit, preload,
print-above, exec, suspend, graphics-reply and work-drained), though the messages a batch
or sequence delivers are. `InputClosedMsg` is shown to the filter, but the app ends
whatever it returns (item 34); a dropped `WindowResizeMsg` still resizes and redraws.
Adding the parameter is binary-breaking for callers compiled against the old signature.

### 20. Run over streams other than the console

`ITerminal` is an abstraction, but the only implementations talk to the process
console. Serving a TUI over SSH or a socket — what Charm's Wish does for Bubble Tea —
needs a terminal built from a `Stream` pair plus a size that the transport reports.

**Partly landed (0.5.1):** `AnsiTerminal(AnsiTerminalOptions)` takes the output and
input streams and a `GetSize` from the host, runs them through the same UTF-8 encoding
and input decoding as the console, and touches the process console's raw mode only when
`OwnsRawMode` says so. The host reports a resize with `NotifyResize`, which posts the
same resize the console does. Every `Console` call in `AnsiTerminal` went through the
seam; no separate stream-backed `ITerminal` was needed.
`TerminalCapabilities.Detect(AnsiTerminal, fallback)` asks the remote terminal for Kitty
graphics over those streams, through the terminal's own input reader, and takes tmux and
whatever goes unanswered from the host's `fallback` rather than this process's
environment.

**Proposal:** a stream-backed `ITerminal` with capabilities and size supplied by the
host instead of probed, and resize delivered by the host as `WindowResizeMsg`. Check
first how much of `AnsiTerminal` assumes `Console`.

**Fixed in 0.6.0:** the colour profile is the terminal's to state. `ITerminal` gained
`ColorProfile`, a default member returning null, which leaves `App` detecting from the
local environment as before; `App` now resolves the profile once the terminal exists, so
the default console terminal created inside `Run` goes the same way. An `AnsiTerminal` on
host streams returns `AnsiTerminalOptions.ColorProfile`, or `Ansi` when the host gave
none, and never reads this process's variables; the console one returns null. The rule
itself moved into `ColorProfiles.FromEnvironment(term, colorTerm)`, pure, which `App`
calls with the local values and a host with the client's; `WT_SESSION` stays a local-only
check. `VirtualTerminal` and `GhosttyTerminal` state TrueColor, so no app-driven test
draws with the developer's terminal (none did depend on it: the suite passed under
`TERM=dumb`, `xterm` and `xterm-256color`+`truecolor` before the change).
The sample is `samples/ConsoleForge.SocketServer`, plain TCP on loopback rather than SSH,
which would have needed an SSH library: a first handshake line carries `TERM`,
`COLORTERM` and the size, and `connect.sh` drives it with `socat`. **Not done:** `socat`
does not pass on a window resize. The server could ask with `CSI 18 t` and read the
`CSI 8 ; rows ; cols t` reply, or the handshake could grow an out-of-band resize message.

**Fixed in 0.6.1:** the asking, in the framework rather than the sample, so any host on a
transport without resize messages can use it. `AnsiTerminalOptions.SizeQueryInterval`
has the terminal send `CSI 18 t` at once and then every interval while in raw mode, on
`AnsiTerminalOptions.TimeProvider`; `InputDecoder` reads the `CSI 8 ; rows ; cols t`
answer, and the terminal keeps it from the model, takes it as its size over `GetSize`,
and raises a resize when it differs. It also sets mode 2048, whose
`CSI 48 ; rows ; cols ; ypx ; xpx t` reports decode the same way: libghostty-vt 1.0.2
pushes those on resize but does not answer `CSI 18 t` at all, so the ghostty test covers
the push and a pipe test the poll. The sample asks every 500 ms. The handshake keeps its
size, as the size to draw the first frame at. Not tried against a real terminal through
`socat`.

### 21. Synchronized output

A large frame reaches the terminal in several writes, and under tmux or SSH the screen
can show half of it — tearing. Terminals that support mode `?2026` hold rendering
between begin and end markers. Bubble Tea v2 and ratatui both use it.

**Proposal:** wrap each frame flush in `CSI ? 2026 h` / `CSI ? 2026 l` when the
terminal supports it, detected with a `DECRQM` probe alongside the existing
`TerminalProbe`. Touches `Renderer`, so Tier 3 applies.

**Fixed in 0.6.0:** detected by the terminal itself rather than by `TerminalProbe`, so
no `App.Run` parameter and nothing for an application to pass along. `AnsiTerminal` sends
`DECRQM` (`CSI ? 2026 $ p`) on entering raw mode, without waiting; the input loop takes
the `DECRPM` answer in like any other reply, never as keys. Reset or set (2, 1) turns
wrapping on; 0, 4 and 3 (permanently set, which already holds every frame) leave it off.
`ITerminal` gained `BeginSynchronizedUpdate` / `EndSynchronizedUpdate`, default no-ops as
`EnableBracketedPaste` is, and `Renderer.Flush` brackets each frame with them, ending in a
`finally` so a failed write cannot leave the terminal holding frames; `Dispose` resets the
mode for the same reason. Frames drawn before the answer arrives go out unwrapped.
libghostty-vt answers `CSI ? 2026 ; 2 $ y`; a test runs an app on it and checks that the
mode is off after every frame.

### 34. End an app whose input has closed

When `AnsiTerminalOptions.Input` reaches end of stream — an SSH client disconnects, a
socket closes — the input loop stops, but `App.Run` keeps running: it draws frames
nobody sees, and its `Task` never completes, so a host serving many connections leaks one
app per disconnect. Found building `samples/ConsoleForge.SocketServer`, which works
around it in sample code: a stream wrapper that notices end of input or a failed write,
and a wrapper model whose `Init` command waits for that and returns `QuitMsg`.

**Proposal:** surface end of input as a message the model sees (an `InputClosedMsg`, say)
whose default handling quits, so a model can still save state first — the same shape as
an interrupt. A failed write on `Output` should end the app the same way. The console is
unaffected: stdin closing there already means the session is gone. Then drop the
sample's workaround.

**Fixed in 0.6.1:** end of input, a failed read and a failed write all take one path. A
write that fails stops the stream reader, and the input loop, on finding the reader
closed while not disposed, completes `ITerminal.Input`; `App` turns completion (or an
error) into `InputClosedMsg`. There was no interrupt message to copy, so the default is
"deliver, then quit": the model sees the message and its command runs, but the app ends
whatever `Update` returns — once the queue is empty with no command awaited and no
debounce window open, or after `App.InputClosedGrace` (5 s, on the app's `TimeProvider`).
Frames and subscriptions stop at the message: nobody sees the one, and the other would
post forever. Output after the failure is dropped by a guard stream rather than thrown into
`Renderer.Flush`; the Tier 1 synchronized-flush budget caught a closure per write in its
first version. The sample's `Session` and `Connection` wrappers are gone.

### Styling

### 22. Styled spans inside one block of text

`TextBlock` holds one `Text` with one `Style`, so a sentence with one bold word, or a
log line with a coloured level, has to become several widgets in a horizontal
`Container`, which then wraps incorrectly. Ratatui has `Text` → `Line` → `Span`; Lip Gloss
renders styled strings and joins them.

**Proposal:** an immutable rich-text value (`StyledText` of lines of `Span(string,
Style)`) that `TextBlock` accepts alongside `Text`, with wrapping, width measurement and
truncation working over spans. Not a new widget — a data type that the existing ones
render.

**Landed (0.7.0):** `StyledText`, a flat list of `StyledSpan(string, Style)` with
`'\n'` for line breaks, and `TextBlock.Styled`. It wraps and measures as its `PlainText`
would, by the same rule (`TextUtils.WrapRanges` is pinned to `WrapToWidth`), and a span
inherits what it leaves unset from the block's style. `List.StyledItems` and
`Table.StyledRows` draw styled items and cells under the row's style, `TextBlock.Wrap =
false` cuts each line with an ellipsis instead of wrapping, and `Cmd.Println(StyledText)`
prints styled lines above an inline viewport (item 15).

**Landed (Unreleased):** `TextArea.StyledLines`, one `StyledText` per line, for syntax
highlighting computed by the app in `Update` over the whole text (so a block comment across
lines is seen whole), and `StyledText.Lines`, which cuts absolute-offset spans into that list.
The widget takes no highlighter callback.

### 23. Adaptive colours for light and dark terminals

`Theme.Default` assumes one background. On a light terminal, colours chosen for dark
ones lose contrast, and the application cannot tell which it has. Lip Gloss queries the
background (`HasDarkBackground`) and offers `AdaptiveColor{Light, Dark}`.

**Proposal:** query the background with OSC 11 in `TerminalProbe`, expose
`TerminalCapabilities.HasDarkBackground`, and add a colour that resolves light/dark at
render time from that capability, so the decision stays out of the model.

**Decided (2026-12-20):** resolved by the renderer only; no message reaches `Update`.

**Landed (Unreleased):** `Color.Adaptive(light, dark)` resolves per write in `RenderContext`,
so the style caches only see concrete colours; `Theme.Adaptive` is the dark palette on dark
terminals and the light one on light. `Theme.Default` is colourless and stays as it was. The
background comes from the caller, the terminal, or an OSC 11 query on the process console
before raw mode (skipped in tmux, on Windows and with redirected stdio, which use
`COLORFGBG`); dark is Rec. 709 luminance below one half.

### 24. Hyperlinks

Modern terminals make text clickable with OSC 8. A file path, URL or issue number in a
TUI cannot be a link today.

**Proposal:** a `Style.Link(Uri)` attribute that the renderer emits as OSC 8 open/close
around the run. The cell buffer has to carry the link so the diff treats a change of
target as a change, and runs have to close at line ends.

**Landed (Unreleased):** `Style.Link` (8 bytes on `Style`, the last property bit). A linked
cell's string carries its own OSC 8 open and close, so the existing string diff and the widget
cache see a changed target as a changed cell; emitting merges runs of one target and closes
before every cursor move and at the end of the frame. Targets are validated absolute URIs in
printable ASCII, control characters rejected rather than escaped. No `id=` parameter, so a link
wrapped over rows is one hover target per row; no capability check, since terminals ignore
OSC 8 they do not know.

### 25. Underline styles and colours

Only a plain underline exists. Curly, double, dotted and dashed underlines (`SGR 4:x`),
and a separate underline colour (`SGR 58`), are what editors use for error and warning
squiggles.

**Proposal:** `Style.UnderlineStyle` and `Style.UnderlineColor`, degraded through
`ColorProfile` like other colours, and dropped to a plain underline where unsupported.

**Partly landed (0.8.0):** `Style.Underline(UnderlineStyle)` with
`UnderlineStyle { Single, Double, Curly, Dotted, Dashed }`, an overload next to
`Underline(bool)`, not a separate property: the style is part of the underline, so
`Underline(false)` and `UnsetUnderline` clear it and `Inherit` carries it. It sits in three
spare bits of the style's flags, so the struct, its equality and the style caches are
unchanged. `Single` is `SGR 4` as before; the others are `4:2` to `4:5` at `Ansi256` and
`TrueColor`, and plain `4` at `Ansi` and `NoColor`, where a terminal may misread the colon
form. Still open: `Style.UnderlineColor` (`SGR 58`).

### 26. Cursor shape

`CursorDescriptor` places the hardware cursor but cannot shape it, so a text field cannot
show a bar in insert mode and a block in overwrite mode. Bubble Tea v2's cursor carries
a shape and blink.

**Proposal:** `Shape` (block, bar, underline) and `Blink` on `CursorDescriptor`, emitted
with `DECSCUSR`, and reset to the terminal default on exit, as cursor visibility already
is.

**Landed (0.8.0):** `CursorDescriptor` has `Shape` (`CursorShape.Default`,
`Block`, `Underline`, `Bar`) and `Blink` as `init` properties, not positional parameters,
so the constructor and deconstruction keep their binary shape. `Default` is the terminal's
own cursor, and `Blink` means nothing with it. `ITerminal.SetCursorShape` has a default
that does nothing; `AnsiTerminal` buffers `CSI Ps SP q` inside the frame's synchronized
update. `Renderer` sends it only when a visible cursor's shape differs from what it last
sent, so an app that never sets one sends nothing, and restores the default on exit, after
an exception, around `Cmd.Exec` and `Cmd.Suspend`, and from `AnsiTerminal.Dispose`.
`TextInput` and `TextArea` take `CursorShape` and `CursorBlink` as `init` properties (not
constructor parameters, not on the state reducers) and pass them to the cursor they place
while focused; neither widget draws a cursor cell of its own.

### 27. Clipboard

There is no way to copy text out of a TUI except by the terminal's own selection, which
mouse mode takes away. OSC 52 writes the system clipboard through the terminal itself,
which also works over SSH.

**Proposal:** `Cmd.SetClipboard(string)`, plus an optional `Cmd.RequestClipboard`
answered by `ClipboardMsg` where the terminal allows reads. Then copy and cut can come to
`TextInputState` / `TextAreaState` as pure operations whose result is the command.

**Partly landed (0.8.0):** `Cmd.SetClipboard(string)` and `Cmd.RequestClipboard()`.
`Cmd.SetClipboard` is an OSC 52 write
(`ESC ] 52 ; c ; <base64 of UTF-8> BEL`) through a new `ITerminal.SetClipboard` default
no-op. Like `Cmd.Println` it resolves to a message the loop consumes, so it never reaches
`Update` and draws no frame; it is written under the render lock, and not at all once the
input has closed or while `Cmd.Exec` has the terminal. Best effort: terminals do not say
whether they obeyed, some ask or refuse, tmux needs `set-clipboard on`, and some limit the
size. No tmux passthrough, truncation or platform clipboard API.

`Cmd.RequestClipboard()` resolves to a loop message the same way, and calls the new
`ITerminal.RequestClipboard` default no-op; `AnsiTerminal` writes `ESC ] 52 ; c ; ? BEL`.
The reply is `ClipboardMsg(string Text)`, delivered through the filter to `Update` from a new
public `ClipboardInputEvent`. It differs from the proposal in having no timeout and no
failure message, because most terminals refuse or ignore reads: the app may never hear back.
A reply is delivered only while a request is outstanding, and one request allows one reply;
requests made before a reply share it. `InputDecoder` gained general OSC decoding: the OSC
52 reply with strict base64 (anything else is dropped, never typed), UTF-8 with invalid bytes
replaced, up to 1 MiB; any other OSC reply is consumed and dropped. Once `ESC ] number ;` has
arrived, a reply that goes quiet (3 seconds) or is cut off is dropped and never typed, so its
base64 cannot reach the app's hotkeys; a lone `ESC ]`, or `ESC ]` and a number without `;`, is
still Alt+] and keys. Still open: copy and cut in the text reducers, which need text selection.

**Decided (2026-12-20):** `TextInputState` and `TextAreaState` select with Shift and the
movement keys, and typing replaces the selection. `Copy()` and `Cut()` are reducer methods
returning the next state and a `Cmd.SetClipboard`; the app binds the keys, since Ctrl+C
often means quit.

**Landed (Unreleased):** the selection is an anchor beside the cursor, null when they meet,
snapped to cluster boundaries in every `with`. Plain movement collapses it and moves from the
cursor, not to the selection's edge. Copy and Cut with nothing selected send no command, since
an empty write would clear the clipboard. The widgets draw it in reverse video; a theme slot
for the selection colour was not added. Item 27 is complete.

### Layout

### 28. Percentage and ratio constraints, justification and gaps

`SizeConstraint` has `Fixed`, `Flex`, `Auto`, `Min` and `Max`. Ratatui adds
`Percentage(n)` and `Ratio(a, b)`, and `Flex` modes that place leftover space —
`Start`, `Center`, `End`, `SpaceBetween`, `SpaceAround` — plus spacing between children.
Centring a fixed-size child currently takes flex spacers on both sides.

**Proposal:** `SizeConstraint.Percent` and `Ratio`, and `Justify` and `Gap` properties on
`Container`, all resolved in `LayoutSolver` — the one solver — so `LayoutEngine` and
`Container.Render` stay in agreement. Tier 3 applies.

**Partly landed:** `Percent` and `Ratio`. `Justify` remains. Shares are of the
container's whole extent, not of the space the fixed children leave, and they clip like
measured children when over-full rather than throwing. Percent and ratio are one subtype,
`RatioConstraint`, so `Percent(50)` and `Ratio(1, 2)` are not `Equals`.

**Partly landed, second part:** `Container.Gap`, an `init` property of 0 or more (negative
throws), exposed to the layout pass as a default `IContainer.Gap` member. `LayoutSolver`
takes it off the space before flex children share it; `Percent` and `Ratio` still take their
share of the whole extent. `Justify` remains.

**Landed (0.9.0):** `Container.Justify` — `Start`, `End`, `Center`, `SpaceBetween`,
`SpaceAround` — exposed as a default `IContainer.Justify` member. `LayoutSolver` turns the
space nothing claims into a shift per child, which `LayoutEngine` and `Container.Render`
both apply; a scrollable container ignores it. Flex children still take the leftover
first, so justification only moves fixed, measured and share-sized children.

### Developer experience

### 29. A public test harness

`tests/ConsoleForge.Tests/Testing/VirtualTerminal.cs` already drives the full loop
against a fake terminal, but it is internal to the test project, so applications test
their `Update` by hand and cannot assert what is on screen. Charm ships `teatest`;
ratatui ships `TestBackend` with `Buffer` assertions.

**Proposal:** a `ConsoleForge.Testing` package — run a model against a virtual terminal
of a given size, send messages and keys, advance a fake `TimeProvider`, and read the
screen as plain text or styled cells for snapshot tests. A new package to publish, so
decide its shape and dependencies (whether it references Verify) before building it.

**Shelved (2026-12-17):** not being built for now. The options weighed were a project
kept inside the repo, which would not reach applications; a published package, which
is public and permanent; and a reference to Verify, which would make it a dependency
of every app that uses the package. Reopen it as a decision, not as a task.

### 30. Logging to a file

stdout belongs to the renderer, so a stray `Console.WriteLine` corrupts the frame, and
there is no supported way to trace a running program. Bubble Tea has `tea.LogToFile`.

**Proposal:** a small helper that routes `Trace`/`ILogger`-style output to a file, plus a
debug-only guard or warning that catches writes to `Console.Out` while the app runs.
BCL only — no logging dependency.

**Partly landed (0.8.0):** `TraceLog.ToFile(path, timeProvider)` in `ConsoleForge.Core`,
the helper for `Trace`. It is a `TraceListener` of its own rather than a
`TextWriterTraceListener`, which has no timestamp, writes a trace event's header and
message separately, and logs to a different file when the path is busy. Lines carry the
local time and, for `TraceInformation`/`TraceWarning`/`TraceError`, the level. `ILogger` is
not wrapped: an app using it adds its own file provider. Still open: the guard or warning
for writes to `Console.Out` while the app runs.

### 31. Spring animation helper

Smooth motion — a sliding panel, a progress bar easing to its value — needs per-frame
physics. Charm's `harmonica` provides damped springs.

**Proposal:** a pure `Spring` record (position, velocity, target, stiffness, damping)
with `Step(TimeSpan dt)`, driven by `Sub.Interval` while not settled. A reducer like
`TextInputState`, so it lives in the model and tests without timers.

**Landed:** `Spring` in `ConsoleForge.Core`, as proposed, with `Stiffness` 170 and
`Damping` 26 by default and unit mass. `Step` evaluates the closed-form solution, so it is
stable at any step length, rather than integrating. `IsSettled` uses a fixed `RestThreshold`
of 0.01 for both distance and speed, and `Step` snaps a settled spring onto its target so the
subscription can stop. Stiffness and damping are validated when set.

### 38. Record, replay and time travel

A bug in a running app is hard to reproduce: the user describes what they pressed, and
the developer guesses at the timer ticks, replies and resizes that arrived in between.
Elm's debugger answered this with a message history you can scrub. No TUI framework
we surveyed offers it — Bubble Tea, Textual, ratatui, Spectre.Console and Terminal.Gui
all let state live in widgets or change in place, so a log of inputs does not rebuild
the session. ConsoleForge's rules make the log enough: `Update` is the only place state
changes, it is pure, and everything from outside — keys, resizes, the result of every
`Cmd` — arrives as an `IMsg`. Replaying the messages that reached `Update`, in order,
from the same initial model, yields the same models and, since `View` and `Render` are
pure, the same frames. Commands are not run again: their results are already in the log.

**Proposal**, in three parts that each stand alone:

1. **Record.** `App.Run(..., record: MessageLog.ToFile(path))` writes each message as it
   reaches `Update` — after the filter, so a dropped message is not in the log, and
   replay needs no filter. One JSON line per message, with its type and a sequence
   number, flushed per line so a crash leaves a usable log. `System.Text.Json` only, no
   new dependency.
2. **Replay.** A pure `Replay` helper: `Replay.Load(path).Run(initialModel)` folds the
   messages through `Update` and yields each step's model, discarding the returned
   commands. A step's frame comes from the existing `View` and `Renderer`, so a recorded
   bug becomes a regression test — including against libghostty-vt.
3. **Time travel.** A debug overlay, opened by a key, with a slider over the history.
   Moving it shows the app as it was at that step. The overlay's state lives in the
   loop's own wrapper model, not the app's, and it never sends a message to the app.

**Open decisions**, to settle before building:

- *Where serializers come from.* Reflection over each message's runtime type is
  simplest but breaks under trimming and AOT. The source generator already knows the
  message types a `[DispatchUpdate]` model handles and could emit a
  `JsonSerializerContext`. Or the app supplies one. Framework messages (`KeyMsg`,
  `WindowResizeMsg`, `ClipboardMsg`, `ExecResult`, …) need converters either way.
- *Messages that do not serialize.* A message carrying a `Func`, a stream or an
  `Exception` cannot be replayed faithfully. Options: refuse to record (fail loudly at
  the first one), record a placeholder and stop replay there, or let the message type
  opt out. Large `byte[]` payloads such as image bytes serialize, but bloat the log;
  storing them once by hash is an option.
- *Proving determinism.* An `Update` that reads `DateTime.Now`, `Random.Shared` or a
  file breaks replay silently. Recording a hash of each frame's cells next to its
  message would let `Replay` report the first step where the frames diverge, which
  turns the purity rule from a convention into something checked.
- *Version drift.* A log recorded against an older model or message shape may not load.
  Recordings are for debugging, not archives: fail with the step and the type, and do
  not attempt migration.
- *Privacy.* A log holds everything typed, passwords included. Recording must be off by
  default, opt-in per run, and the docs must say so; whether a message type can mark
  fields as redacted is part of the serializer decision.

Parts 1 and 2 are the value; part 3 is the showcase and can follow in a later release.

**Parked (2026-12-18)** behind item 39: the ceremony of a first app decides whether anyone
stays long enough to want replay.

### 39. Ceremony audit — what a small app costs to write

The strictness that makes the guarantees above possible is paid for in ceremony, and a
newcomer pays it in their first fifty lines. To find where, four small apps were written
against 0.8.0 the way the README recommends — `TextInputState`, `ListState`, `KeyMap`
with `KeyBinding` and `HelpBar`, `FocusKey` and `RegionChangedMsg` — and every line that
exists only to satisfy the framework was marked. All four ran correctly under a pty.

| App | What it does | Code lines | `, null)` returns |
|---|---|---|---|
| Counter | ↑/↓/reset/quit with a help bar | 34 | 4 |
| Form | name, email, checkbox, submit; Tab focus, click focus, validation | 68 | 13 |
| Filtered list | type to filter 583 cultures, arrows select, Enter picks | 59 | 7 |
| Fetch | async load with spinner, error and retry, stale replies ignored | 65 | 4 |

Code lines exclude blanks, comments, `using` and `namespace`. The findings, grouped,
largest first:

1. **Update's return shape, in every app.** 28 of 226 lines end in `, null)`, and every
   model writes `Init() => null`. The tuple is right for the branch that sends a command
   and noise for the four in five that do not.
2. **Focus, in every form.** The form spends about 16 of its 68 lines on it: a
   hand-written order that must match the view, Tab and Shift+Tab cases, a
   `FocusRequestedMsg` case, `HasFocus = Focus == key, FocusKey = key` on every focusable,
   and a `when Focus == …` case per field for keys and again for paste.
3. **Async work.** Fetch needs three message types for one call and one animation, request
   ids by hand so a slow old reply cannot overwrite a newer one (there is no way to cancel
   a `Cmd.Run`), a try/catch in the command because `CmdErrorMsg` carries no context to
   tell which call failed, and four fields whose valid combinations — idle, loading,
   loaded, failed — live only in the author's head.
4. **`Init` returns only a command.** The state that command implies is written apart, in
   the initial model, and the two must agree. Fetch's first draft got this wrong: it
   started at request 0, `Init` loaded request 1, the stale-reply guard dropped the reply,
   and the app spun forever. It compiled and ran.
5. **Reducer and widget speak different names.** `new TextInput(s.Value, cursorPosition:
   s.Cursor)`, and `new List(items, rows.SelectedIndex) { ScrollOffset = rows.ScrollOffset }`.
   The state exists so the widget can be built from it; the widget does not take it.
6. **A `KeyMap` that maps to `QuitMsg` does not quit.** The documented idiom rewrites the
   local `msg`, so the loop never sees the `QuitMsg`; the model must map it back to
   `Cmd.Quit()`. The README's own `KeyMap` example maps Escape to `QuitMsg` and does not
   show that case. A trap, not only ceremony.
7. **Layout.** Pushing a help line to the bottom takes an empty `Container` as a spacer
   (`Justify` is still open in item 28); a label beside an input takes a horizontal
   `Container` with an explicit `Fixed(1)` height, since a container defaults to a flex
   share; and there is no `Button`, so a submit control is a styled `TextBlock` that
   cannot take a click or a `FocusKey`.
8. **Smaller.** A spinner needs a subscription, a tick message, a frame field and an
   `Update` case; `ListState` holds a count that every change to the data must sync with
   `WithCount`; a filtered view is recomputed per access or cached in another field kept
   in step by hand.

The `samples/ConsoleForge.TodoApp` sample predates the reducers: it stores a `TextInput`
widget in its model, sets `HasFocus` by hand and copies the widget back in `View`. Samples
get copied, so it teaches the ceremony this item is trying to remove.

**Candidate helpers**, each to pass the `AGENTS.md` test — state in the model, `Update` the
only place it changes, the helper a pure function — and each a decision before code:

- *Return shape (1).* A default `Init() => null` on `IModel` costs nothing. Removing the
  tuple noise needs a return type with an implicit conversion from `IModel`, which changes
  `IModel.Update` and every model: **breaking**, the largest saving, and the one to decide
  first since several helpers below return it.
- *Focus (2).* A `FocusState` reducer in `ConsoleForge.Core`, like `ListState`: holds the
  focused key, handles Tab, Shift+Tab and `FocusRequestedMsg`, and takes its order from
  the keys `RegionChangedMsg` already reports, so the order cannot drift from the view.
  Plus a way to set `HasFocus` and `FocusKey` from it in one call.
- *Async (3, 4).* A `Cmd.Run` overload that maps an exception to a message of the
  caller's choosing; a `Remote<T>` record (idle, loading with a request id, loaded,
  failed) whose reducer drops stale replies; and either `Init` returning a model too, or a
  documented pattern that builds the initial model and its command from one function.
- *Bridging (5).* `new TextInput(TextInputState)` and `new List(items, ListState)`.
  Additive, small.
- *`KeyMap` and quit (6).* Either the loop treats a `QuitMsg` returned from `Update`'s
  rewritten message specially (it cannot see it), or `KeyMap` handlers may return a
  command, or the README shows the case. At minimum, the README.
- *Layout (7).* `Justify` from item 28, a `Spacer`, `Auto` height for a horizontal
  container of one-row children, and a focusable `Button` that sends a message on Enter
  or click.
- *Samples.* Rewrite the TodoApp on the reducers before any of the above, so the
  before-and-after is measured against the best of today's API, not its oldest corner.

**Decided (2026-12-18):** a struct return type for `Update` with an optional base record,
shipping as a breaking change; `FocusState` takes its order from the view; `KeyMap`
handlers may return a command; small additive fixes land first.

**Landed (0.9.0):** finding 5 — `TextInput`, `TextArea` and `List` take the
state record — and `IModel.Init` defaults to null. Finding 2's `Update` side: `FocusState`,
with the order from a new `FocusOrderMsg` rather than from `RegionChangedMsg`, which does
not report a key that leaves the view. Its view side: `FocusState.Bind(widget, key)` sets
`HasFocus` and `FocusKey` in one call, through a new `IFocusable.WithFocus` member that
copies a widget with both changed — breaking for custom focusable widgets. The TodoApp sample is rewritten on the reducers (121 lines, from 159).
Finding 1: `Update` returns `Step`, which converts from the old tuple, and a record built
on the new `Model` base returns `this with { … }` for no command — the Todo sample has no
`, null)` left. Breaking in the signature only: bodies and callers compile unchanged.
Finding 6: `KeyMap.On(key, ICmd)` and `KeyMap.Command(msg)`; the README examples that mapped
keys to `QuitMsg` now bind `Cmd.Quit()`.
Findings 3 and 4: `Loadable<T>` carries the request id, the status and the error, and turns
a throwing fetch into a failed result; `Loading` with `Fetch` covers loading at start.
`App.Run(Step)` and a `Cmd.Run` overload with an error message were not taken.
Finding 7, the spacer: `Container.Justify` from item 28 pushes a help line to the bottom
with `Justify.SpaceBetween`. A `Spacer` widget and an `Auto` default for horizontal
containers were not taken. The submit control: `Button`, focusable, carrying its message;
a click focuses it rather than pressing it.
Finding 8: `Spinner.Ticks(key, running)` returns the subscription and `SpinnerTickMsg` is
the tick, so a spinner costs a frame field and one `Update` case. Keeping `ListState`'s
count in step with the data, and caching a filtered view, were not taken: both are a line
in the model, and a helper would hide which data the count follows.

### 40. Hot reload that keeps the model

`dotnet watch` applies a code change to a running process, but a ConsoleForge app does
not redraw until the next message, and nothing says the view changed. The model is an
immutable value, so the running app already holds everything needed to show the edited
`View` with the same state — the screen, the data and the focus the developer had.

**Proposal:** a `MetadataUpdateHandler` in `ConsoleForge` that, after a hot-reload delta,
asks every running `App` to invalidate its widget caches and draw `View(model)` again.
No app code changes; inert when no delta ever arrives. An edit the runtime cannot apply
(a new record field) still restarts the process, as `dotnet watch` does today.

**Decided (2026-12-20):** taken, automatic under `dotnet watch`.

**Landed (Unreleased):** `ConsoleForge.Core.HotReload`, the `MetadataUpdateHandler`, posts an
internal loop message to every running app, which drops the renderer's cache and previous
frame and draws `View(model)` again; it never reaches `Update`, and nothing is drawn once the
app has exited, input has closed or `Cmd.Exec`/`Cmd.Suspend` has the terminal. The running
apps are a static registry, the one exception to the no-static-state rule, because the
runtime calls the handler statically. Checked against a real `dotnet watch` run: watch prints
"changes applied" into the app's terminal just after the delta, so the app redraws once more
a second later.

### 41. Inspector overlay

When a widget lands in the wrong place or a key does nothing, the only tools are a
debugger and `TraceLog`. A builder tool's real value is seeing the layout; this gives that
for a running app.

**Proposal:** a dev-only overlay drawn after the app's frame: each widget's region
outlined, with its type, size and `FocusKey`, and a panel of the last messages `Update`
received with the model properties each changed. Read-only: it never reaches `Update`
and never changes the model.

**Decided (2026-12-20):** enabled by `CONSOLEFORGE_INSPECT=1`, toggled with F12, so an
app needs no code and cannot ship with it on by accident.

**Landed (Unreleased):** the renderer draws the overlay after the app's widgets, so the widget
cache is unaffected and hiding it brings the app's frame back as it was. Regions get a corner
label and marker rather than full outlines, to keep the app readable; widgets sharing a corner
share one label. Changed properties come from reflection over the model's public top-level
properties, only while enabled. A message filter passed to `App.Run` still sees F12 before the
inspector takes it.

### 42. A command palette from the key bindings

`KeyBinding` already carries a description for `HelpBar`, so every state of an app has a
list of the actions it answers to. A palette that searches that list and runs the chosen
action makes every binding discoverable without a help screen.

**Proposal:** a `CommandPaletteState` reducer (query, filtered entries, selection) built
from a `KeyMap`'s bindings, and a `CommandPalette` widget. Choosing an entry produces the
same message or command the key would have.

**Decided (2026-12-20):** model-owned, as every other reducer: the app keeps the state,
binds the key that opens it and draws it in `View`. No framework overlay.

**Landed (Unreleased):** `CommandPaletteState.From(keys)` lists the bindings registered with a
`KeyBinding` that are enabled and have a description, in registration order; the query's words
must each appear in the description or key label, and matches keep their order rather than
being ranked, so the list does not reshuffle while typing. `KeyMap.Actions` pairs each binding
with the command its key runs, built only when read; a handler that takes the `KeyMsg` gets one
made from the binding's first pattern. The `CommandPalette` widget draws the query and the rows.

### Later

Ideas weighed on 2026-12-20 alongside items 40–42 and parked. Each would be its own item
when picked up.

- **Preview tool.** Render a `View` function for a few sample models at several sizes,
  side by side, redrawn on change; export a frame to SVG or HTML for README screenshots.
  The Gallery, generalised to the app's own screens.
- **`dotnet new` templates.** An app (`Model`, `KeyMap`, `HelpBar`, a test project) and a
  component. The first fifty lines are where item 39 found most of the ceremony.
  *Partly landed:* `ConsoleForge.Templates` ships the app template (`consoleforge`, with
  `--inline`); the test project and the component template remain.
- **Roslyn analyzers.** A widget stored in the model, `Console.Write` anywhere, a model
  mutated in place, side effects in `Render`, a focusable with no `FocusKey` in an app that
  keeps a `FocusState` — each with a code fix where one exists.
- **More widgets.** `Select` (dropdown), `RadioGroup`, scroll bars on scrollable
  containers, toasts, a menu bar — each a pure reducer plus a widget, as `ListState` is. (`Tree` landed; follow-ups below.)
- **Tree, the rest.** `Tree` and `TreeState` leave out, for now: type-to-filter (a filter changes which
  rows exist, so it wants the model to rebuild the roots; a helper that prunes a tree to the matching
  nodes and their ancestors would be a pure function over `TreeNode`); the mouse (a click to select, a
  click on the glyph to toggle; `ListState.HandleMouse` is the model for it, `Table` has none); sideways scrolling for a node
  deeper than the region is wide; multi-select; `*` to open every loaded node under the selection;
  and a Kiln-style plan viewer, which wants a tree whose rows have columns rather than one detail.
  `TreeNode.Find` and `WithChildren` walk the loaded nodes, so a tree of a million loaded nodes pays
  a walk per delivery; an id-to-path index kept beside the roots would fix that if it ever matters.
- **Popup, the rest.** `Popup` leaves out, for now: `ITextLocator` on `TextInput`, for a one-line completion; reporting which side the
  popup took, so a list could reverse its order when it opens above the cursor; a filtered-list
  helper in `CommandPaletteState`'s style (query in, ranked words out) so the Gallery's `CompleteAt`
  need not be rewritten per app; and a `Tooltip` that opens after a delay. The anchor must be a
  keyed `IFocusable` today; a widget with no focus key cannot be anchored to. A popup inside a
  `Container` is bounded by that container's region, not the screen — put it in the top layer.
- **Text and list follow-ups (Kiln).** A scrollable read-only text viewer (a word-wrapped
  `TextBlock` inside a scrolled region needs the wrapped line count to bound the scroll, so a
  `TextViewState` over `TextUtils.WrapWords` is the shape); a `TextBlock` word wrap that breaks
  at hyphens and tabs (only `' '` breaks today); a wheel that scrolls a `ListState`'s offset
  without moving the selection; mouse reducers for `Tree` (click, glyph toggle) and `Table`;
  the Gallery's completion popup choosing by click.
- **Form helpers.** Label-and-field rows, a validation message per field, and submit
  wiring over `FocusState` and `Button`.
- **Mouse.** Drag, hover messages, and selecting text in a `TextArea` with the mouse.
- **Vim, the rest.** `VimState` still leaves out, on purpose: named registers (`"a`–`"z`) and the
  system-clipboard registers `"+` and `"*`; macros (`q`, `@`); `~`, `gu`, `gU`, `g~`; marks; Visual block
  (Ctrl+V); `:s` and `:g`, and ranges (`:'<,'>`, `:5,10`), which want regular expressions; operators
  with a search (`d/foo`); sentence and tag objects (`is`, `it`); `%` and the bracket objects looking at
  strings and comments; word objects crossing lines; Visual `iw` and `ip` growing backwards; and a
  command-line history. The reducer shape allows each: registers are a dictionary, a macro is a recorded
  key list like `LastChange.Typed`. *Landed (see Fixed):* text objects, `.`, counts on inserts and `/`, `p`
  over a Visual selection, `%`, `{`, `}`, paging and `H M L`, `AutoIndent` and `ExpandTab`.
- **Block cursor drawn by the widget.** `VimState.CursorShape` is a hint the app hands to
  `TextArea.CursorShape`, which sends DECSCUSR; a terminal that ignores it shows its own cursor in
  Normal mode. A reverse-video cell drawn by `TextArea` itself would not depend on the terminal.

### Correctness

### 32. `TextUtils.VisualWidth` doesn't cluster graphemes (ZWJ sequences, emoji modifiers, regional-indicator pairs)

`TextUtils.VisualWidth` and `WidthWalker` measure three kinds of emoji cluster one
codepoint at a time, where a terminal with grapheme clustering draws each as a single
2-column cell. The frame diff trusts its own model of the screen, so everything after
the cluster sits where the renderer does not think it is, and nothing repairs it. A row
measured wider than it draws also leaves its last cells unwritten: the theme's colours
stop short of the right edge, and those cells show the terminal's default style.

Found by the differential tests against libghostty-vt 1.0.2, which run with mode 2027
(grapheme clustering) on, Ghostty's own default. Row width in columns, rendered as a
`TextBlock` in a 30-column row:

| Case | Text | ConsoleForge | ghostty, 2027 on | Effect |
|---|---|---|---|---|
| ZWJ sequence | `👨‍👩‍👧 family` | 13 (emoji 6) | 9 (emoji 2) | drawn row ends 4 columns early, last 4 cells unstyled |
| Emoji modifier | `👍🏽 thumbs` | 11 (emoji 4) | 9 (emoji 2) | drawn row ends 2 columns early, last 2 cells unstyled |
| Regional-indicator pair | `🇯🇵 flag` | 7 (flag 2) | 7 (flag 2) | same width, but two 1-column cells where ghostty has one 2-column cell |

The flag lines up today only because each regional indicator happens to be 1 column;
the frame diff can still repaint half of it. VS16 emoji and combining marks already
cluster, and agree with ghostty. `width/zwj`, `width/skin-tone` and `width/flag` in
`tests/ConsoleForge.Tests/Testing/Ghostty/DifferentialExpectations.cs` are allowlisted
against this item, and each fails once it agrees, so a fix has to remove its entry.

**Fixed in 0.5.1:** not by teaching `WidthWalker` the three joins, as proposed, but by
replacing it. Text is now measured a .NET extended grapheme cluster at a time
(`StringInfo.GetNextTextElementLength` on a span, allocation-free), and each cluster is
one cell by ghostty's own rule (`graphemeWidthEffect`): the first code point's width, made
2 by anything after it that takes room (a spacing mark, a ZWJ-joined pictograph, an emoji
modifier), and never more than 2; VS16 makes it 2 and VS15 makes it 1, but only straight
after a code point listed in emoji-variation-sequences.txt (Unicode 18.0.0, the version
libghostty-vt 1.0.2 builds from; `tools/unicode/emoji-vs-bases.py` generates the table);
a regional indicator is 2 alone or paired. One copy of that rule,
`TextUtils.NextCluster`, serves `VisualWidth`, truncation, padding, wrapping and
`RenderContext.Write`'s general path, which had kept its own copy of the zero-width and
VS16 handling. Proposed joins covered three cases; segmentation also fixed keycaps
(`1️⃣` measured 1, draws 2), a lone indicator (1 against 2), Hangul jamo (4 against 2)
and spacing-mark scripts' cell structure (Thai, Tamil, Devanagari `कि`). The width
corpus in `DifferentialCases` grew to cover each; the three allowlist entries are gone.
Selectors now follow ghostty too: `⌚︎` is 1 (was 2), `a️`/`é️` 1 (`é️` was 2), and a
selector after a selector is ignored. **Still open**, both segmentation differences in
.NET's `StringInfo`, present in .NET 8 (Unicode 15.0) and still in .NET 10 (checked on
10.0.15): it lacks the Indic conjunct rule (GB9c), so `क्षि` is
two cells to ConsoleForge and one to ghostty — allowlisted as `width/devanagari-conjunct`;
and it joins an emoji modifier to any base, where ghostty joins it only to an emoji
(`a🏽` measures 2, draws 3; `🇯🏽` 2 against 4) — not in the corpus. A terminal without clustering draws these clusters wider
than measured; that is the trade mode 2027 makes, and the only mode ConsoleForge's model
targets.

**Both gaps fixed in 0.6.1**, over .NET's segmentation rather than in place of it.
`GraphemeTailoring` corrects `StringInfo`'s cluster at exactly the two places it differs
from libghostty-vt, whose uucode segments by Unicode 18 and tailors one rule on purpose:
a skin-tone modifier is split off unless the code point before it is an
`Emoji_Modifier_Base` (uucode follows UTS #51, not UAX #29's Extend), and a cluster ending
`InCB=Linker InCB=Extend*` is joined to a following `InCB=Consonant` cluster (GB9c in its
Unicode 18 form, which no longer needs a consonant before the virama). Modifiers count as
InCB=Extend in the data but not to uucode, so one between virama and consonant breaks the
conjunct. Tables come from the uucode 0.2.0 UCD via `tools/unicode/grapheme-tailoring.py`.
`VirtualScreen` had its own `StringInfo` call deciding what joins a cell; it now asks
`TextUtils.NextCluster`, so the test terminal and the measurement share one rule. The
width corpus gained 21 cases (conjunct chains, a lone virama, ZWJ/ZWNJ/mark/modifier after
a virama, Bengali, Myanmar, a GCB=Other linker, modifiers after a letter, an indicator, a
non-base pictograph, a mark, another modifier); 16 of them failed against the old rule, and
`width/devanagari-conjunct` left the allowlist. Tier 3, `TextWidth` and `RenderTwenty*`,
before in a worktree at the parent commit, then after, back to back: allocations
byte-identical. The first version put CJK through a binary search (a range check for the
lone-virama fast path spanned it) and cost `VisualWidth_NonAscii` +28%; with the linkers
spelled out it is 382 → 424 ns, inside this machine's cross-run noise, which moved the
ASCII-only `RenderTwentyWidgets_Cold`, unreachable by the change, by +16%.
`VisualWidth_Clusters` 564 → 669 ns and the new `VisualWidth_Indic` 654 → 874 ns are the
real price of the extra checks on multi-char clusters.

### Platform

### 33. Target .NET 10

The library, tests, benchmarks and Gallery target `net8.0`, whose support ended in
November 2026. .NET 10 is the current LTS (supported to November 2028).

**Proposal:** retarget to `net10.0` alone, as 0.6.0 marked **Breaking**. Multi-targeting
`net8.0;net10.0` doubles the test matrix, ghostty differential runs included, and can
split width expectations by target, which is worth it only for consumers held on .NET 8.
`ConsoleForge.SourceGen` stays `netstandard2.0`, as Roslyn requires.

- CI `setup-dotnet` to `10.x`; the devbox needs the 10.0 runtime (it has the 11 SDK and
  the 8.0 runtime), and its Dockerfile should carry it.
- `AGENTS.md` says "Target net8.0"; update it.
- Tier 3 before and after: a runtime change moves every timing.
- Re-check item 32's open gaps. Grapheme segmentation comes from the runtime's
  `StringInfo`; if .NET 10 follows Unicode 15.1 or later, it has the Indic conjunct rule
  (GB9c) and `width/devanagari-conjunct` starts failing, which means delete it. Verify
  the runtime's Unicode version first rather than assume it.

**Fixed in 0.6.0:** everything but `ConsoleForge.SourceGen` targets `net10.0`; CI,
the publish and docs workflows set up `10.x`, and `AGENTS.md` says net10.0. Two findings:

- .NET 10.0.15's `StringInfo` segments as .NET 8's did: `क्षि` is still two clusters and
  an emoji modifier still joins any base, so both gaps under item 32 stay open and
  `width/devanagari-conjunct` stays allowlisted. The all-BMP fast-path test passes
  unchanged on .NET 10.
- .NET 10 audits transitive packages by default and flagged `Microsoft.Build.Tasks.Git`
  8.0.0 (GHSA-23fw-v26w-5fgq) under `Microsoft.SourceLink.GitHub` 8.0.0. The reference is
  removed: the SDK builds Source Link in, and the package still carries the repository
  commit and the PDB's GitHub source map.

Tier 3, full job, run back to back with nothing else running (Render, TextWidth,
FramePath, CmdDispatch; 23 benchmarks): allocations byte-identical on every one. Times
mostly drop — `Frame_ViaRenderer` 17.5 → 15.7 µs, `RenderTwentyNonAsciiWidgets_WarmSteady`
47.3 → 39.9 µs, `VisualWidth_Ascii` 42.2 → 28.9 ns. `RenderBorderBox` read +13% warm and
+23% cold, but a second back-to-back pair gave 25.5 → 25.4 µs and 37.3 → 39.1 µs: noise.

## Fixed (for the record)

What each gap turned out to be, and what shipped.

| Version | Fix |
|---------|-----|
| 0.3.1 | Hardware cursor stayed hidden after quit — `SetCursorVisible` wrote to the render buffer (never flushed on the quit path); `Dispose` now re-shows the cursor **after** leaving the alternate screen (VTE/tmux fold cursor visibility into the private-mode save). |
| 0.3.1 | SourceGen referenced Roslyn 5.3 — failed to load (CS9057) on every stable SDK. Retargeted to 4.4.0; generators should reference the **oldest** Roslyn they need. |
| 0.3.2 | SourceGen couldn't resolve framework message types (`KeyMsg`, `WindowResizeMsg`) — `GetSymbolsWithName` sees source declarations only. Now: parameter-type inference + `ConsoleForge.Core`/`Widgets` metadata fallback. |
| 0.3.2 | `Cmd.Batch` was a `Task.WhenAll` barrier (spinner ticks waited on fetches) and **nested batches were silently dropped** by the event loop. Batch now resolves to `BatchDispatchMsg`; the loop dispatches children independently — messages stream in as they complete, and nesting unfolds correctly. |
| 0.3.2 | `DispatchCmd` executed every async command **twice** (the synchronous fast-path check invoked it, then the slow path re-invoked it via `CmdDispatcher`). The slow path now awaits the already-started task. |
| 0.4.0 | Text editing lived nowhere reusable: `TextInput` was render-only, so every consumer re-implemented append/backspace in its own `Update`. `bubbles` solves this with a nested component owning its own update loop, which the Elm architecture has no room for; the Elm-native answer is a pure reducer. `ConsoleForge.Core.TextInputState` is that — `Value`, `Cursor`, and `HandleKey(KeyMsg)`. Movement and deletion work in grapheme clusters, so an emoji or combining mark moves as one unit rather than leaving half a surrogate pair, and the cursor re-normalises on every `with`, so no copy lands mid-cluster. Adds word jumps (`Ctrl+←/→`, `Ctrl+W`), line jumps (`Home`/`End`, `Ctrl+A`/`Ctrl+E`), kill-to-edge (`Ctrl+U`/`Ctrl+K`) and `Insert`. `TextInput.Update` delegates to it, so widget and reducer cannot drift — and the widget picked up all of the above for free. `TextAreaState` and `ListState` carry on as item 8. |
| 0.4.0 | Three input mechanisms coexisted: model `Update` + `KeyMap`, imperative `OnKeyEvent(KeyMsg, Action<IMsg>)` callbacks with framework-held focus, and reducers. The imperative path worked against the Elm loop — messages left through a side channel and focus state sat outside the model. `OnKeyEvent` is gone; `IFocusable` is now `(IFocusable Next, ICmd? Cmd) Update(KeyMsg key)`. `IFocusable.HasFocus` is `init`-only across the interface and all five focusable widgets, so a widget's focus can no longer be mutated after construction — it was a settable property on records, where the mutation also participated in equality. Every assignment in the repository was already an object initializer or a `with`, so only two test sites moved. Focus *ownership* was a separate gap, closed by the focus-ownership row below. |
| 0.4.0 | Focus was framework state the model mirrored. `App._focusIndex` was the source of truth, computed by walking the tree depth-first on every Tab press and pushed in as `FocusIndexChangedMsg` — a message with no consumers, which the Gallery explicitly discarded because a flat index conflicted with its own two-pane focus and caused double-presses. The index was positional too, so a tree that changed shape between frames re-pointed it at a different widget. All of it is gone: Tab reaches the model as an ordinary `KeyMsg`, which is where every application already handled it. What the framework kept is what only it can do — hit-testing a click against the rendered frame — now reported as `FocusRequestedMsg` carrying the clicked widget's `FocusKey`, an optional identity the application assigns. Null means not click-focusable, so nothing changes for an application that does not opt in. `FocusManager` keeps the traversal helpers, re-shaped to keys, for a model that wants generic Tab order. |
| 0.4.0 | Character widths came from hand-written ranges that called the whole `U+1F300`–`U+1FAFF` block 2 columns wide. Many pictographs there have default *text* presentation and East_Asian_Width `N`, so terminals draw them in one column (`U+1F39E` FILM FRAMES among them), and combining marks / ZWJ / variation selectors were counted as 1 rather than 0. Every glyph after one drifted a column, and since the frame diff trusts its own model of the screen it never repaired it. Table is now generated from the UCD; `WidthWalker` applies the `U+FE0F` promotion that a single rune can't express. |
| 0.4.0 | The frame diff skipped its comparison entirely for cells holding `null` — i.e. every cell no widget wrote, which is most of the screen — and re-emitted them each frame. A 300-key burst emitted 27403 characters against 27435 for a full repaint, so "only changed cells are emitted" was close to false. `null` now compares as the themed default cell, and a cell whose previous content was a sentinel always repaints, because what the terminal shows there isn't derivable from the buffer. |
| 0.4.0 | Fixing the above made a theme switch skip untouched cells and strand the old background on screen. `Reset` now drops the previous buffer when the theme or colour profile changes, comparing themes by value so an equal-but-distinct instance per frame doesn't force a full repaint. |
| 0.4.0 | The event loop rendered synchronously inside `ProcessMsg`, so every message paid for `View` + layout + render + diff + a blocking terminal write. Key auto-repeat outruns a frame, so holding an arrow key queued a redraw per row: scrolling lagged and the selection appeared to skip. Each pass now drains what's already queued and draws once — the same 300-key burst went from 302 frames to 3, with all 300 events applied — rate-limited to the frame budget with the FPS timer as the backstop. |
| 0.4.0 | `Container` called `RegisterWidget` for a widget `TryReuseWidget` had already registered, so every cache hit took two slots in the frame's widget map. |
| 0.4.0 | `ImageWidget` rebuilt its Kitty payload every render, hashing and base64-encoding the whole image each frame to produce a value the diff then used to decide nothing had changed. The encoding is now cached against the byte array's identity, held weakly. |
| 0.4.0 | The widget render cache switched itself off after the first composite of each frame: `RegisterWidget` lazily allocated its buffer by *stealing* `_prevWidgets` and nulling it, and `TryReuseWidget` bails when that is null — so every widget after the first missed and re-rendered. The two maps now ping-pong in `Reset`, which keeps the previous frame readable all frame and still allocates nothing in steady state. A frame where nothing changed went from 192.8 µs / 131 KB to 22.4 µs / 6.5 KB. Invisible in output — a re-render produces identical cells — so it needed benchmarks and cache-level tests to see at all. |
| 0.4.0 | Pixel graphics outlived the application. Images are not cells, so leaving the alternate screen need not remove them, and under tmux the payloads are passed through to the outer terminal — whose screen tmux does not model and will never repaint over. Quitting therefore left artwork on the shell prompt. The teardown path now deletes every placement it drew, before the terminal goes away, and treats the write as best-effort so it cannot mask whatever caused the shutdown. |
| 0.4.0 | Placed images flickered. A placement whose region and content were unchanged was renewed every frame, and Kitty's place command *adds* a placement unless given an id that already exists — so every visible image grew a stack of identical placements at the frame rate and the terminal recomposited the pile. Placements now carry an id derived from their region, making a renewal a replacement. Deletes name that id too, so the same artwork appearing twice on screen — one show in two shelves — can lose one copy without blanking the other. Outside tmux the renewal is skipped entirely: nothing moves an already-placed image there, and the renewal only ever existed for tmux's re-render drift. |
| 0.4.0 | `LayoutEngine` and `Container.Render` disagreed about where an overflowing child goes. The layout pass scaled oversized children back to fit; the render pass placed them at full size and let the region clip. Everything after the first overflowing child then drew somewhere other than where focus and hit-testing believed it was — measured at an 8-row gap for a three-child stack — so a screen holding more content than rows, which is ordinary, came out scrambled with text left behind on navigation. Both paths clamp now; only the throw differs, since the layout pass has already raised it and doing so again at render turns a drawable frame into a crash. Surfaced by a PlexTui home screen with more shelves than fit. |
| 0.4.0 | Images could not move. `RenderContext` paired raw-escape regions across frames by `Region`, so a scrolling row — every region changing every frame — never matched, and each visible image was deleted and re-transmitted in full every frame: measured at three full uploads per frame for a three-card row. The region-keyed cleanup also missed a payload whose slot was taken over by another, stranding a copy of it on screen, since a graphics protocol places an image *in addition to* its existing placements. Payloads are now tracked across frames by `ContentHash` identity: present last frame means re-place, new means upload, moved means delete the old position first. Found by de-risking the PlexTui poster shelf before building it. |
| 0.4.0 | Making images movable left one path unfixed: a payload that moved was re-placed through `Refresh`, which returns null outside tmux — correctly, since a payload that stayed put needs nothing and renewing one every frame is what made artwork flicker. But the frame builder had already deleted the placement at the region the payload just left, so outside tmux a scrolling shelf deleted each image and placed nothing, and the artwork simply vanished. Motion and renewal are now distinct operations: `IRawEscapePayload.Place` re-places a payload that moved — mandatory, and cheap, since Kitty separates transmit from place — while `Refresh` keeps the narrower job of renewing a *stationary* placement against tmux's cursor drift. The bug was invisible to anyone running the suite inside tmux, where the renewal happened to cover the moved case, which is the more useful half of the lesson: `KittyPayload` read `TMUX` from the ambient environment, so the test suite's result depended on the developer's terminal. tmux is now a declared capability (`TerminalCapabilities.InsideTmux`, filled by `Detect()`), tests state the mode instead of inheriting it, and a CI workflow runs the suite on every push and pull request — previously the only job running tests fired on a `v*.*.*` tag, so a branch could carry a failing test to the edge of a release. |
| 0.4.0 | `SizeConstraint.Auto` resolved as flex weight 1 — an Auto child took an equal share of free space instead of shrinking to fit, so `TextBlock` and `Spinner`, which default to Auto on both axes, filled their container. Widgets now report a content size through the new `IMeasurable`, implemented by `TextBlock`, `Spinner`, `Container`, `BorderBox` and `ZStack`; anything not implementing it keeps the old behaviour, so no third-party layout moved. Min/Max fold over the measurement (`Max(10, Auto)` is content capped at 10). Prerequisite: `LayoutEngine` and `Container.Render` carried separate copies of the constraint arithmetic and would have disagreed about where Auto children go, so both now share `LayoutSolver`. Overflow of *measured* children clamps rather than throwing — running out of room for text is ordinary; an impossible all-`Fixed` layout still throws. |
| 0.4.0 | Documentation drift: README called the entry point `Program.Run` (it is `App.Run`), typed `Subscriptions()` as `IEnumerable` where the interface requires `IReadOnlyList`, omitted `KeyPattern.WithShift`, and never mentioned `ImageWidget` or Kitty graphics. `SizeConstraint.Auto` claimed to shrink to content in both README and XML docs while resolving as flex weight 1; both now state the real behaviour and point at item 1. `TextArea` carried a `<see cref="OnKeyEvent"/>` to a member deleted in this version, which Doxygen published. `TextInputChangedMsg` and `CheckboxToggledMsg` documented a dispatch that no longer happens; both are now `[Obsolete]`. |
| 0.4.0 | `TextArea` re-implemented cursor movement and editing in its own `Update` and `List` clamped selection itself, so anyone wanting a filter box or a selectable list without taking the widget rewrote both. `ConsoleForge.Core.TextAreaState` and `ConsoleForge.Core.ListState` are the reducers; both widgets delegate, as `TextInput` does, so widget and reducer cannot drift. `TextAreaState` owns only what crosses lines — Up/Down, Enter, and the joins at either edge — and hands every single-line key to `TextInputState`, which is how `TextArea` picked up word jumps, kill-to-edge and `Ctrl+A`/`Ctrl+E` for free, and how its cursor stopped stepping in UTF-16 units and splitting emoji in half. `ListState` holds the item *count* rather than the items, so it serves an array, a filtered view or virtualised pages alike. Its one real design question was where the viewport height lives: it is a layout result, so a state that took it per call could never maintain scroll on its own and could not express paging at all. Putting `ViewportHeight` in the state makes "the selection is visible" an invariant again — reconciled by the same function every constructor and every `init` accessor funnels through, so no `with` in any order can produce a selection outside the list or an offset that hides it. `List` still cannot use that half: a widget learns its region only at render time, so it constructs the state with no viewport and leaves `ScrollOffset` to the model, which is the gap the viewport-plumbing item now carries. `TextAreaChangedMsg` and `ListSelectionChangedMsg` went `[Obsolete]` alongside, having documented a dispatch that stopped happening when widgets stopped emitting messages; the Gallery's `case ListSelectionChangedMsg` arm was dead code and is gone. |
| 0.4.0 | `Modal.ShowBackdrop` documented itself as "a dark overlay" that "replaces background content" — two readings at once, and everyone takes the first, which is a translucent tint. It is a paint-over: the backdrop fills the modal's entire region with spaces, so the cells beneath are erased, not dimmed. The region is the trap. `Modal` defaults both size constraints to flex and `ZStack` hands every layer the full region, so the fill is normally the whole terminal — a backdrop over a `ZStack` blanks the application behind the dialog, which is what "the application disappeared" was. Both widgets now say so, `ZStack` gaining the general form of it: layers composite by painting, not blending, so a layer that fills its region hides every layer under it. `BackdropStyle`'s "faint text" was wrong too — the fill writes spaces, so only its background colour is visible and the default's `Faint` is inert. Behaviour unchanged, and one characterisation test now pins the erasure, which the existing ZStack test set up and then never asserted. The `BackdropStyle` dim stays unimplemented: restyling cells already in the buffer is a read-modify-write the render context does not offer, since `Write` replaces content and style together — a `RenderContext` capability question, and a feature rather than a correction. |
| 0.4.0 | `KeyPattern` could only name a `ConsoleKey`, so every printable binding silently assumed a US keyboard: `?` was `WithShift(Oem2)`, which is that glyph's position on that layout and nowhere else. `KeyMsg` already carried the character the terminal produced — layout applied by the OS long before the byte arrives — so the fix was to match on it. `KeyPattern.OfChar(char)` does, with `KeyMap.On(char, ...)` as the shorthand. Case-sensitive bindings (`n` vs `N`) fall out of the same ordinal comparison, and characters with no `ConsoleKey` mapping became bindable at all for the first time. Shift stays a wildcard, because it was already consumed producing the glyph and requiring it would restore the assumption being removed; Ctrl and Alt must be absent, since Ctrl+letter arrives as a control character and Alt+key is a separate binding that would otherwise match — the Alt path preserves `Character`. **Not additive, as the item claimed:** expressing "match the character, whatever key made it" meant `Key` became `ConsoleKey?`, so null is a wildcard as it already was for the modifiers. Construction is unchanged, but reading or deconstructing `.Key` now yields a nullable, and a pattern with no field set matches every key — a usable trailing catch-all, and a trap for a `default` struct reached by accident. The terminal layer needed nothing: printable keys never touch the escape parser, and the CSI/SS3 paths correctly report no character. |
| 0.4.0 | `Cmd.Debounce` and `Cmd.Throttle` held their state in the closure the factory returned, so they rate-limited only across re-dispatches of one stored instance — and `Update`, which is where you decide to debounce, builds a fresh command every call. The documented usage silently did nothing. Storing an instance was no way out: the captured `fn` varies per item (a different poster URL per row), and a mutable closure in the model breaks immutability. Both now take a key, and the window belongs to that key in the event loop, so re-dispatch supersedes the pending one however many instances were built. The latest `fn` wins, which is what makes a per-item closure safe. Suppressed calls now emit nothing: they used to resolve to a `RedrawMsg` sentinel the model had to discard, which repainted once per suppressed call. Windows are linked to the shutdown token, so none outlives the program. PlexTui's generation-counter-plus-`Cmd.Tick` workaround was the shape of the missing feature. |
| 0.5.0 | The pixel path was unmeasured and its tmux renewal untested (item 11). Only one motion test built `KittyInTmux`, so `Refresh` — the branch renewing a *stationary* image against tmux's cursor drift, whose unconditional version was 0.4.0's flicker bug — had nothing asserting it renews, or that it replaces rather than stacks. Four tests now pin it both ways: one `a=p` per image per frame in tmux, same placement id, no delete; nothing at all outside tmux. Each fails with `Refresh` returning null. Three benchmark classes cover what `AGENTS.md`'s policy never reached: `PixelShelfBenchmarks` (six Kitty posters through `Renderer`, steady / scrolling / one-new frames, in and out of tmux — Tier 2: 5.9 / 9.5 / 164 KB outside tmux, 10.2 / 13.6 / 245 KB inside), `PixelEncodeBenchmarks` (the `ConditionalWeakTable` hit: 24 ns / 40 B against 19.7 µs / 38 KB uncached for a 14 KB poster) and `PixelHalfBlockBenchmarks` (42 µs / 28 KB for an 18x9 card, 176 µs / 111 KB at 36x18). |
| 0.5.0 | A Kitty image uploaded on the frame it was meant to appear in (item 10), so under tmux — which forwards a large DCS-wrapped upload after the cells around it — a shelf's `░` placeholder showed for the gap. `Cmd.Preload(payload)` transmits a payload when its bytes arrive, through the new `IRawEscapePayload.Transmit` (Kitty: the `a=t` chunks `Encode` already started with, now factored out); `RenderContext` records it as held, and its first appearance costs one `a=p`. The event loop sends a synchronously-completing preload straight from `DispatchCmd`, before `ProcessMsg` marks the model dirty, so the upload precedes any frame showing the new model — the render timer's included. Deliberately best-effort: nothing is sent for a payload already on screen or already held, a held entry is consumed by its first appearance and dropped on resize, and before the first frame it is a no-op — each case falling back to today's full `Encode`. Priced as the item asked: opt-in, costs an application one line in the `Update` that receives the bytes, and the frame path gains one `HashSet` lookup per new payload. The effect on the tmux gap itself was reasoned about, not measured against a real tmux. |
| 0.5.0 | Input went through `Console.ReadKey`, which had already decoded the bytes, so escape sequences were rebuilt from its `KeyChar`s. That rebuild waited microseconds for the rest of a sequence (↑ split by SSH became Escape, `[`, `A`), could not see the Kitty keyboard protocol, and could not tell a terminal's reply from typing. Input is now raw characters from `poll`/`read` (Unix) or `ReadConsoleInputW` with VT input (Windows) into a pure `InputDecoder`, tested with strings, with the timeout as an input to it rather than a spin loop inside it. Windows should get SGR mouse, which the ReadKey loop could not receive (not yet tried on Windows); macOS stops overflowing a Linux-shaped `termios`. |
| 0.5.0 | Kitty graphics replies reached the model as keystrokes — `ESC _ G i=…;OK ESC \` became Alt+`_`, `Gi=…;OK`, Alt+`\` — and the place delete (`a=d`) and continuation chunks did not set `q=2`, so they were left to each terminal's habits. `Detect()` relied on environment variables while `BuildDetectProbe` sat unused: it could not be, as ReadKey could not read the answer, and the probe itself declared `f=32` for PNG bytes and set `q=1`, which suppresses the `OK` it asks for. Replies are now decoded and kept from the model, every command is quiet, and `Detect()` sends a well-formed probe bounded by a device attributes request, falling back to the environment only when the terminal cannot be asked or does not answer. |
| 0.5.0 | `f=100` declared PNG for whatever bytes it was handed (item 12). WezTerm sniffs the content, so PlexTui's JPEG artwork drew there; kitty and Ghostty decode only PNG under `f=100` and drew nothing, silently, because of `q=2`. Both proposals landed: `PngData` and `CreatePayload(byte[])` check the PNG signature and throw, naming the fix; and `RgbaImageData` goes to the Kitty path as zlib-compressed `f=32` (`o=z`, RFC 1950 via the BCL's `ZLibStream` — no new dependency), so an application decodes whatever it has. JPEG decoding stays out of the framework. |
| 0.5.0 | An image the terminal evicted was never sent again (item 13). The protocol says terminals delete older images past their quota (kitty: 320 MB per screen), preferring images without placements — preloaded ones. Uploads and placements now use `q=1`; `InputDecoder` already decoded the `ENOENT` reply, and it now reaches `App`, which tells `Renderer.ForgetRawPayload` so the next frame encodes the image in full. Bounded: an image whose upload was rejected (any non-`ENOENT` error) is never retried, and recoveries stop after three per image. Tier 1 tests count uploads through `RenderContext` and through `App`; Tier 3 not run (no NuGet access where it was written). Under tmux replies generally do not return, so nothing changes there. |
| 0.5.0 | `KeyMap` carried no help text, so applications kept a second hand-synced list for their help bar (item 2). `KeyBinding` (patterns + `HelpKey` + `HelpDescription` + `Enabled`) is now in `ConsoleForge.Core`, `KeyMap.On(KeyBinding, …)` registers it and lists it in `KeyMap.Bindings`, and `HelpBar` renders that list. Taken from `bubbles`' `key.WithHelp` + `help.Model` as the goal, not the mechanism: bubbles toggles a binding with `SetEnabled` on a pointer, here `Enabled` is an immutable property the model derives per state with `with`, and a map is built per state. Short help only; a multi-column full help can follow if wanted. |
| 0.5.0 | Components could not declare subscriptions (item 1): only the root's `IHasSubscriptions` was consulted, so pages fell back to self-re-arming `Cmd.Tick` chains that died when a modal swallowed a tick. The proposal's explicit-composition variant landed, shaped on Elm's `Sub.batch`/`Sub.map` and Elmish's `Sub.map "prefix"`: `Component.Subscriptions(prefix, child, map?)`, `Sub.Batch`, `Sub.Map`. The framework still asks only the root — it does not walk the model looking for components — so what runs stays the parent's decision and visible in one method. |
| 0.5.0 | A widget's viewport height never reached the model (item 9), so PlexTui hard-coded `ViewportRows = 20`, and the Gallery `viewportHeight: 12`. `RegionChangedMsg(FocusKey, Region)` landed as proposed: after each frame, a `RegionReporter` compares every keyed focusable's region with the last one reported and posts only what appeared, moved or resized — the push model of the web's `ResizeObserver`, keyed the way `FocusRequestedMsg` already is; Elm itself would pull with a `Browser.Dom.getElement` task, which suits a DOM the runtime does not own. Converges: an unchanged layout reports nothing, so a model that stores the height and re-renders gets no second message. |
| 0.5.1 | Text was measured a code point at a time where a terminal with grapheme clustering (mode 2027, Ghostty's default) draws a cluster as one cell (item 32), so a ZWJ sequence, skin-toned emoji, keycap or Hangul jamo run measured wider or narrower than drawn, the rest of its row sat where the frame diff did not think it was, and its last cells went unstyled. `TextUtils.NextCluster` segments with .NET and sizes each cluster by ghostty's rule, for measuring, wrapping and `RenderContext.Write` alike. Found by the differential tests against libghostty-vt 1.0.2, which also found the UTF-8 output and duplicate Kitty upload fixes that ship with it. Two .NET 8 segmentation gaps stay open under item 32. |
| 0.6.0 | A frame reached the terminal in several writes, so over SSH or under tmux the screen could show half of one (item 21). `AnsiTerminal` asks for synchronized output (mode 2026) with `DECRQM` on entering raw mode and, once the terminal says it can, `Renderer.Flush` holds each frame between `?2026h` and `?2026l`. The cursor's show and hide had bypassed the output buffer and reached the terminal ahead of the frame; they now go through it, inside the held frame. Checked against libghostty-vt, which answers `?2026;2$y`. |
| 0.6.0 | An app on host streams took its colour profile from this server's `COLORTERM` and `TERM` (item 20), so a server started from a truecolor terminal sent 24-bit colour to clients that could not show it. The terminal now states its profile (`ITerminal.ColorProfile`, set through `AnsiTerminalOptions.ColorProfile`, 16 colours when the host gives none), and `ColorProfiles.FromEnvironment` maps a client's reported variables. `samples/ConsoleForge.SocketServer` serves the Gallery over TCP with it. |
| 0.6.0 | ConsoleForge targeted `net8.0`, out of support since November 2026 (item 33). It targets `net10.0` now; the generator stays `netstandard2.0`. |
| 0.6.1 | An app on host streams outlived its client (item 34): input stopped, `App.Run` never returned, and a server leaked one app per disconnect. End of input or a failed write completes `ITerminal.Input`, the model gets `InputClosedMsg`, and the app ends once its commands have run, or after `App.InputClosedGrace`. |
| 0.6.1 | A client's window resize never reached an app served over a raw socket (item 20). `AnsiTerminalOptions.SizeQueryInterval` asks the terminal its size with `CSI 18 t` and sets mode 2048; a differing answer is a resize. |
| 0.6.1 | Two .NET segmentation gaps left text measured unlike ghostty draws it (item 32): an Indic conjunct (क्षि, 3 columns against 2) and a skin-tone modifier on a non-emoji (a🏽, 2 against 3). `GraphemeTailoring` corrects `StringInfo`'s clusters at both, from Unicode 18 tables. |
| 0.7.0 | A sentence with one bold word took a horizontal `Container` of `TextBlock`s, which wrapped each piece on its own (item 22). `TextBlock.Styled` takes a `StyledText` of styled spans and wraps it as one text, writing each line as runs of its spans; `List.StyledItems` and `Table.StyledRows` draw them per row, and `TextBlock.Wrap = false` cuts lines with an ellipsis. |
| 0.7.0 | A ConsoleForge program could only be a full-screen app (items 14, 15). `Viewport.Inline` draws a few rows under the prompt, sized to content or fixed, leaves the last frame in scrollback, and survives resizes on terminals that re-wrap rows and ones that cut them; `Cmd.Println` prints permanent lines above it. |
| 0.7.0 | A container with more `Auto` children than rows collapsed every child but the last to height 0, so ten one-row `TextBlock`s in four rows showed only the tenth (item 35). `LayoutSolver` now gives space out in order and clips what is left, as a single long `TextBlock` does. |
| 0.8.0 | Item 28, partly: sizes could only be exact, a flex share or content, so "a third of the width" took arithmetic by the caller. `SizeConstraint.Percent` and `Ratio` take a share of the container's whole extent in `LayoutSolver`. |
| 0.8.0 | Item 28, partly again: spacing between children took a spacer widget per gap, which `Auto` and scrolling then had to account for. `Container.Gap` is solved in `LayoutSolver`, so layout, render and `Measure` count it once; the gaps scroll with the content. `Justify` is still open. |
| 0.8.0 | An app could not open `$EDITOR`, `less` or a shell without reaching past `ITerminal` (item 16). `Cmd.Exec` hands the terminal to the process and takes it back, sending an `ExecResult` with the exit code or why it did not start. |
| 0.8.0 | Policies that apply to every message, such as confirming before a `Cmd.Quit` lands, were a case at the top of `Update` (item 19). `App.Run` takes an optional `filter` that passes, replaces or drops each message before `Update`, quit included. |
| 0.8.0 | An app could not tell that its terminal window had lost focus (item 18). `App.Run(..., enableFocusReporting: true)` enables mode 1004 and `InputDecoder` reads `CSI I` / `CSI O`; `TerminalFocusChangedMsg(bool Focused)` reaches `Update`. |
| 0.8.0 | Ctrl+Z either did nothing or stopped the app with the terminal still raw and on the alternate screen (item 17). `Cmd.Suspend()` restores the terminal, stops the process group, and takes the terminal back with a `ResumeMsg` after `fg`. |
| 0.8.0 | A cursor's shape could not be set (item 26): a text field could not show a bar while typing and a block while overwriting. `CursorDescriptor` has `Shape` and `Blink`, sent as DECSCUSR through `ITerminal.SetCursorShape` inside the frame's synchronized update, only when a visible cursor's shape differs from the last one sent, and taken back to the terminal's default on exit, after an exception, around `Cmd.Exec` and `Cmd.Suspend`, and in `AnsiTerminal.Dispose`. Checked against libghostty-vt's cursor style; its blink state is not bound, so blink is pinned by the bytes. `TextInput` and `TextArea` take `CursorShape` and `CursorBlink`. |
| 0.8.0 | A box sized to its content hung the app inside a scrolling container when its body fills the space on offer, such as a `List` (item 36): it measured 536,870,911 rows, and drawing its border did not finish. `LayoutSolver.DesiredSize` counts a flex child as nothing when the space is unlimited, as `Container.Measure` does along its own axis. |
| 0.8.0 | There was no way to set the system clipboard from a TUI except the terminal's own selection, which mouse mode takes away (item 27, partly). `Cmd.SetClipboard` writes it through the terminal with OSC 52, so it also reaches the client over SSH or host streams, and `Cmd.RequestClipboard` asks for it back as a `ClipboardMsg`, where the terminal allows. Copy and cut in the text reducers stay open. |
| 0.8.0 | Only a plain underline could be drawn, so an editor-style error squiggle was out of reach (item 25, partly). `Style.Underline(UnderlineStyle)` draws double, curly, dotted and dashed underlines with `SGR 4:n`, dropped to a plain underline below `Ansi256`. The underline colour stays open. |
| 0.8.0 | A focused input scrolled out of view still placed the terminal cursor, over another widget or at a negative position, which is a malformed `CSI H` (item 37). `SetCursorDescriptor` clips as `Write` does. The render cache now also compares the part of a widget in view: matching on region alone, it replayed the old cursor and cells after the scrolling container around it was resized. |
| 0.8.0 | An app had no way to animate smoothly without writing its own physics and timer logic (item 31). `Spring` is a pure damped-spring reducer in `ConsoleForge.Core`: `Step(dt)` uses the closed-form solution of the oscillator, so it is stable at any step length and splits exactly, and `IsSettled` lets the app drop its `Sub.Interval`. |
| 0.8.0 | A Kitty image that left the screen and came back was uploaded again, while the terminal still held its data from before and never had it freed: a shelf of posters scrolled back and forth sent every poster each time, and terminal memory grew until the terminal's own quota. `RenderContext` now keeps images that leave the screen in a set limited to 64 MiB of decoded pixels, places them on return, and frees the oldest past the limit with `a=d,d=I`, and all of them on exit, around `Cmd.Exec` and `Cmd.Suspend`, and on resize. Not inside tmux, where an evicted image cannot be detected. Tier 1 tests count uploads, placements and frees. |
| 0.8.0 | There was no supported way to trace a running program, since stdout belongs to the renderer (first part of item 30). `TraceLog.ToFile` sends `Trace` output to a file, one timestamped, flushed line at a time. The guard against writes to `Console.Out` is still open. |
| 0.9.0 | Item 28, last part: placing a fixed-size child at the end or centre of a container took an empty container as a spacer. `Container.Justify` — `Start`, `End`, `Center`, `SpaceBetween`, `SpaceAround` — is solved in `LayoutSolver`, so layout, hit-testing and render agree; flex children still take the leftover first. |
| 0.9.0 | Every `Update` branch without a command ended in `, null)` and every model wrote `Init() => null` (item 39, finding 1). `IModel.Update` returns `Step`, which converts from the old tuple and, through the optional `Model` base record, from the model itself; `Init` has a default. **Breaking** in the signature only. |
| 0.9.0 | A form spent a sixth of its lines on focus: a hand-kept order, a case per Tab key and per click, and `FocusKey`/`HasFocus` on every field (item 39, finding 2). `FocusState` takes the order from the view (`FocusOrderMsg`) and handles Tab, Shift+Tab and clicks; `FocusState.Bind` sets both properties through a new `IFocusable.WithFocus`. **Breaking** for custom focusable widgets. |
| 0.9.0 | Async loads needed three message types, request ids by hand and a try/catch, and `Init` could disagree with the initial model on the request (item 39, findings 3 and 4). `Loadable<T>` holds status, value, error and the latest request, and ignores stale replies; `Loading` with `Fetch` loads at start. |
| 0.9.0 | A widget could not be built from the reducer state the model keeps (item 39, finding 5). `TextInput`, `TextArea` and `List` take `TextInputState`, `TextAreaState` and `ListState`. |
| 0.9.0 | A `KeyMap` binding to `QuitMsg` never quit, as the README itself showed (item 39, finding 6). `KeyMap.On(key, ICmd)` and `KeyMap.Command(msg)` bind keys to commands, and the generator emits the `Command` line. |
| 0.9.0 | There was no button, so a submit control was a styled `TextBlock` that could take neither a click nor a key (item 39, finding 7). `Button` carries the message it sends, focuses on click and sizes to its label. |
| 0.9.0 | A spinner needed its own tick message, an interval and a subscription written by hand (item 39, finding 8). `Spinner.Ticks(key, running)` is the subscription, and `SpinnerTickMsg` the tick. |
| Unreleased | `Table` could not show more columns than fit: no horizontal scroll, no cell cursor, no reducer, and a column was fixed or flex, never sized to content (found building Kiln, a SQL Server TUI, whose results run to 20-100 columns). `TableState` is the reducer (rows are a `ListState`), `Table` takes `ColumnOffset` and `SelectedColumn`, and `TableColumn.Auto` measures only the rows in view. |
| Unreleased | An editor on `TextArea` could not offer Vim keys: modes, registers and half-typed commands are state, and a widget that owned them would be the stateful mini-program `AGENTS.md` rules out. `VimState` is a pure reducer over `TextAreaState`: Normal, Insert, Visual, Visual line, `:` and search modes, the core motions, `d c y > <` with counts, registers, put, `J`, `r`, and one undo step per command and per insert session, through the new `TextAreaState.BeginUndoGroup`/`EndUndoGroup`. `HandleKey` returns the next state, a clipboard `Cmd` (opt-in) and a `VimExCommand` for `:w :q :wq :x :q!` and unknown commands, so the app owns the file and the program. A motion on 3000 lines allocates 616 bytes and keeps the line list (pinned in `VimAllocationTests`). Follow-ups below. |
| Unreleased | `TextAreaState` and `TextInputState` had no undo or redo (found building Kiln, a SQL editor). Both now keep a bounded history inside the state record: `Undo()`, `Redo()`, `CanUndo`, `CanRedo`, `ClearHistory()`, `MaxUndo`, and Ctrl+Z, Ctrl+Y and Ctrl+Shift+Z in `HandleKey`. A step is the changed text only (found by diffing before and after, so no editing path needed touching), runs of typing, Backspace or Delete coalesce with no timers, and typing into 3000 lines allocates 224 bytes more than before (pinned in `UndoAllocationTests`). Replacing text with `with` or `Clear()` starts a new history. |
| Unreleased | A password field could not hide its text, and an editor could not show line numbers or breakpoint markers, so Kiln, a SQL Server TUI, drew both by hand (found building it). `TextInput.MaskChar` draws one mask per grapheme with the cursor, selection and scroll counted in mask columns, and the widget never emits a clipboard command; `TextArea.LineNumbers`, `GutterMarkers` (a line-index to `StyledText` map, plain data) and `GutterStyle` add a gutter that the text, scroll, cursor and selection work beside. Both are off by default and allocate nothing more. |
| Unreleased | `Table` was not focusable, so an app showing a grid had to work its viewport out from the window size and its own chrome (found building Kiln, a SQL Server TUI). `Table` implements `IFocusable`, opt-in through `FocusKey` as `List` is: a keyed table joins the Tab order, takes a click and gets a `RegionChangedMsg` for `TableState.WithViewport`; `Update(KeyMsg)` delegates to `TableState.HandleKey`. Keyless tables are unchanged, pinned by a 5,280-byte frame budget and by byte-identical Tier 3 allocations. Found on the way: `FocusManager.FindFocusableAt` returned a focusable without a key, which `App` ignores, so it shadowed the keyed widget beneath it; it now skips it. |
| Unreleased | A keyed widget inside `Tabs.Body` got no `RegionChangedMsg`, no Tab-order slot and no click focus (found building Kiln, a SQL Server TUI): `Tabs` rendered a body but was not an `ISingleBodyWidget`, so layout, `FocusManager` and `RegionReporter` never reached it. `Tabs` implements it and `ComputeBodyRegion` is the single source of the body rectangle for `Render` and layout. Checked the rest: only `BorderBox`, `Modal` and `Tabs` hold a single child widget. Steady frame 896 to 64 bytes (`AllocationBudgetTests`); cold frame allocates about 10 KB more (the cache now snapshots the `Tabs` composite), `TabsRenderBenchmarks` Cold 63 us to 67 us (inside the error), Warm 44 us to 14 us. |
| Unreleased | `VimState` left out what a SQL editor needs most: text objects (`ci(` across a multi-line `IN (` list, `di'`, `yi"`), `.`, `%` and `{` `}`, counts on inserts and searches, `p` over a selection, paging and `H M L`, and (found building Kiln) auto-indent, a Tab that types an indent, a Visual highlight that did not depend on the terminal cursor, and `>` and `J` over a range copying the document once per line. All in the reducer: text objects and `%` are span functions that read the line list in place (a lookup on 3000 lines allocates about 1.8 KB), `.` is `VimState.LastChange` held as data, and `VimState` owns the one scroll position (`ScrollRow`, fed by `WithViewport` from the keyed `TextArea`'s `RegionChangedMsg`). `TextAreaState.ReplaceLines` replaces a range as one edit. Follow-ups under "Vim, the rest". |
| Unreleased | An object explorer needs a tree, and ConsoleForge had none (found building Kiln, a SQL Server TUI: servers, databases, schemas, tables and columns, fetched as they are opened). `TreeNode` is the immutable data, `TreeState` the reducer (open ids, selected id, scroll, viewport; the Explorer and VS Code keys), `Tree` the widget. A node with `HasChildren` and no `Children` is lazy: opening it returns `TreeResult.LoadRequested`, the state shows a "loading…" row, and `TreeNode.WithChildren` plus `Loaded` finish it. The visible rows are flattened without entering a closed node and cached in the state, so a frame of 10,100 open rows allocates nothing and a key press 88 bytes (`TreeAllocationTests`); the render fuzz draws random outlines, and `TreeRenderBenchmarks` is the Tier 3 benchmark. Follow-ups under "Tree, the rest". |
| Unreleased | A SQL TUI redesigned around `BorderBox` (Kiln) hit three gaps: a title could not be styled apart from the border, sit on the right or share the bottom edge, so the app padded and painted its own; a `Modal` could only blank what was behind it, never dim it; and a fixed-size child could not be centred without a hand-made spacer. `BorderBox` gained `TitleRight`, `Footer`, `FooterRight`, their `Styled` twins, `TitleStyle` and `TitlePadding` (left text wins when an edge is short; no ellipsis exists in the framework); `Modal.Backdrop = ModalBackdrop.Dim` faints the cells beneath through an internal `RenderContext` path, with no `IRenderContext` change; `Center` centres a child. Opt-in and unchanged when off: the Tier 3 allocation of a titled `BorderBox` frame is identical (130,376 against 130,368 bytes cold, and 0 warm), and a `Modal` frame allocates 280 bytes less. Found by the fuzzer: a panel holding a dimmed modal was replayed from the cache with the dim of content that had since changed, so any render open around a dim is now registered as never served. |
| Unreleased | An editor could not offer autocomplete: nothing drew a list at a screen cell, and the app knows the text cursor in text coordinates, not screen ones (found building Kiln, a SQL editor). `Popup` draws a body over the layers beneath at an anchor cell, placed by one pure rule (`Popup.Place`: below, flipped above, shifted left, clamped, never over the anchor's row). It is anchored to a keyed widget by `AnchorKey`, resolved in `LayoutEngine` after the rest of the tree so it follows the widget in the same frame, and to a line and column by `AnchorText` through `ITextLocator`; `TextArea.CellOf` accounts for scroll, gutter, sideways scroll and wide characters, and a test pins it to where `Render` puts the cursor. No focus, pointer-opaque over its placed region only. A warm frame with a popup open allocates 320 bytes more than without (`PopupAllocationTests`). Found by the fuzzer: a stored panel around a keyed popup was replayed with the popup missing once its anchor appeared. Follow-ups under "Popup, the rest". |
| Unreleased | Three gaps from building Kiln. (1) `TextBlock` hard-wrapped mid-word: `WordWrap = true` breaks at spaces, drops the spaces at a break, keeps a first-row indent, and breaks a word wider than the line by character; `Render` and `Measure` share `TextUtils.WrapWords`, pinned by a property test over wide characters and ZWJ sequences, and the render fuzz covers it. (2) A `Tree` detail was one plain string capped at half the row, so a cost could not be coloured and a narrow row cut it (`121,3…`): `TreeNode.StyledDetail` carries spans, and the label now gives way first, down to `Tree.MinLabelWidth` (8), before the detail is cut. (3) A `List` in a `Popup` could not be clicked: `ListState.HandleMouse` and `RowAt` select the row under a press and move the selection with the wheel, from the region `RegionChangedMsg` reports (no widget takes a mouse event, so it is a reducer); a test pins that the popup's list is hit and reported ahead of the editor beneath it. |
| Unreleased | Selections and cursors were reverse video, which over syntax colours swaps every token's colour into the background and looks wrong (found building Kiln, a SQL IDE). `Theme` carries Vim-style backgrounds (`SelectionStyle`, `SearchMatchStyle`, `CurrentSearchMatchStyle`, `CursorLineStyle`, `SelectedRowStyle`, `SelectedRowInactiveStyle`, `SelectedCellStyle`) in every built-in theme, laid over each span's style so the foreground survives; `TextArea` takes `Highlights` and `CurrentHighlight` (search matches, found by binary search, drawn under the selection) and `HighlightCursorLine`; `List`, `Table`, `Tree` and `CommandPalette` draw their selected row, dimmer without focus, and `Table` a brighter cell, in the theme unless the app set a style. Under 256 colours everything falls back to reverse video. A frame with a match on every visible row of a 3,000-line document allocates 496 bytes, and matches below the viewport cost nothing (`AllocationBudgetTests`); the render fuzz draws matches, a current match and the cursor line, and found a match ending inside a flag glyph splitting it. |
| Unreleased | `Style` had no public way to say whether it was bold, reverse and so on, so Kiln's tests parsed SGR codes to check a highlight (found building Kiln, a SQL IDE). `IsBold`, `IsFaint`, `IsItalic`, `IsUnderline`, `UnderlineKind`, `IsStrikethrough`, `IsBlink` and `IsReverse` read the bits the struct already holds: no field, no allocation. |
| Unreleased | An app drawing its own rows (Kiln's result grid) could not get the highlight a `List` draws: the profile-aware fallback lived in an internal helper (found building Kiln, a SQL IDE). It moved to `Theme` as public `ResolveSelection`, `ResolveSearchMatch`, `ResolveCurrentSearchMatch`, `ResolveCursorLine`, `ResolveSelectedRow` and `ResolveSelectedCell`, taking a `ColorProfile`; the widgets call them, so there is still one copy. `IRenderContext` already exposes `Theme` and `ColorProfile`, so no interface changed. |
| Unreleased | Once an unset `List.SelectedItemStyle` meant "use the theme", a list could not show nothing marked (found building Kiln, a SQL IDE). `SelectedIndex = -1` now means no row in `List`, `ListState` (with `HasSelection`) and `TableState`, as it did in `Table`, whose special case for the first Down went away since the reducer does it. **Breaking**: a negative index used to clamp to 0. The Gallery's list opens with nothing marked. |
| Unreleased | A text area could draw search matches but no range in a style of the app's own, so a debugger's current statement could not be shown under the find matches (found building Kiln, a SQL IDE). `TextArea.Marks` takes `TextMark(Row, StartCol, EndCol, Style)`, with `TextMark.ToEnd` to fill to the edge: the same ordered, binary-searched contract as `Highlights`, drawn under matches and selection, over the cursor line. Below 256 colours a background-only mark is reverse video (`Theme.ResolveMark`). 100,000 marks with three rows on screen: 47 reads and 216 bytes a frame, pinned in `AllocationBudgetTests`; the render fuzz draws marks over matches and selections. The Gallery's editor marks a statement. |
| Unreleased | In the dark themes an unfocused widget's row was all but the cursor line (Dark `#2A2A2A` against `#262626`; Tokyo Night identical, Monokai fainter), so a list beside an editor read as a cursor line (found building Kiln, a SQL IDE). All seven built-in themes, both sides of Adaptive, are retuned into a ladder, and `ThemeTests` holds each to WCAG contrast floors: cursor line 1.05 from the page, 1.08 per step to the inactive and active rows, 1.15 to the cell, the selection 1.08 from the active row, and text 4.5:1 on all of them. |
| Unreleased | A command without a key was cut short in the palette, and blank on a wide window (found building Kiln, a SQL IDE, where Vim mode leaves several commands without one): the room for its text was measured from the screen's edge, not the palette's. Every test drew the palette at column 0; one now draws it elsewhere. |
| Unreleased | After Tab typed four spaces, Backspace took back one (found building Kiln, a SQL IDE). `TextAreaState.InsertTab(tabWidth)` and `Backspace(tabWidth)` move by tab stops, and `VimState` uses them in Insert mode while `ExpandTab` is on and `IndentUnit` is spaces. |
