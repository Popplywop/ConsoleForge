using System.Collections.Immutable;

namespace ConsoleForge.Core;

/// <summary>
/// What a <see cref="TreeState"/> operation produced: the next state, and the id of a node
/// whose children the app now has to fetch, if any.
/// </summary>
/// <param name="State">The next state. Equal to the old one when nothing changed.</param>
/// <param name="LoadRequested">
/// The id of a node that was just expanded while its <see cref="TreeNode.Children"/> are
/// <c>null</c>, or <c>null</c>. The state already marks it as loading, so a "loading…" row
/// shows under it; answer with <see cref="TreeNode.WithChildren"/> and
/// <see cref="TreeState.Loaded"/>.
/// </param>
public readonly record struct TreeResult(TreeState State, string? LoadRequested);

/// <summary>
/// A tree's expansion, selection and scroll as a pure value: which nodes are open, which one
/// is selected, the first visible row, the viewport, and one function from a
/// <see cref="KeyMsg"/> to the next state.
/// </summary>
/// <remarks>
/// <para>
/// The state holds <em>ids</em>, never nodes, so the model keeps the tree wherever it likes
/// and replaces it freely: a reload keeps what was open and what was selected for as long as
/// the ids still exist. Every operation that has to know the shape of the tree takes the
/// roots as an argument.
/// </para>
/// <code>
/// sealed record Model(IReadOnlyList&lt;TreeNode&gt; Roots, TreeState Nav) : IModel
/// {
///     public Step Update(IMsg msg) => msg switch
///     {
///         // Give the tree a FocusKey and its region arrives here.
///         RegionChangedMsg { FocusKey: "explorer" } r =>
///             (this with { Nav = Nav.WithViewport(r.Region.Height, Roots) }, null),
///
///         KeyMsg k =>
///             Nav.HandleKey(k, Roots) is var (nav, load)
///                 ? (this with { Nav = nav }, load is null ? null : FetchChildren(load))
///                 : (this, null),
///
///         // The server answered: put the children in, tell the state it is no longer waiting.
///         ChildrenMsg m =>
///             Reload(TreeNode.WithChildren(Roots, m.Id, m.Children), m.Id),
///         _ => (this, null),
///     };
///     // View: new Tree(Roots, Nav) { FocusKey = "explorer" }
/// }
/// </code>
/// <para>Bindings handled by <see cref="HandleKey"/>, as in the Windows Explorer and VS Code trees:</para>
/// <list type="table">
///   <item><term>Up / Down</term><description>move one row</description></item>
///   <item><term>PageUp / PageDown</term><description>move one viewport, or nothing when the viewport is unknown</description></item>
///   <item><term>Home / End</term><description>first, last visible row</description></item>
///   <item><term>Right</term><description>on a closed node, open it; on an open one, move to its first child; on a leaf, nothing</description></item>
///   <item><term>Left</term><description>on an open node, close it; otherwise move to the parent</description></item>
///   <item><term>Enter / Space</term><description>open a closed node or close an open one; nothing on a leaf</description></item>
/// </list>
/// <para>
/// Keys with Ctrl or Alt are left alone, and so is Tab, which moves focus. Enter toggles but
/// is also yours to read: a model that opens a table on Enter looks at the key before or
/// after calling <see cref="HandleKey"/>.
/// </para>
/// <para>
/// <b>Lazy loading.</b> Opening a node whose <see cref="TreeNode.HasChildren"/> is true and
/// whose <see cref="TreeNode.Children"/> is <c>null</c> returns its id in
/// <see cref="TreeResult.LoadRequested"/> and marks it loading, which draws a "loading…" row
/// under it. The app starts a <see cref="Cmd"/>, and when it answers calls
/// <see cref="TreeNode.WithChildren"/> on its roots and then <see cref="Loaded"/> on the state.
/// If the load fails, call <see cref="Collapse"/> to take the node back to closed.
/// </para>
/// <para>
/// <b>Cost.</b> <see cref="Rows"/> flattens the open part of the tree and the state keeps the
/// result: moving the selection, scrolling and drawing reuse it, and opening or closing a
/// node, or handing in new roots, builds it again. A closed node's subtree is never entered.
/// </para>
/// </remarks>
public sealed record TreeState
{
    private RowCache _cache = new();

    /// <summary>Ids of the open nodes. Ids that no longer exist are harmless, and bring the node back open if they return.</summary>
    public ImmutableHashSet<string> Expanded { get; init; } = ImmutableHashSet<string>.Empty;

    /// <summary>Ids of the open nodes whose children have been asked for and not yet delivered.</summary>
    public ImmutableHashSet<string> Loading { get; init; } = ImmutableHashSet<string>.Empty;

    /// <summary>Id of the highlighted node, or <c>null</c> for none; the first key press then selects one.</summary>
    public string? SelectedId { get; init; }

    /// <summary>
    /// Index of the first visible row. Maintained by every operation that is given the roots
    /// and knows the viewport, so the selection cannot scroll out of sight.
    /// </summary>
    public int ScrollOffset { get; init; }

    /// <summary>Rows visible at once. 0 means not yet known; paging is then a no-op.</summary>
    public int ViewportHeight { get; init; }

    // Where the selection last was in the rows. Used when its id vanishes in a reload: the
    // row that took its place is the nearest sensible choice.
    internal int RowHint { get; init; }

    /// <summary>An empty state: nothing open, nothing selected.</summary>
    public TreeState() { }

    /// <summary>A state with the nodes <paramref name="expanded"/> open and <paramref name="selectedId"/> selected.</summary>
    /// <param name="expanded">Ids of the nodes to open.</param>
    /// <param name="selectedId">Id to select, or <c>null</c>.</param>
    public TreeState(IEnumerable<string> expanded, string? selectedId = null)
    {
        Expanded = [.. expanded];
        SelectedId = selectedId;
    }

    // A with-expression must not share the cache object: two states would then overwrite each
    // other's. The rows it holds are immutable, so they are shared.
    private TreeState(TreeState o)
    {
        Expanded = o.Expanded;
        Loading = o.Loading;
        SelectedId = o.SelectedId;
        ScrollOffset = o.ScrollOffset;
        ViewportHeight = o.ViewportHeight;
        RowHint = o.RowHint;
        _cache = new RowCache { Value = o._cache.Value };
    }

    // Always equal, so the cache is not part of a state's identity.
    private sealed class RowCache
    {
        public TreeRows? Value;
        public override bool Equals(object? obj) => obj is RowCache;
        public override int GetHashCode() => 0;
    }

    // ── Reading ───────────────────────────────────────────────────────────────

    /// <summary>
    /// The visible rows of <paramref name="roots"/> under this state's open set. Reused while
    /// the roots and the open set are the same objects; a closed node's subtree is not entered.
    /// </summary>
    /// <param name="roots">The tree.</param>
    public TreeRows Rows(IReadOnlyList<TreeNode> roots)
    {
        var c = _cache.Value;
        if (c is not null
            && ReferenceEquals(c.Roots, roots)
            && ReferenceEquals(c.Expanded, Expanded)
            && ReferenceEquals(c.Loading, Loading))
            return c;

        var rows = Flatten(roots, Expanded, Loading);
        _cache.Value = rows;
        return rows;
    }

    /// <summary>True when the node <paramref name="id"/> is open.</summary>
    /// <param name="id">The node's id.</param>
    public bool IsExpanded(string id) => Expanded.Contains(id);

    /// <summary>True when the node <paramref name="id"/> has been asked for its children and they have not arrived.</summary>
    /// <param name="id">The node's id.</param>
    public bool IsLoading(string id) => Loading.Contains(id);

    /// <summary>Row index of the selection among <see cref="Rows"/>, or -1 when nothing is selected or it is not visible.</summary>
    /// <param name="roots">The tree.</param>
    public int SelectedIndex(IReadOnlyList<TreeNode> roots) =>
        SelectedId is { } id ? Rows(roots).IndexOf(id) : -1;

    /// <summary>The selected node, or <c>null</c> when nothing is selected or it is not visible.</summary>
    /// <param name="roots">The tree.</param>
    public TreeNode? SelectedNode(IReadOnlyList<TreeNode> roots)
    {
        var rows = Rows(roots);
        return SelectedId is { } id && rows.IndexOf(id) is var i and >= 0 ? rows[i].Node : null;
    }

    /// <summary>The slice of rows a view draws: where to start, and how many.</summary>
    /// <param name="roots">The tree.</param>
    public (int Offset, int Length) VisibleRange(IReadOnlyList<TreeNode> roots)
    {
        int count = Rows(roots).Count;
        int scroll = Math.Clamp(ScrollOffset, 0, Math.Max(0, count - 1));
        int remaining = count - scroll;
        return (scroll, ViewportHeight > 0 ? Math.Min(ViewportHeight, remaining) : remaining);
    }

    // ── The reducer ───────────────────────────────────────────────────────────

    /// <summary>
    /// Apply one key press. The state in the result is this same instance when the key is not
    /// a tree key or would change nothing, so a caller can compare by reference.
    /// </summary>
    /// <param name="key">The key event to interpret.</param>
    /// <param name="roots">The tree the keys act on.</param>
    public TreeResult HandleKey(KeyMsg key, IReadOnlyList<TreeNode> roots)
    {
        if (key is null || key.Ctrl || key.Alt) return new(this, null);

        var rows = Rows(roots);
        int cur = Current(rows);
        int last = rows.Count - 1;

        switch (key.Key)
        {
            case ConsoleKey.UpArrow: return Moved(rows, cur - 1, -1);
            case ConsoleKey.DownArrow: return Moved(rows, cur + 1, +1);
            // A page is the viewport. With none it has no size.
            case ConsoleKey.PageUp: return ViewportHeight > 0 ? Moved(rows, cur - ViewportHeight, -1) : new(this, null);
            case ConsoleKey.PageDown: return ViewportHeight > 0 ? Moved(rows, cur + ViewportHeight, -1) : new(this, null);
            case ConsoleKey.Home: return Moved(rows, 0, +1);
            case ConsoleKey.End: return Moved(rows, last, -1);
        }

        if (cur < 0) return new(this, null);
        var row = rows[cur];
        var node = row.Node!; // Current never lands on a loading row

        switch (key.Key)
        {
            case ConsoleKey.RightArrow:
                if (!node.HasChildren) return new(this, null);
                if (!row.IsExpanded) return Expand(node.Id, roots);
                return cur < last && rows[cur + 1] is { Node: not null } child && child.Parent == cur
                    ? Moved(rows, cur + 1, +1)
                    : new(this, null);

            case ConsoleKey.LeftArrow:
                if (row.IsExpanded) return new(Collapse(node.Id, roots), null);
                return row.Parent >= 0 ? Moved(rows, row.Parent, -1) : new(this, null);

            case ConsoleKey.Enter:
            case ConsoleKey.Spacebar:
                return Toggle(node.Id, roots);
        }

        // Some terminals report a space as a character with no key.
        if (key.Character == ' ') return Toggle(node.Id, roots);
        return new(this, null);
    }

    // ── Explicit operations ───────────────────────────────────────────────────

    /// <summary>
    /// Open the node <paramref name="id"/>. When its children are <c>null</c> and it is not
    /// already loading, the id comes back in <see cref="TreeResult.LoadRequested"/>. A node
    /// with no children, or an id that is not in the tree, changes nothing.
    /// </summary>
    /// <param name="id">The node to open.</param>
    /// <param name="roots">The tree.</param>
    public TreeResult Expand(string id, IReadOnlyList<TreeNode> roots)
    {
        var rows = Rows(roots);
        int at = rows.IndexOf(id);
        var node = at >= 0 ? rows[at].Node : TreeNode.Find(roots, id);
        if (node is null || !node.HasChildren) return new(this, null);

        bool load = node.Children is null && !Loading.Contains(id);
        var expanded = Expanded.Add(id);
        var loading = load ? Loading.Add(id) : Loading;
        if (ReferenceEquals(expanded, Expanded) && ReferenceEquals(loading, Loading)) return new(this, null);
        return new(this with { Expanded = expanded, Loading = loading }, load ? id : null);
    }

    /// <summary>
    /// Close the node <paramref name="id"/>, and stop waiting for its children. A selection
    /// inside it moves to the node itself.
    /// </summary>
    /// <param name="id">The node to close.</param>
    /// <param name="roots">The tree.</param>
    public TreeState Collapse(string id, IReadOnlyList<TreeNode> roots)
    {
        if (!Expanded.Contains(id) && !Loading.Contains(id)) return this;

        var next = this with { Expanded = Expanded.Remove(id), Loading = Loading.Remove(id) };
        var rows = next.Rows(roots);
        int selected = SelectedId is { } s ? rows.IndexOf(s) : -1;
        if (selected >= 0) return next.Reconcile(rows, selected);

        // The selection was inside the subtree that just closed.
        int at = rows.IndexOf(id);
        return at >= 0 ? next.Reconcile(rows, at) : next.Reconcile(rows, Math.Clamp(RowHint, 0, rows.Count - 1));
    }

    /// <summary>Open the node if it is closed, close it if it is open.</summary>
    /// <param name="id">The node to toggle.</param>
    /// <param name="roots">The tree.</param>
    public TreeResult Toggle(string id, IReadOnlyList<TreeNode> roots)
    {
        if (!Expanded.Contains(id)) return Expand(id, roots);
        return new(Collapse(id, roots), null);
    }

    /// <summary>
    /// Select the visible node <paramref name="id"/>, scrolling it into view. An id that is
    /// not visible changes nothing; <see cref="Reveal"/> opens the way first.
    /// </summary>
    /// <param name="id">The node to select.</param>
    /// <param name="roots">The tree.</param>
    public TreeState Select(string id, IReadOnlyList<TreeNode> roots)
    {
        var rows = Rows(roots);
        int at = rows.IndexOf(id);
        return at < 0 ? this : Reconcile(rows, at);
    }

    /// <summary>
    /// Open every ancestor of the loaded node <paramref name="id"/> and select it. An id
    /// that is not among the loaded nodes changes nothing.
    /// </summary>
    /// <param name="id">The node to show.</param>
    /// <param name="roots">The tree.</param>
    public TreeState Reveal(string id, IReadOnlyList<TreeNode> roots)
    {
        var path = new List<string>();
        if (!FindPath(roots, id, path)) return this;

        var expanded = Expanded;
        foreach (var ancestor in path) expanded = expanded.Add(ancestor);
        var next = ReferenceEquals(expanded, Expanded) ? this : this with { Expanded = expanded };
        return next.Select(id, roots);
    }

    /// <summary>Open every node in <paramref name="ids"/>, for a tree that starts partly open. Lazy nodes are not loaded; use <see cref="Expand"/> for that.</summary>
    /// <param name="ids">Ids to open.</param>
    public TreeState WithExpanded(IEnumerable<string> ids)
    {
        var expanded = Expanded.Union(ids);
        return ReferenceEquals(expanded, Expanded) ? this : this with { Expanded = expanded };
    }

    /// <summary>
    /// The tree was replaced — reloaded, filtered, children added. The selection stays on
    /// its node when the id still exists; otherwise it lands on the row that took its place,
    /// or the last row, or nothing in an empty tree. Scroll is brought back in range.
    /// Operations given the roots do this themselves; call it when the roots change without one.
    /// </summary>
    /// <param name="roots">The new tree.</param>
    public TreeState WithRoots(IReadOnlyList<TreeNode> roots)
    {
        var rows = Rows(roots);
        if (rows.Count == 0)
            return SelectedId is null && ScrollOffset == 0 && RowHint == 0 ? this : this with { SelectedId = null, ScrollOffset = 0, RowHint = 0 };
        return Settled(rows);
    }

    /// <summary>
    /// The children of <paramref name="id"/> have arrived in <paramref name="roots"/>: stop
    /// showing "loading…" and reconcile with the new tree.
    /// </summary>
    /// <param name="id">The node that was loaded.</param>
    /// <param name="roots">The tree after <see cref="TreeNode.WithChildren"/>.</param>
    public TreeState Loaded(string id, IReadOnlyList<TreeNode> roots) =>
        (Loading.Contains(id) ? this with { Loading = Loading.Remove(id) } : this).WithRoots(roots);

    /// <summary>
    /// The visible row count changed — a resize, or a layout that finally knows its region.
    /// With <paramref name="roots"/>, scroll is adjusted to keep the selection visible; without,
    /// it is left as it is, and the next operation or the widget does so.
    /// </summary>
    /// <param name="rows">Rows visible at once.</param>
    /// <param name="roots">The tree, to re-scroll against.</param>
    public TreeState WithViewport(int rows, IReadOnlyList<TreeNode>? roots = null)
    {
        int v = Math.Max(0, rows);
        var next = v == ViewportHeight ? this : this with { ViewportHeight = v };
        if (roots is null) return next;
        var r = next.Rows(roots);
        return r.Count == 0 ? next : next.Settled(r);
    }

    // ── Internals ─────────────────────────────────────────────────────────────

    // Row index of the selection. -1 when nothing is selected or the tree is empty. When the
    // id has gone, the row that now sits where it was.
    private int Current(TreeRows rows)
    {
        if (rows.Count == 0 || SelectedId is not { } id) return -1;
        int at = rows.IndexOf(id);
        if (at >= 0) return at;
        return Settle(rows, Math.Clamp(RowHint, 0, rows.Count - 1), -1);
    }

    // The loading row cannot be selected; it always follows its parent, so stepping back
    // from it lands on a real node, and stepping forward may run out of rows.
    private static int Settle(TreeRows rows, int target, int direction)
    {
        target = Math.Clamp(target, 0, rows.Count - 1);
        if (rows[target].Node is not null) return target;
        int forward = target + 1;
        return direction > 0 && forward < rows.Count ? forward : target - 1;
    }

    // Selection and scroll made consistent with `rows` without choosing a selection: a state
    // with nothing selected keeps it that way.
    private TreeState Settled(TreeRows rows)
    {
        int cur = Current(rows);
        if (cur >= 0) return Reconcile(rows, cur);
        int scroll = NormalizeScroll(rows.Count, 0, ScrollOffset, 0);
        return scroll == ScrollOffset ? this : this with { ScrollOffset = scroll };
    }

    private TreeResult Moved(TreeRows rows, int target, int direction)
    {
        if (rows.Count == 0) return new(this, null);
        int to = Settle(rows, target, direction);
        return new(Reconcile(rows, to), null);
    }

    // The state with row `index` selected and the scroll made consistent. Same instance if
    // nothing differs.
    private TreeState Reconcile(TreeRows rows, int index)
    {
        if (rows.Count == 0) return this;
        index = Settle(rows, index, -1);
        string id = rows[index].Node!.Id;
        int scroll = NormalizeScroll(rows.Count, index, ScrollOffset, ViewportHeight);
        if (string.Equals(SelectedId, id, StringComparison.Ordinal) && scroll == ScrollOffset && RowHint == index)
            return this;
        return this with { SelectedId = id, ScrollOffset = scroll, RowHint = index };
    }

    internal static int NormalizeScroll(int count, int selected, int scroll, int viewport)
    {
        // With a viewport the last useful offset is count - viewport; without one, all that
        // can be said is that the offset names a real row.
        int max = viewport > 0 ? Math.Max(0, count - viewport) : Math.Max(0, count - 1);
        scroll = Math.Clamp(scroll, 0, max);
        return ListState.EnsureVisible(selected, scroll, viewport);
    }

    private static bool FindPath(IReadOnlyList<TreeNode> list, string id, List<string> path)
    {
        foreach (var n in list)
        {
            if (string.Equals(n.Id, id, StringComparison.Ordinal)) return true;
            if (n.Children is { } c)
            {
                path.Add(n.Id);
                if (FindPath(c, id, path)) return true;
                path.RemoveAt(path.Count - 1);
            }
        }
        return false;
    }

    private readonly record struct Frame(IReadOnlyList<TreeNode> List, int Next, int Parent, int Depth);

    // Entered only for open nodes, so the work is the rows produced. An explicit stack keeps a
    // chain thousands deep off the call stack.
    private static TreeRows Flatten(IReadOnlyList<TreeNode> roots, ImmutableHashSet<string> expanded, ImmutableHashSet<string> loading)
    {
        var rows = new List<TreeRow>(Math.Max(4, roots.Count));
        var stack = new List<Frame>(8) { new(roots, 0, -1, 0) };

        while (stack.Count > 0)
        {
            int top = stack.Count - 1;
            var f = stack[top];
            if (f.Next >= f.List.Count)
            {
                stack.RemoveAt(top);
                continue;
            }
            stack[top] = f with { Next = f.Next + 1 };

            var node = f.List[f.Next];
            bool open = node.HasChildren && expanded.Contains(node.Id);
            rows.Add(new TreeRow(node, f.Depth, f.Parent, f.Next == f.List.Count - 1, open));
            if (!open) continue;

            int me = rows.Count - 1;
            if (node.Children is { } children)
            {
                if (children.Count > 0) stack.Add(new Frame(children, 0, me, f.Depth + 1));
            }
            else if (loading.Contains(node.Id))
            {
                rows.Add(new TreeRow(null, f.Depth + 1, me, true, false));
            }
        }

        return new TreeRows([.. rows], roots, expanded, loading);
    }
}
