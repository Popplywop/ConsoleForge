using System.Collections.Concurrent;
using System.Text;
using ConsoleForge.Core;
using ConsoleForge.Terminal;

namespace ConsoleForge.Testing.Ghostty;

/// <summary>
/// Input as a real terminal sends it. Ghostty's own key and mouse encoders turn a key press
/// or a click into bytes under the modes ConsoleForge set on it (the Kitty keyboard flags
/// raw mode pushes, the mouse tracking <see cref="ITerminal.EnableMouse"/> asks for), and
/// those bytes go through the input pipe into the production <c>InputDecoder</c>. The
/// decoder's own tests feed it sequences written by hand; these feed it what a terminal
/// actually emits.
/// </summary>
public sealed class GhosttyInputTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    /// <summary>A terminal in raw mode, as App.Run leaves it, with its events collected.</summary>
    private sealed class Session : IDisposable
    {
        private readonly BlockingCollection<InputEvent> _events = new();

        public GhosttyTerminal Terminal { get; }

        public Session(bool kittyKeyboard = true, MouseMode? mouse = null)
        {
            Terminal = new GhosttyTerminal(40, 10, kittyKeyboard: kittyKeyboard);
            Terminal.Input.Subscribe(_events.Add);
            Terminal.EnterRawMode();
            if (mouse is { } mode) Terminal.EnableMouse(mode);
            Terminal.Flush();
        }

        public InputEvent Next(string sent)
        {
            Assert.True(_events.TryTake(out var ev, (int)Patience.TotalMilliseconds, TestContext.Current.CancellationToken),
                $"no input event for {Escape(sent)}");
            return ev!;
        }

        public void Dispose() => Terminal.Dispose();
    }

    private static string Escape(string s) => s.Replace("\x1b", "ESC");

    private static string Escape(byte[] bytes) => Escape(Encoding.UTF8.GetString(bytes));

    // ── Keys ──────────────────────────────────────────────────────────────────

    private sealed record KeyCase(
        GhosttyKey Key, GhosttyMods Mods, string? Text, char Unshifted, ConsoleKey Expected, char? Character,
        bool Shift = false, bool Alt = false, bool Ctrl = false);

    private static readonly Dictionary<string, KeyCase> Keys = new()
    {
        ["a"]           = new(GhosttyKey.A, 0, "a", 'a', ConsoleKey.A, 'a'),
        ["shift+a"]     = new(GhosttyKey.A, GhosttyMods.Shift, "A", 'a', ConsoleKey.A, 'A', Shift: true),
        ["ctrl+c"]      = new(GhosttyKey.C, GhosttyMods.Ctrl, null, 'c', ConsoleKey.C, '\x03', Ctrl: true),
        ["alt+x"]       = new(GhosttyKey.X, GhosttyMods.Alt, "x", 'x', ConsoleKey.X, 'x', Alt: true),
        ["1"]           = new(GhosttyKey.Digit1, 0, "1", '1', ConsoleKey.D1, '1'),
        ["é"]           = new(GhosttyKey.Q, 0, "é", 'q', 0, 'é'),
        ["space"]       = new(GhosttyKey.Space, 0, " ", ' ', ConsoleKey.Spacebar, ' '),
        ["enter"]       = new(GhosttyKey.Enter, 0, null, '\0', ConsoleKey.Enter, null),
        ["shift+enter"] = new(GhosttyKey.Enter, GhosttyMods.Shift, null, '\0', ConsoleKey.Enter, null, Shift: true),
        ["ctrl+enter"]  = new(GhosttyKey.Enter, GhosttyMods.Ctrl, null, '\0', ConsoleKey.Enter, null, Ctrl: true),
        ["tab"]         = new(GhosttyKey.Tab, 0, null, '\0', ConsoleKey.Tab, null),
        ["shift+tab"]   = new(GhosttyKey.Tab, GhosttyMods.Shift, null, '\0', ConsoleKey.Tab, null, Shift: true),
        ["ctrl+tab"]    = new(GhosttyKey.Tab, GhosttyMods.Ctrl, null, '\0', ConsoleKey.Tab, null, Ctrl: true),
        ["backspace"]   = new(GhosttyKey.Backspace, 0, null, '\0', ConsoleKey.Backspace, null),
        ["alt+backspace"] = new(GhosttyKey.Backspace, GhosttyMods.Alt, null, '\0', ConsoleKey.Backspace, null, Alt: true),
        ["ctrl+backspace"] = new(GhosttyKey.Backspace, GhosttyMods.Ctrl, null, '\0', ConsoleKey.Backspace, null, Ctrl: true),
        ["escape"]      = new(GhosttyKey.Escape, 0, null, '\0', ConsoleKey.Escape, null),
        ["up"]          = new(GhosttyKey.ArrowUp, 0, null, '\0', ConsoleKey.UpArrow, null),
        ["down"]        = new(GhosttyKey.ArrowDown, 0, null, '\0', ConsoleKey.DownArrow, null),
        ["left"]        = new(GhosttyKey.ArrowLeft, 0, null, '\0', ConsoleKey.LeftArrow, null),
        ["right"]       = new(GhosttyKey.ArrowRight, 0, null, '\0', ConsoleKey.RightArrow, null),
        ["ctrl+left"]   = new(GhosttyKey.ArrowLeft, GhosttyMods.Ctrl, null, '\0', ConsoleKey.LeftArrow, null, Ctrl: true),
        ["shift+up"]    = new(GhosttyKey.ArrowUp, GhosttyMods.Shift, null, '\0', ConsoleKey.UpArrow, null, Shift: true),
        ["alt+right"]   = new(GhosttyKey.ArrowRight, GhosttyMods.Alt, null, '\0', ConsoleKey.RightArrow, null, Alt: true),
        ["home"]        = new(GhosttyKey.Home, 0, null, '\0', ConsoleKey.Home, null),
        ["end"]         = new(GhosttyKey.End, 0, null, '\0', ConsoleKey.End, null),
        ["page-up"]     = new(GhosttyKey.PageUp, 0, null, '\0', ConsoleKey.PageUp, null),
        ["page-down"]   = new(GhosttyKey.PageDown, 0, null, '\0', ConsoleKey.PageDown, null),
        ["delete"]      = new(GhosttyKey.Delete, 0, null, '\0', ConsoleKey.Delete, null),
        ["insert"]      = new(GhosttyKey.Insert, 0, null, '\0', ConsoleKey.Insert, null),
        ["shift+delete"] = new(GhosttyKey.Delete, GhosttyMods.Shift, null, '\0', ConsoleKey.Delete, null, Shift: true),
        ["f1"]          = new(GhosttyKey.F1, 0, null, '\0', ConsoleKey.F1, null),
        ["shift+f1"]    = new(GhosttyKey.F1, GhosttyMods.Shift, null, '\0', ConsoleKey.F1, null, Shift: true),
        ["f5"]          = new(GhosttyKey.F5, 0, null, '\0', ConsoleKey.F5, null),
        ["ctrl+f5"]     = new(GhosttyKey.F5, GhosttyMods.Ctrl, null, '\0', ConsoleKey.F5, null, Ctrl: true),
        ["f12"]         = new(GhosttyKey.F12, 0, null, '\0', ConsoleKey.F12, null),
    };

    // Legacy encodings that cannot carry what the key was. Ghostty sends ^H for Ctrl+
    // Backspace, which is also what some terminals send for Backspace itself, so the Ctrl is
    // lost; the Kitty protocol exists to fix exactly this, and asserts it below.
    private static readonly HashSet<string> KittyOnly = ["ctrl+backspace"];

    public static IEnumerable<TheoryDataRow<string, bool>> KeyRows() =>
        from name in Keys.Keys
        from kitty in new[] { false, true }
        where kitty || !KittyOnly.Contains(name)
        select new TheoryDataRow<string, bool>(name, kitty);

    [GhosttyTheory]
    [MemberData(nameof(KeyRows))]
    public void A_key_ghostty_encodes_decodes_to_that_key(string name, bool kittyKeyboard)
    {
        var c = Keys[name];
        using var session = new Session(kittyKeyboard);

        var sent = session.Terminal.PressKey(c.Key, c.Mods, c.Text, c.Unshifted);
        var key = Assert.IsType<KeyInputEvent>(session.Next(Escape(sent))).Key;

        var because = $"{name} sent as {Escape(sent)} decoded as {key}";
        Assert.True(c.Expected == key.Key, because);
        if (c.Character is { } ch) Assert.True(ch == key.Character, because);
        Assert.True((c.Shift, c.Alt, c.Ctrl) == (key.Shift, key.Alt, key.Ctrl), because);
    }

    [GhosttyTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_shifted_symbol_decodes_to_its_character(bool kittyKeyboard)
    {
        // Only the character is asserted. The legacy encoding is the bare "!", which decodes
        // as ConsoleKey 0 without Shift; the Kitty encoding names the key (D1) and the Shift
        // that produced it. Both bind through KeyPattern.OfChar('!'), which ignores Shift.
        using var session = new Session(kittyKeyboard);

        var sent = session.Terminal.PressKey(GhosttyKey.Digit1, GhosttyMods.Shift, "!", '1');

        Assert.Equal('!', Assert.IsType<KeyInputEvent>(session.Next(Escape(sent))).Key.Character);
    }

    [GhosttyFact]
    public void Raw_mode_turns_on_the_kitty_keyboard_protocol_in_the_terminal()
    {
        // The Kitty rows above only mean something if ghostty really switched encodings.
        using var kitty = new Session(kittyKeyboard: true);
        using var legacy = new Session(kittyKeyboard: false);

        Assert.Equal("\x1b[27u", Encoding.UTF8.GetString(kitty.Terminal.Screen.EncodeKey(GhosttyKey.Escape)));
        Assert.Equal("\x1b", Encoding.UTF8.GetString(legacy.Terminal.Screen.EncodeKey(GhosttyKey.Escape)));
    }

    // ── Mouse ─────────────────────────────────────────────────────────────────

    private sealed record MouseCase(
        GhosttyMouseAction Action, GhosttyMouseButton? Button, GhosttyMods Mods, bool Held, MouseMsg Expected);

    private const int Col = 17, Row = 6;

    private static readonly Dictionary<string, MouseCase> Clicks = new()
    {
        ["left-press"]    = new(GhosttyMouseAction.Press, GhosttyMouseButton.Left, 0, false, new(MouseButton.Left, MouseAction.Press, Col, Row)),
        ["left-release"]  = new(GhosttyMouseAction.Release, GhosttyMouseButton.Left, 0, false, new(MouseButton.Left, MouseAction.Release, Col, Row)),
        ["right-press"]   = new(GhosttyMouseAction.Press, GhosttyMouseButton.Right, 0, false, new(MouseButton.Right, MouseAction.Press, Col, Row)),
        ["right-release"] = new(GhosttyMouseAction.Release, GhosttyMouseButton.Right, 0, false, new(MouseButton.Right, MouseAction.Release, Col, Row)),
        ["middle-press"]  = new(GhosttyMouseAction.Press, GhosttyMouseButton.Middle, 0, false, new(MouseButton.Middle, MouseAction.Press, Col, Row)),
        ["wheel-up"]      = new(GhosttyMouseAction.Press, GhosttyMouseButton.Four, 0, false, new(MouseButton.ScrollUp, MouseAction.Press, Col, Row)),
        ["wheel-down"]    = new(GhosttyMouseAction.Press, GhosttyMouseButton.Five, 0, false, new(MouseButton.ScrollDown, MouseAction.Press, Col, Row)),
        ["shift-click"]   = new(GhosttyMouseAction.Press, GhosttyMouseButton.Left, GhosttyMods.Shift, false, new(MouseButton.Left, MouseAction.Press, Col, Row, Shift: true)),
        ["alt-click"]     = new(GhosttyMouseAction.Press, GhosttyMouseButton.Left, GhosttyMods.Alt, false, new(MouseButton.Left, MouseAction.Press, Col, Row, Alt: true)),
        ["ctrl-click"]    = new(GhosttyMouseAction.Press, GhosttyMouseButton.Left, GhosttyMods.Ctrl, false, new(MouseButton.Left, MouseAction.Press, Col, Row, Ctrl: true)),
    };

    // Motion is reported only under AllMotion: ButtonEvents is DEC mode 1000, which has none.
    private static readonly Dictionary<string, MouseCase> Motion = new()
    {
        ["drag"]  = new(GhosttyMouseAction.Motion, GhosttyMouseButton.Left, 0, true, new(MouseButton.Left, MouseAction.Move, Col, Row)),
        ["hover"] = new(GhosttyMouseAction.Motion, null, 0, false, new(MouseButton.None, MouseAction.Move, Col, Row)),
    };

    public static IEnumerable<TheoryDataRow<string, MouseMode>> MouseRows() =>
        Clicks.Keys.SelectMany(name => new[] { MouseMode.ButtonEvents, MouseMode.AllMotion }
                .Select(mode => new TheoryDataRow<string, MouseMode>(name, mode)))
            .Concat(Motion.Keys.Select(name => new TheoryDataRow<string, MouseMode>(name, MouseMode.AllMotion)));

    [GhosttyTheory]
    [MemberData(nameof(MouseRows))]
    public void A_mouse_event_ghostty_encodes_decodes_to_that_event(string name, MouseMode mode)
    {
        var c = Clicks.GetValueOrDefault(name) ?? Motion[name];
        using var session = new Session(mouse: mode);

        var sent = session.Terminal.SendMouse(c.Action, c.Button, Col, Row, c.Mods, c.Held);
        Assert.NotEmpty(sent);

        Assert.Equal(c.Expected, Assert.IsType<MouseInputEvent>(session.Next(Escape(sent))).Mouse);
    }

    [GhosttyFact]
    public void Without_mouse_tracking_the_terminal_reports_nothing()
    {
        using var off = new Session();
        Assert.Empty(off.Terminal.Screen.EncodeMouse(GhosttyMouseAction.Press, GhosttyMouseButton.Left, Col, Row));

        using var buttons = new Session(mouse: MouseMode.ButtonEvents);
        Assert.Empty(buttons.Terminal.Screen.EncodeMouse(GhosttyMouseAction.Motion, null, Col, Row));

        using var disabled = new Session(mouse: MouseMode.AllMotion);
        disabled.Terminal.DisableMouse();
        disabled.Terminal.Flush();
        Assert.Empty(disabled.Terminal.Screen.EncodeMouse(GhosttyMouseAction.Press, GhosttyMouseButton.Left, Col, Row));
    }

    // ── Replies: Detect against a real terminal ───────────────────────────────

    [GhosttyFact]
    public void Detect_finds_kitty_graphics_in_ghostty()
    {
        using var terminal = new GhosttyTerminal(40, 10) { AutoDeliverReplies = true };

        var caps = TerminalCapabilities.Detect(terminal.Inner);

        Assert.True(caps.SupportsKittyGraphics);
    }

    [GhosttyFact]
    public void Detect_finds_none_when_ghostty_has_graphics_off()
    {
        // A zero quota disables the protocol: ghostty answers the attributes request and
        // not the graphics query, which must override a fallback that guessed yes.
        using var terminal = new GhosttyTerminal(40, 10) { AutoDeliverReplies = true };
        terminal.Screen.SetKittyStorageLimit(0);

        var caps = TerminalCapabilities.Detect(terminal.Inner, TerminalCapabilities.WithKitty);

        Assert.False(caps.SupportsKittyGraphics);
    }

    [GhosttyFact]
    public void An_answer_ghostty_gives_after_Detect_gave_up_is_not_read_as_keys()
    {
        using var terminal = new GhosttyTerminal(40, 10);
        var events = new BlockingCollection<InputEvent>();
        terminal.Input.Subscribe(events.Add);

        // Ghostty answers at once, but the answer is held back, and the probe's clock says
        // the time is already up: the probe gives up with its last read still pending.
        var timeout = TimeSpan.FromSeconds(1);
        var caps = TerminalCapabilities.Detect(terminal.Inner, TerminalCapabilities.None, timeout, elapsed: () => timeout);
        Assert.False(caps.SupportsKittyGraphics);

        // The answer arrives late, a key after it, and the app starts reading.
        var answer = terminal.DeliverReplies();
        Assert.Contains("\x1b_Gi=31;OK\x1b\\", answer);
        terminal.SendInput("q");
        terminal.EnterRawMode();

        InputEvent ev;
        do Assert.True(events.TryTake(out ev!, (int)Patience.TotalMilliseconds, TestContext.Current.CancellationToken), "no input event arrived");
        while (ev is not KeyInputEvent);
        Assert.Equal(new KeyMsg(ConsoleKey.Q, 'q'), ((KeyInputEvent)ev).Key);
    }
}
