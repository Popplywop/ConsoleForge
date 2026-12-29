using System.Runtime.CompilerServices;

namespace ConsoleForge.Layout;

/// <summary>
/// Result of layout resolution: maps each widget to its allocated terminal region.
/// </summary>
public sealed class ResolvedLayout
{
    private static readonly IEqualityComparer<IWidget> Identity = new WidgetIdentity();

    /// <summary>
    /// Create an empty layout. Widgets are keyed by reference identity, not by value,
    /// so two equal records still occupy separate entries.
    /// </summary>
    public ResolvedLayout() => Allocations = new Dictionary<IWidget, Region>(Identity);

    /// <summary>Map from each widget to its allocated absolute terminal region.</summary>
    public Dictionary<IWidget, Region> Allocations { get; }

    internal void Reset()
    {
        Allocations.Clear();
        _clips?.Clear();
        _keyed?.Clear();
        _keyedCount = -1;
        _deferred?.Clear();
        HasDuplicates = false;
        ClipsOverflow = false;
    }

    /// <summary>
    /// Fixed children that cannot fit are cut off instead of a <see cref="LayoutConstraintException"/>. Set for a frame
    /// being drawn, see <see cref="LayoutEngine.ResolveFrame"/>.
    /// </summary>
    internal bool ClipsOverflow { get; set; }

    /// <summary>
    /// Some widget instance appears more than once in the tree. Its entry then holds only
    /// the last of its regions, so a region read from here is not necessarily the one a
    /// given occurrence renders at — containers lay their children out themselves instead.
    /// </summary>
    internal bool HasDuplicates { get; set; }

    // Visible part of each widget inside a scrolling container. Such a widget keeps its
    // whole region — it renders as if unclipped — but only this part of it is on screen,
    // so only this part may answer a click. Absent for everything else, which is visible
    // wherever its region is.
    private Dictionary<IWidget, Region>? _clips;

    internal void SetClip(IWidget widget, Region clip)
        => (_clips ??= new Dictionary<IWidget, Region>(Identity))[widget] = clip;

    /// <summary>
    /// The part of <paramref name="widget"/>'s region that is on screen: its region,
    /// unless a scrolling container has scrolled some or all of it out of view.
    /// </summary>
    public Region? GetVisibleRegion(IWidget widget)
    {
        if (!Allocations.TryGetValue(widget, out var region)) return null;
        return _clips is not null && _clips.TryGetValue(widget, out var clip) ? clip : region;
    }

    /// <summary>Get the region for a specific widget, or null if not found.</summary>
    public Region? GetRegion(IWidget widget) =>
        Allocations.TryGetValue(widget, out var region) ? region : null;

    /// <summary>Try-get pattern for use in Container.Render().</summary>
    public bool TryGetRegion(IWidget widget, out Region region)
    {
        if (Allocations.TryGetValue(widget, out region)) return true;
        region = default;
        return false;
    }

    /// <summary>
    /// The region of the first keyed focusable (see <see cref="IFocusable.FocusKey"/>), in
    /// declaration order, that holds <paramref name="key"/> — the one
    /// <see cref="Core.RegionChangedMsg"/> reports for it. False when no widget with that key
    /// was laid out.
    /// </summary>
    /// <param name="key">The widget's focus key.</param>
    /// <param name="region">Where it was allocated.</param>
    public bool TryGetKeyedRegion(string key, out Region region)
    {
        if (TryGetKeyed(key, out _, out region)) return true;
        return false;
    }

    // The index is built on the first lookup of a frame rather than as widgets are laid out,
    // so a tree with nothing anchored to a key never pays for it. A miss after more widgets
    // were allocated (a popup's body, laid out after the pass that found the first ones)
    // rebuilds it.
    private Dictionary<string, (IWidget Widget, Region Region)>? _keyed;
    private int _keyedCount = -1;

    internal bool TryGetKeyed(string key, out IWidget widget, out Region region)
    {
        _keyed ??= new Dictionary<string, (IWidget, Region)>(StringComparer.Ordinal);
        if (_keyedCount != Allocations.Count)
        {
            _keyed.Clear();
            foreach (var (w, r) in Allocations)
                if (w is IFocusable { FocusKey: { } k }) _keyed.TryAdd(k, (w, r));
            _keyedCount = Allocations.Count;
        }
        if (_keyed.TryGetValue(key, out var found))
        {
            (widget, region) = found;
            return true;
        }
        widget = null!;
        region = default;
        return false;
    }

    // Layers whose body is placed relative to some other widget (Popup) cannot be laid out
    // until the whole tree has been, since the widget they hang off may come after them.
    private List<(IAnchoredLayer Layer, Region Region, Region? Clip)>? _deferred;

    internal void Defer(IAnchoredLayer layer, Region region, Region? clip)
        => (_deferred ??= []).Add((layer, region, clip));

    internal int DeferredCount => _deferred?.Count ?? 0;

    internal (IAnchoredLayer Layer, Region Region, Region? Clip) DeferredAt(int index) => _deferred![index];

    /// <summary>
    /// Keys allocations by widget identity rather than value.
    /// <para>
    /// Widgets are records, so two structurally identical widgets in the same tree are
    /// equal and hash alike. Under the default comparer they collapse into one entry and
    /// the later one's region overwrites the earlier one's, leaving the first widget
    /// reporting a region it does not occupy. Rendering does not notice — containers
    /// re-solve their own children through <see cref="LayoutSolver"/> — but everything
    /// that looks a widget up by region does, starting with hit-testing.
    /// </para>
    /// </summary>
    private sealed class WidgetIdentity : IEqualityComparer<IWidget>
    {
        public bool Equals(IWidget? x, IWidget? y) => ReferenceEquals(x, y);

        public int GetHashCode(IWidget obj) => RuntimeHelpers.GetHashCode(obj);
    }
}