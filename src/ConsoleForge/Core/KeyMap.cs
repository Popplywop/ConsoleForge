namespace ConsoleForge.Core;

/// <summary>
/// Declarative input binding map. Resolves <see cref="KeyMsg"/> and <see cref="MouseMsg"/>
/// to application <see cref="IMsg"/> values without <c>switch</c> statements.
/// <para>
/// Usage:
/// <code>
/// static readonly KeyMap Nav = new KeyMap()
///     .On(ConsoleKey.UpArrow,   () => new NavUpMsg())
///     .On(ConsoleKey.DownArrow, () => new NavDownMsg())
///     .On(ConsoleKey.Escape,    Cmd.Quit())
///     .OnScroll(m => m.Button == MouseButton.ScrollUp
///         ? new NavUpMsg() : new NavDownMsg());
///
/// // In Update:
/// if (Nav.Command(msg) is { } cmd) return (this, cmd);
/// if (Nav.Handle(msg) is { } result)
///     return ProcessAction(result);
/// </code>
/// </para>
/// </summary>
/// <remarks>
/// <para>Bindings are evaluated in registration order; the first match wins.</para>
/// <para>The map is mutable during construction (fluent builder) but should be
/// stored as a <c>static readonly</c> field once built. It is thread-safe for reads.</para>
/// </remarks>
public sealed class KeyMap
{
    // An entry sends a message (Handler) or runs a command (Command), never both. One list
    // for the two, so a key matches its first entry whichever kind that is.
    private readonly List<(KeyPattern Pattern, Func<KeyMsg, IMsg>? Handler, ICmd? Command)> _keys = [];
    private readonly List<(Func<MouseMsg, bool> Predicate, Func<MouseMsg, IMsg> Handler)> _mouse = [];
    private readonly List<KeyBinding> _bindings = [];
    // What each KeyBinding registration does, kept raw: a KeyAction and its command are
    // built only when Actions is read, since most maps are rebuilt per message and never
    // feed a palette.
    private readonly List<(KeyBinding Binding, Func<KeyMsg, IMsg>? Handler, ICmd? Command)> _actions = [];

    // ── Key bindings ──────────────────────────────────────────────────────────

    /// <summary>Bind a key (any modifiers) to a message factory.</summary>
    public KeyMap On(ConsoleKey key, Func<IMsg> handler)
    {
        _keys.Add((KeyPattern.Of(key), _ => handler(), null));
        return this;
    }

    /// <summary>Bind a key (any modifiers) to a message factory that receives the original <see cref="KeyMsg"/>.</summary>
    public KeyMap On(ConsoleKey key, Func<KeyMsg, IMsg> handler)
    {
        _keys.Add((KeyPattern.Of(key), handler, null));
        return this;
    }

    /// <summary>
    /// Bind a printable character to a message factory, matching whatever key produced
    /// it — see <see cref="KeyPattern.OfChar"/>. Shift is a wildcard; Ctrl and Alt must
    /// be absent.
    /// </summary>
    public KeyMap On(char key, Func<IMsg> handler)
    {
        _keys.Add((KeyPattern.OfChar(key), _ => handler(), null));
        return this;
    }

    /// <summary>
    /// Bind a printable character to a message factory that receives the original
    /// <see cref="KeyMsg"/>, matching whatever key produced it — see
    /// <see cref="KeyPattern.OfChar"/>. Shift is a wildcard; Ctrl and Alt must be absent.
    /// </summary>
    public KeyMap On(char key, Func<KeyMsg, IMsg> handler)
    {
        _keys.Add((KeyPattern.OfChar(key), handler, null));
        return this;
    }

    /// <summary>Bind a <see cref="KeyPattern"/> to a message factory.</summary>
    public KeyMap On(KeyPattern pattern, Func<IMsg> handler)
    {
        _keys.Add((pattern, _ => handler(), null));
        return this;
    }

    /// <summary>Bind a <see cref="KeyPattern"/> to a message factory that receives the original <see cref="KeyMsg"/>.</summary>
    public KeyMap On(KeyPattern pattern, Func<KeyMsg, IMsg> handler)
    {
        _keys.Add((pattern, handler, null));
        return this;
    }

    /// <summary>
    /// Bind every pattern of <paramref name="binding"/> to a message factory, and record the
    /// binding for <see cref="Bindings"/>. A disabled binding is skipped entirely: it neither
    /// handles keys nor appears in help.
    /// </summary>
    public KeyMap On(KeyBinding binding, Func<IMsg> handler) => On(binding, _ => handler());

    /// <summary>
    /// Bind every pattern of <paramref name="binding"/> to a message factory that receives
    /// the original <see cref="KeyMsg"/>, and record the binding for <see cref="Bindings"/>.
    /// A disabled binding is skipped entirely.
    /// </summary>
    public KeyMap On(KeyBinding binding, Func<KeyMsg, IMsg> handler)
    {
        ArgumentNullException.ThrowIfNull(binding);
        if (!binding.Enabled) return this;

        foreach (var pattern in binding.Patterns)
            _keys.Add((pattern, handler, null));
        _bindings.Add(binding);
        _actions.Add((binding, handler, null));
        return this;
    }

    /// <summary>
    /// The <see cref="KeyBinding"/>s registered through <see cref="On(KeyBinding, Func{IMsg})"/>,
    /// in registration order — what a <see cref="Widgets.HelpBar"/> should list for this map.
    /// Bindings registered from bare keys or patterns carry no help text and are not included.
    /// </summary>
    public IReadOnlyList<KeyBinding> Bindings => _bindings;

    /// <summary>
    /// What each binding registered through a <see cref="KeyBinding"/> overload does, in
    /// registration order: the binding and a command producing what its key would have.
    /// A command palette lists these.
    /// </summary>
    /// <remarks>
    /// A binding bound to a command carries that command. A binding bound to a message
    /// factory carries a command sending the message the factory returns; a factory that
    /// takes the <see cref="KeyMsg"/> is handed one synthesized from the binding's first
    /// pattern (its key, character and modifiers, with anything the pattern leaves open
    /// taken as absent), since no key press exists to pass. Bindings added from bare keys
    /// or patterns have no help text and are not listed.
    /// </remarks>
    // Every entry has exactly one of Handler and Command, so Handler is set when Command is null.
    public IReadOnlyList<KeyAction> Actions =>
        [.. _actions.Select(a => new KeyAction(a.Binding, a.Command ?? FromHandler(a.Binding, a.Handler!)))];

    private static ICmd FromHandler(KeyBinding binding, Func<KeyMsg, IMsg> handler)
    {
        var p = binding.Patterns.Count > 0 ? binding.Patterns[0] : default;
        var key = new KeyMsg(p.Key ?? ConsoleKey.NoName, p.Character,
            p.Shift ?? false, p.Alt ?? false, p.Ctrl ?? false);
        return () => Task.FromResult(handler(key));
    }

    // ── Command bindings ──────────────────────────────────────────────────────

    /// <summary>
    /// Bind <paramref name="key"/> to <paramref name="command"/>, which <see cref="Command"/>
    /// returns for it: a key that quits is <c>.On('q', Cmd.Quit())</c>.
    /// </summary>
    /// <remarks>
    /// A key bound to a command is not a message: <see cref="Handle"/> returns null for it.
    /// <c>Update</c> asks for the command first:
    /// <code>
    /// if (Keys.Command(msg) is { } cmd) return (this, cmd);
    /// if (Keys.Handle(msg) is { } action) msg = action;
    /// </code>
    /// </remarks>
    public KeyMap On(ConsoleKey key, ICmd command) => On(KeyPattern.Of(key), command);

    /// <inheritdoc cref="On(ConsoleKey, ICmd)"/>
    public KeyMap On(char key, ICmd command) => On(KeyPattern.OfChar(key), command);

    /// <inheritdoc cref="On(ConsoleKey, ICmd)"/>
    public KeyMap On(KeyPattern pattern, ICmd command)
    {
        ArgumentNullException.ThrowIfNull(command);
        _keys.Add((pattern, null, command));
        return this;
    }

    /// <summary>
    /// Bind every pattern of <paramref name="binding"/> to <paramref name="command"/>, and list
    /// the binding in <see cref="Bindings"/> for a help bar. A disabled binding adds nothing.
    /// </summary>
    /// <remarks><inheritdoc cref="On(ConsoleKey, ICmd)" path="/remarks"/></remarks>
    public KeyMap On(KeyBinding binding, ICmd command)
    {
        ArgumentNullException.ThrowIfNull(binding);
        ArgumentNullException.ThrowIfNull(command);
        if (!binding.Enabled) return this;

        foreach (var pattern in binding.Patterns)
            _keys.Add((pattern, null, command));
        _bindings.Add(binding);
        _actions.Add((binding, null, command));
        return this;
    }

    /// <summary>
    /// The command bound to <paramref name="msg"/>'s key, or null when its first matching
    /// binding sends a message instead, or nothing matches.
    /// </summary>
    public ICmd? Command(IMsg msg)
    {
        if (msg is not KeyMsg key) return null;
        for (int i = 0; i < _keys.Count; i++)
            if (_keys[i].Pattern.Matches(key))
                return _keys[i].Command;
        return null;
    }

    // ── Mouse bindings ────────────────────────────────────────────────────────

    /// <summary>Bind left-click press events.</summary>
    public KeyMap OnClick(Func<MouseMsg, IMsg> handler)
    {
        _mouse.Add((m => m.Button == MouseButton.Left && m.Action == MouseAction.Press, handler));
        return this;
    }

    /// <summary>Bind scroll-wheel events (both up and down).</summary>
    public KeyMap OnScroll(Func<MouseMsg, IMsg> handler)
    {
        _mouse.Add((m => m.Button is MouseButton.ScrollUp or MouseButton.ScrollDown, handler));
        return this;
    }

    /// <summary>Bind a specific mouse button + action combination.</summary>
    public KeyMap OnMouse(MouseButton button, MouseAction action, Func<MouseMsg, IMsg> handler)
    {
        _mouse.Add((m => m.Button == button && m.Action == action, handler));
        return this;
    }

    /// <summary>Bind any mouse event matching <paramref name="predicate"/>.</summary>
    public KeyMap OnMouse(Func<MouseMsg, bool> predicate, Func<MouseMsg, IMsg> handler)
    {
        _mouse.Add((predicate, handler));
        return this;
    }

    // ── Resolution ────────────────────────────────────────────────────────────

    /// <summary>
    /// Try to resolve an input message to an application message.
    /// Returns <see langword="null"/> if no binding matches.
    /// Handles both <see cref="KeyMsg"/> and <see cref="MouseMsg"/>.
    /// </summary>
    public IMsg? Handle(IMsg msg) => msg switch
    {
        KeyMsg key => HandleKey(key),
        MouseMsg mouse => HandleMouse(mouse),
        _ => null,
    };

    /// <summary>Try to resolve a keyboard message. Returns null if no binding matches.</summary>
    public IMsg? HandleKey(KeyMsg key)
    {
        for (int i = 0; i < _keys.Count; i++)
            if (_keys[i].Pattern.Matches(key))
                return _keys[i].Handler?.Invoke(key);
        return null;
    }

    /// <summary>Try to resolve a mouse message. Returns null if no binding matches.</summary>
    public IMsg? HandleMouse(MouseMsg mouse)
    {
        for (int i = 0; i < _mouse.Count; i++)
            if (_mouse[i].Predicate(mouse))
                return _mouse[i].Handler(mouse);
        return null;
    }

    // ── Composition ───────────────────────────────────────────────────────────

    /// <summary>
    /// Create a new <see cref="KeyMap"/> containing all bindings from this map
    /// followed by all bindings from <paramref name="other"/>.
    /// This map's bindings take priority (evaluated first).
    /// </summary>
    public KeyMap Merge(KeyMap other)
    {
        var merged = new KeyMap();
        merged._keys.AddRange(_keys);
        merged._keys.AddRange(other._keys);
        merged._mouse.AddRange(_mouse);
        merged._mouse.AddRange(other._mouse);
        merged._bindings.AddRange(_bindings);
        merged._bindings.AddRange(other._bindings);
        merged._actions.AddRange(_actions);
        merged._actions.AddRange(other._actions);
        return merged;
    }

    /// <summary>Number of key bindings registered.</summary>
    public int KeyBindingCount => _keys.Count;

    /// <summary>Number of mouse bindings registered.</summary>
    public int MouseBindingCount => _mouse.Count;
}