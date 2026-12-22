namespace ConsoleForge.Core;

/// <summary>One row of a tree on screen: a node, and where it sits among the rows.</summary>
/// <param name="Node">The node, or <c>null</c> for the "loading…" row under a node being fetched.</param>
/// <param name="Depth">Nesting level; 0 for a root.</param>
/// <param name="Parent">Index of the parent row, or -1 for a root.</param>
/// <param name="IsLast">True when no sibling follows, which decides between <c>├</c> and <c>└</c>.</param>
/// <param name="IsExpanded">True when the node is open and its children follow it.</param>
public readonly record struct TreeRow(TreeNode? Node, int Depth, int Parent, bool IsLast, bool IsExpanded);

/// <summary>
/// The visible rows of a tree, flattened in display order: every root, and the children of
/// every expanded node, depth first. Built by <see cref="TreeState.Rows"/>.
/// </summary>
/// <remarks>
/// Collapsed subtrees are not entered, so building this costs the rows on screen, not the
/// nodes in the tree. It is immutable, and <see cref="TreeState"/> keeps the last one so a
/// key press, a render and the next key press share one.
/// </remarks>
public sealed class TreeRows
{
    private readonly TreeRow[] _rows;
    private Dictionary<string, int>? _index;

    internal TreeRows(TreeRow[] rows, object roots, object expanded, object loading)
    {
        _rows = rows;
        Roots = roots;
        Expanded = expanded;
        Loading = loading;
    }

    // What this was built from, compared by reference: the same inputs give the same rows.
    internal object Roots { get; }
    internal object Expanded { get; }
    internal object Loading { get; }

    /// <summary>Number of visible rows.</summary>
    public int Count => _rows.Length;

    /// <summary>The row at <paramref name="index"/>.</summary>
    /// <param name="index">Zero-based, within <see cref="Count"/>.</param>
    public TreeRow this[int index] => _rows[index];

    /// <summary>Index of the row showing the node <paramref name="id"/>, or -1 when it is not visible.</summary>
    /// <param name="id">The node's id.</param>
    public int IndexOf(string id)
    {
        if (_index is null)
        {
            // Built on first use and shared after: a key press that moves the selection
            // finds its row without a scan, and one that opens a node builds a new set.
            var map = new Dictionary<string, int>(_rows.Length, StringComparer.Ordinal);
            for (int i = 0; i < _rows.Length; i++)
                if (_rows[i].Node is { } n) map.TryAdd(n.Id, i);
            _index = map;
        }
        return _index.TryGetValue(id, out var at) ? at : -1;
    }
}
