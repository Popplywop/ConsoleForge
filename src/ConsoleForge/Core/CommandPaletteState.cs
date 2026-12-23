namespace ConsoleForge.Core;

/// <summary>
/// A command palette as a pure value: the actions a <see cref="KeyMap"/> offers, a query
/// typed to narrow them, and the highlighted match, with one function from a
/// <see cref="KeyMsg"/> to the next state.
/// </summary>
/// <remarks>
/// <para>
/// The model owns it, as it owns every other piece of state: hold a
/// <c>CommandPaletteState?</c>, build one when the key that opens it is pressed, route keys
/// to <see cref="Handle"/> while it is non-null, and draw it with
/// <see cref="Widgets.CommandPalette"/>, usually inside a <see cref="Widgets.Modal"/>.
/// There is no overlay and no widget-owned state.
/// </para>
/// <code>
/// public Step Update(IMsg msg)
/// {
///     if (Palette is { } palette &amp;&amp; msg is KeyMsg k)
///     {
///         var (next, cmd) = palette.Handle(k);
///         return (this with { Palette = next }, cmd);   // next is null once it closed
///     }
///     if (msg is KeyMsg open &amp;&amp; OpenPalette.Matches(open))
///         return (this with { Palette = CommandPaletteState.From(Keys) }, null);
///     // …
/// }
/// </code>
/// <para>
/// <b>What is listed.</b> The bindings registered on the map through its
/// <see cref="KeyBinding"/> overloads (<see cref="KeyMap.Actions"/>) that are enabled and
/// have a non-blank <see cref="KeyBinding.HelpDescription"/>, in registration order.
/// </para>
/// <para>
/// <b>Matching.</b> The query is split on whitespace; an entry matches when every word
/// occurs, ignoring case, as a substring of its description or of its key label. An empty
/// query matches everything. Matches keep registration order — no ranking, so the list does
/// not reshuffle under the cursor as more is typed.
/// </para>
/// <para>
/// <b>Choosing</b> yields the command the key itself would have run, and closes the
/// palette. A binding on a message factory yields a command delivering that message; one
/// that takes the <see cref="KeyMsg"/> is handed a key synthesized from its first pattern
/// (see <see cref="KeyMap.Actions"/>).
/// </para>
/// <para>Keys handled by <see cref="Handle"/>:</para>
/// <list type="table">
///   <item><term>Up / Down / PageUp / PageDown</term><description>move the highlight</description></item>
///   <item><term>Enter</term><description>choose the highlighted match and close; does nothing when nothing matches</description></item>
///   <item><term>Escape</term><description>close without choosing</description></item>
///   <item><term>anything else</term><description>edits the query, as <see cref="TextInputState"/> does</description></item>
/// </list>
/// </remarks>
public sealed record CommandPaletteState
{
    /// <summary>Matches shown at once. A longer list scrolls.</summary>
    public const int DefaultVisibleRows = 8;

    private CommandPaletteState(
        IReadOnlyList<CommandPaletteEntry> entries,
        TextInputState query,
        IReadOnlyList<CommandPaletteEntry> matches,
        ListState selection)
    {
        Entries = entries;
        Query = query;
        Matches = matches;
        Selection = selection;
    }

    /// <summary>Everything the palette can offer, before the query narrows it.</summary>
    public IReadOnlyList<CommandPaletteEntry> Entries { get; }

    /// <summary>The text typed so far.</summary>
    public TextInputState Query { get; }

    /// <summary>The entries matching <see cref="Query"/>, in <see cref="Entries"/> order.</summary>
    public IReadOnlyList<CommandPaletteEntry> Matches { get; }

    /// <summary>
    /// The highlighted match and the scroll over <see cref="Matches"/>. Its count is always
    /// <c>Matches.Count</c>, so <see cref="ListState.SelectedIndex"/> is always in range, or -1
    /// when a caller built the state with no row marked.
    /// </summary>
    public ListState Selection { get; }

    /// <summary>The highlighted match, or null when nothing matches or no row is marked.</summary>
    public CommandPaletteEntry? Selected =>
        Selection.HasSelection ? Matches[Selection.SelectedIndex] : null;

    /// <summary>A palette over the actions of <paramref name="keys"/>, with an empty query.</summary>
    /// <param name="keys">The map whose described, enabled bindings to offer.</param>
    /// <param name="visibleRows">Matches shown at once; at least 1.</param>
    public static CommandPaletteState From(KeyMap keys, int visibleRows = DefaultVisibleRows)
    {
        ArgumentNullException.ThrowIfNull(keys);
        var entries = new List<CommandPaletteEntry>();
        foreach (var action in keys.Actions)
        {
            var b = action.Binding;
            if (!b.Enabled || string.IsNullOrWhiteSpace(b.HelpDescription)) continue;
            entries.Add(new CommandPaletteEntry(b.HelpKey, b.HelpDescription, action.Command));
        }
        return From(entries, visibleRows);
    }

    /// <summary>A palette over <paramref name="entries"/>, for commands that have no key.</summary>
    /// <param name="entries">What to offer, in display order.</param>
    /// <param name="visibleRows">Matches shown at once; at least 1.</param>
    public static CommandPaletteState From(IReadOnlyList<CommandPaletteEntry> entries, int visibleRows = DefaultVisibleRows)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var list = entries.ToArray();
        return new CommandPaletteState(list, new TextInputState(), list,
            new ListState(list.Length, 0, 0, Math.Max(1, visibleRows)));
    }

    /// <summary>
    /// Apply one key press. Returns the next state — null once the palette has closed — and
    /// the command to run, which is non-null only when an entry was chosen.
    /// </summary>
    public (CommandPaletteState? Next, ICmd? Cmd) Handle(KeyMsg key)
    {
        switch (key.Key)
        {
            case ConsoleKey.Escape:
                return (null, null);
            case ConsoleKey.Enter:
                return Selected is { } chosen ? (null, chosen.Command) : (this, null);
            case ConsoleKey.UpArrow or ConsoleKey.DownArrow or ConsoleKey.PageUp or ConsoleKey.PageDown:
                var moved = Selection.HandleKey(key);
                return (ReferenceEquals(moved, Selection) ? this : With(moved), null);
        }

        var query = Query.HandleKey(key);
        return (ReferenceEquals(query, Query) ? this : WithQuery(query), null);
    }

    /// <summary>The palette with <paramref name="text"/> as its query, refiltered.</summary>
    public CommandPaletteState WithQuery(string text) => WithQuery(new TextInputState(text));

    private CommandPaletteState WithQuery(TextInputState query)
    {
        var matches = Filter(Entries, query.Value);
        // The highlight goes back to the top: the best guess is the first match, and an
        // index kept from the old list would point at an unrelated entry.
        var selection = new ListState(matches.Count, 0, 0, Selection.ViewportHeight);
        return new CommandPaletteState(Entries, query, matches, selection);
    }

    private CommandPaletteState With(ListState selection) =>
        new(Entries, Query, Matches, selection);

    private static IReadOnlyList<CommandPaletteEntry> Filter(IReadOnlyList<CommandPaletteEntry> entries, string query)
    {
        var words = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return entries;

        var result = new List<CommandPaletteEntry>();
        foreach (var e in entries)
        {
            bool all = true;
            foreach (var w in words)
            {
                if (e.Description.Contains(w, StringComparison.OrdinalIgnoreCase)
                    || e.Key.Contains(w, StringComparison.OrdinalIgnoreCase)) continue;
                all = false;
                break;
            }
            if (all) result.Add(e);
        }
        return result;
    }
}

/// <summary>One row of a <see cref="CommandPaletteState"/>.</summary>
/// <param name="Key">How the entry's key is shown, e.g. <c>"ctrl+s"</c>; empty for a command with no key.</param>
/// <param name="Description">What it does; the text the query matches first.</param>
/// <param name="Command">What choosing the entry runs.</param>
public sealed record CommandPaletteEntry(string Key, string Description, ICmd Command);
