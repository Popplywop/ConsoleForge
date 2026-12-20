namespace ConsoleForge.Core;

/// <summary>
/// Which keyed widget has focus, as a pure value: the focused
/// <see cref="Layout.IFocusable.FocusKey"/>, the order Tab visits keys in, and one function
/// from a message to the next state.
/// </summary>
/// <remarks>
/// <para>
/// The order comes from the view. After each frame whose keys changed the framework sends
/// <see cref="FocusOrderMsg"/>, and <see cref="Handle"/> keeps it, so the order a model
/// tabs through cannot drift from what it draws. Until the first one arrives the order is
/// empty and Tab does nothing.
/// </para>
/// <code>
/// sealed record Form(FocusState Focus, TextInputState Name) : IModel
/// {
///     public Step Update(IMsg msg) => msg switch
///     {
///         _ when Focus.Handles(msg)              => (this with { Focus = Focus.Handle(msg) }, null),
///         KeyMsg k when Focus.IsFocused("name") => (this with { Name = Name.HandleKey(k) }, null),
///         _                                      => (this, null),
///     };
///
///     public IWidget View() => Focus.Bind(new TextInput(Name), "name");
/// }
/// </code>
/// <para>Messages handled by <see cref="Handle"/>:</para>
/// <list type="table">
///   <item><term><see cref="FocusOrderMsg"/></term><description>keep the new order</description></item>
///   <item><term><see cref="FocusRequestedMsg"/></term><description>focus the clicked key</description></item>
///   <item><term>Tab / Shift+Tab</term><description>next, previous, wrapping at the ends</description></item>
/// </list>
/// <para>
/// When the focused key leaves the view, focus moves to the key now in its place, so a
/// removed row does not leave focus on nothing. A key that has never been in the view is
/// kept as it is: a model may focus a widget that the next frame will draw.
/// </para>
/// </remarks>
public sealed record FocusState
{
    private readonly string[] _order = [];

    /// <summary>Nothing focused, and no order yet: the first frame's first key takes focus.</summary>
    public FocusState() { }

    /// <summary>Focus <paramref name="focused"/> from the start.</summary>
    /// <param name="focused">The key to focus; null to let the first frame's first key take it.</param>
    public FocusState(string? focused) => Focused = focused;

    private FocusState(string? focused, string[] order)
    {
        Focused = focused;
        _order = order;
    }

    /// <summary>The focused key, or null when nothing is.</summary>
    public string? Focused { get; private init; }

    /// <summary>The keys Tab visits, first to last, as the last <see cref="FocusOrderMsg"/> gave them.</summary>
    public IReadOnlyList<string> Order => _order;

    /// <summary>Whether <paramref name="key"/> has focus.</summary>
    public bool IsFocused(string key) => string.Equals(Focused, key, StringComparison.Ordinal);

    /// <summary>
    /// <paramref name="widget"/> with its <see cref="Layout.IFocusable.FocusKey"/> set to
    /// <paramref name="key"/> and its <see cref="Layout.IFocusable.HasFocus"/> set from this
    /// state, so the view names each key once: <c>Focus.Bind(new TextInput(Name), "name")</c>.
    /// </summary>
    /// <typeparam name="T">The widget's type, kept so its own properties stay reachable.</typeparam>
    /// <param name="widget">The widget to bind.</param>
    /// <param name="key">Its focus key.</param>
    /// <exception cref="InvalidOperationException">
    /// The widget's <see cref="Layout.IFocusable.WithFocus"/> returned a different type.
    /// </exception>
    public T Bind<T>(T widget, string key) where T : Layout.IFocusable
    {
        ArgumentNullException.ThrowIfNull(widget);
        ArgumentNullException.ThrowIfNull(key);
        return widget.WithFocus(key, IsFocused(key)) is T bound
            ? bound
            : throw new InvalidOperationException(
                $"{widget.GetType().Name}.WithFocus must return a {typeof(T).Name}.");
    }

    /// <summary>
    /// Whether <see cref="Handle"/> takes <paramref name="msg"/>: a focus order, a click
    /// on a keyed widget, or Tab. A model checks this first, so a Tab never reaches a field.
    /// </summary>
    public bool Handles(IMsg msg) => msg switch
    {
        FocusOrderMsg or FocusRequestedMsg => true,
        KeyMsg k => IsTab(k),
        _ => false,
    };

    /// <summary>
    /// Apply one message. Returns this same instance when it changes nothing, so a caller
    /// can compare by reference.
    /// </summary>
    public FocusState Handle(IMsg msg) => msg switch
    {
        FocusOrderMsg o => WithOrder(o.Keys),
        FocusRequestedMsg r => Focus(r.Key),
        KeyMsg k when IsTab(k) => k.Shift ? Previous() : Next(),
        _ => this,
    };

    /// <summary>Focus the key after the focused one, wrapping to the first.</summary>
    public FocusState Next() => Focus(FocusManager.GetNext(Focused, _order));

    /// <summary>Focus the key before the focused one, wrapping to the last.</summary>
    public FocusState Previous() => Focus(FocusManager.GetPrev(Focused, _order));

    /// <summary>Focus <paramref name="key"/>, whether or not the view has drawn it yet.</summary>
    /// <param name="key">The key to focus. Null leaves the state as it is.</param>
    public FocusState Focus(string? key) =>
        key is null || IsFocused(key) ? this : this with { Focused = key };

    /// <summary>
    /// Keep a new order. The focused key stays if the view still has it; if it left, the key
    /// now at its position takes focus; with nothing focused, the first key does.
    /// </summary>
    /// <param name="keys">The keys, first to last.</param>
    public FocusState WithOrder(IReadOnlyList<string> keys)
    {
        ArgumentNullException.ThrowIfNull(keys);
        if (SameAsOrder(keys)) return this;

        string[] order = [.. keys];
        string? focused = Focused;

        if (focused is null)
        {
            focused = order.Length > 0 ? order[0] : null;
        }
        else if (Array.IndexOf(order, focused) < 0 && Array.IndexOf(_order, focused) is var was && was >= 0)
        {
            focused = order.Length > 0 ? order[Math.Min(was, order.Length - 1)] : null;
        }

        return new FocusState(focused, order);
    }

    private bool SameAsOrder(IReadOnlyList<string> keys)
    {
        if (keys.Count != _order.Length) return false;
        for (int i = 0; i < _order.Length; i++)
            if (!string.Equals(keys[i], _order[i], StringComparison.Ordinal)) return false;
        return true;
    }

    // Ctrl+Tab and Alt+Tab are left to the model: terminals that report them mean
    // something else by them, such as switching tabs.
    private static bool IsTab(KeyMsg k) => k.Key == ConsoleKey.Tab && !k.Ctrl && !k.Alt;

    /// <inheritdoc/>
    public bool Equals(FocusState? other) =>
        other is not null && string.Equals(Focused, other.Focused, StringComparison.Ordinal) && SameAsOrder(other._order);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Focused, StringComparer.Ordinal);
        foreach (var key in _order) hash.Add(key, StringComparer.Ordinal);
        return hash.ToHashCode();
    }
}
