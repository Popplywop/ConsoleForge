using ConsoleForge.Styling;

namespace ConsoleForge.Core;

/// <summary>
/// One node of the data a <c>Tree</c> shows: an immutable record, so a reload builds a new
/// root and every untouched subtree is shared with the old one.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Id"/> is what the rest of the framework remembers: <see cref="TreeState"/>
/// keeps the expanded set and the selection by id, so they survive a node being rebuilt, and
/// an id must be unique within the tree it belongs to.
/// </para>
/// <para>
/// Children load lazily. A node with <see cref="HasChildren"/> true and <see cref="Children"/>
/// <c>null</c> is a node the server has children for that the app has not asked for yet;
/// expanding it makes <see cref="TreeState"/> report a load request, and the app answers
/// with <see cref="WithChildren(IReadOnlyList{TreeNode}, string, IReadOnlyList{TreeNode})"/>.
/// </para>
/// </remarks>
/// <param name="Id">Stable identity. Never shown.</param>
/// <param name="Label">The text of the row. Ignored when <see cref="StyledLabel"/> is set.</param>
public sealed record TreeNode(string Id, string Label)
{
    private readonly bool? _hasChildren;

    /// <summary>The label with a style per span, shown in place of <see cref="Label"/> when set.</summary>
    public StyledText? StyledLabel { get; init; }

    /// <summary>A short glyph drawn before the label, such as <c>"▤"</c> for a table. Optional.</summary>
    public string? Icon { get; init; }

    /// <summary>
    /// Text drawn against the right edge of the row — a cost, a row count. It keeps its
    /// width when the label is too long for the row: the label is cut first, down to
    /// <see cref="Widgets.Tree.MinLabelWidth"/> columns, and only then the detail. Ignored when
    /// <see cref="StyledDetail"/> is set.
    /// </summary>
    public string? Detail { get; init; }

    /// <summary>
    /// The detail with a style per span, shown in place of <see cref="Detail"/> when set: a cost
    /// in the warning colour, say. A span takes what it leaves unset from
    /// <see cref="Widgets.Tree.DetailStyle"/>, and a span's colours stay on the selected row as a
    /// <see cref="StyledLabel"/>'s do.
    /// </summary>
    public StyledText? StyledDetail { get; init; }

    /// <summary>Style of the row's text, under the selection and the theme.</summary>
    public Style? Style { get; init; }

    /// <summary>
    /// The children, or <c>null</c> when they have not been loaded. An empty list means
    /// loaded and none.
    /// </summary>
    public IReadOnlyList<TreeNode>? Children { get; init; }

    /// <summary>
    /// Whether the node can be expanded. Unless set, it is true when <see cref="Children"/>
    /// has any. Set it true on a node whose children are not loaded yet.
    /// </summary>
    public bool HasChildren
    {
        get => _hasChildren ?? Children is { Count: > 0 };
        init => _hasChildren = value;
    }

    /// <summary>The detail as plain text, whichever property holds it; <c>null</c> when there is none.</summary>
    public string? DetailText => StyledDetail?.PlainText ?? Detail;

    /// <summary>The label as plain text, whichever property holds it.</summary>
    public string Text => StyledLabel?.PlainText ?? Label;

    /// <summary>
    /// A copy of <paramref name="roots"/> in which the node <paramref name="id"/> has
    /// <paramref name="children"/>, loaded. Only the nodes on the path to it are rebuilt; the
    /// rest are shared. Returns <paramref name="roots"/> itself when no node has that id
    /// (the tree was reloaded before the answer arrived), so a caller can compare references.
    /// </summary>
    /// <remarks>
    /// Only loaded nodes are searched, so the cost follows what has been fetched rather than
    /// what the server holds.
    /// </remarks>
    /// <param name="roots">The tree.</param>
    /// <param name="id">The node that was expanded.</param>
    /// <param name="children">What the server answered; may be empty.</param>
    public static IReadOnlyList<TreeNode> WithChildren(
        IReadOnlyList<TreeNode> roots, string id, IReadOnlyList<TreeNode> children)
        => Replace(roots, id, n => n with { Children = children, HasChildren = children.Count > 0 });

    /// <summary>
    /// A copy of <paramref name="roots"/> in which the node <paramref name="id"/> is rebuilt
    /// by <paramref name="change"/>, sharing everything else. Returns <paramref name="roots"/>
    /// itself when there is no such node.
    /// </summary>
    /// <param name="roots">The tree.</param>
    /// <param name="id">The node to change.</param>
    /// <param name="change">Builds the replacement from the old node.</param>
    public static IReadOnlyList<TreeNode> Replace(
        IReadOnlyList<TreeNode> roots, string id, Func<TreeNode, TreeNode> change)
        => Rebuild(roots, id, change) ?? roots;

    /// <summary>The node <paramref name="id"/> among loaded nodes, or <c>null</c>.</summary>
    /// <param name="roots">The tree.</param>
    /// <param name="id">The id to look for.</param>
    public static TreeNode? Find(IReadOnlyList<TreeNode> roots, string id)
    {
        foreach (var n in roots)
        {
            if (string.Equals(n.Id, id, StringComparison.Ordinal)) return n;
            if (n.Children is { } c && Find(c, id) is { } hit) return hit;
        }
        return null;
    }

    // Null means "not in this subtree", so an unchanged branch costs no allocation.
    private static IReadOnlyList<TreeNode>? Rebuild(IReadOnlyList<TreeNode> list, string id, Func<TreeNode, TreeNode> change)
    {
        for (int i = 0; i < list.Count; i++)
        {
            var n = list[i];
            TreeNode? next = null;
            if (string.Equals(n.Id, id, StringComparison.Ordinal))
                next = change(n);
            else if (n.Children is { } c && Rebuild(c, id, change) is { } rebuilt)
                next = n with { Children = rebuilt };

            if (next is null) continue;
            var copy = new TreeNode[list.Count];
            for (int j = 0; j < copy.Length; j++) copy[j] = list[j];
            copy[i] = next;
            return copy;
        }
        return null;
    }
}
