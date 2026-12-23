using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;

namespace ConsoleForge.Widgets;

/// <summary>
/// A tree of <see cref="TreeNode"/>s: expand glyphs, indent guides, an optional icon and
/// right-aligned detail per row, and a highlighted selection. Nodes can load their children
/// lazily.
/// </summary>
/// <remarks>
/// <para>
/// The widget draws; <see cref="TreeState"/> decides. Which nodes are open, which one is
/// selected and where the view starts all live in the state, which the model keeps, and every
/// key goes to <see cref="TreeState.HandleKey"/>. <see cref="Update"/> only carries that across
/// for a model that stores the widget.
/// </para>
/// <para>
/// A tree is a focus target only once it has a <see cref="FocusKey"/>. With one it joins the
/// Tab order, takes a click, and the framework sends a <see cref="RegionChangedMsg"/> for its
/// key, whose height is the number of rows to give <see cref="TreeState.WithViewport"/>:
/// </para>
/// <code>
/// RegionChangedMsg { FocusKey: "explorer" } r =>
///     (this with { Nav = Nav.WithViewport(r.Region.Height, Roots) }, null),
/// // View: Focus.Bind(new Tree(Roots, Nav), "explorer")
/// </code>
/// <para>
/// Only the rows in the viewport are drawn, and finding them costs the rows that are open,
/// never the nodes behind a closed one. The tree does not respond to the mouse.
/// </para>
/// </remarks>
public sealed record Tree : IFocusable
{
    // ── IFocusable ───────────────────────────────────────────────────────────
    /// <inheritdoc/>
    public bool HasFocus { get; init; }

    /// <summary>
    /// Opt-in focus key. Null, the default, leaves the tree out of the focus order, out of
    /// click-to-focus and out of <see cref="RegionChangedMsg"/> reporting. While it has focus
    /// the selected row is drawn over <see cref="Theme.FocusedStyle"/> as a <see cref="List"/>'s is.
    /// </summary>
    public string? FocusKey { get; init; }

    // ── IWidget ─────────────────────────────────────────────────────────────
    /// <inheritdoc/>
    public SizeConstraint Width { get; init; } = SizeConstraint.Flex(1);
    /// <inheritdoc/>
    public SizeConstraint Height { get; init; } = SizeConstraint.Flex(1);

    // ── Tree-specific ────────────────────────────────────────────────────────
    /// <summary>The top-level nodes. Their descendants hang off <see cref="TreeNode.Children"/>.</summary>
    public IReadOnlyList<TreeNode> Roots { get; init; } = [];

    /// <summary>Open nodes, selection and scroll. The widget reads it; the model changes it.</summary>
    public TreeState State { get; init; } = new();

    /// <summary>Style of unselected rows. Inherits the theme's base style.</summary>
    public Style Style { get; init; } = Style.Default;

    /// <summary>
    /// Style of the selected row. Left unset
    /// (the default), the row is drawn in the theme's <see cref="Theme.SelectedRowStyle"/> while the
    /// widget has the focus (or no <see cref="FocusKey"/>, so nothing else could) and in
    /// <see cref="Theme.SelectedRowInactiveStyle"/> otherwise: a background that keeps each
    /// span's foreground, and reverse video under 256 colours. Set, it is used as given. A node's own style and
    /// the spans of its label and detail keep their foreground colours on the selected row
    /// in the theme's style; a style set here replaces them, as it always did.
    /// </summary>
    public Style SelectedItemStyle { get; init; } = Style.Default;

    /// <summary>Style of indent guides and the "loading…" row. Defaults to faint.</summary>
    public Style GuideStyle { get; init; } = Style.Default.Faint(true);

    /// <summary>
    /// The columns a label keeps before its row's detail is cut: a narrow row shortens the label
    /// first, down to this (or its own width, if shorter), so the detail shows whole while it
    /// can. Defaults to <c>8</c>.
    /// </summary>
    public int MinLabelWidth { get; init; } = 8;

    /// <summary>Style of <see cref="TreeNode.Detail"/> text on an unselected row. Defaults to faint.</summary>
    public Style DetailStyle { get; init; } = Style.Default.Faint(true);

    /// <summary>
    /// Draw box-drawing guides (<c>│ ├─ └─</c>) between a node and its ancestors. When false,
    /// each level is indented by two blank columns.
    /// </summary>
    public bool Guides { get; init; } = true;

    /// <summary>Glyph before an open node. One column wide.</summary>
    public string ExpandedGlyph { get; init; } = "▾";

    /// <summary>Glyph before a closed node that has children. One column wide.</summary>
    public string CollapsedGlyph { get; init; } = "▸";

    /// <summary>Text of the row shown under a node whose children are being fetched.</summary>
    public string LoadingText { get; init; } = "loading…";

    /// <summary>Drawn where a label or detail is cut to fit.</summary>
    public string Ellipsis { get; init; } = "…";

    /// <summary>Blank columns to the left of each row's content. Defaults to <c>1</c>.</summary>
    public int PaddingLeft { get; init; } = 1;

    /// <summary>Blank columns reserved at the right of each row. Defaults to <c>1</c>.</summary>
    public int PaddingRight { get; init; } = 1;

    /// <summary>Object-initializer constructor; all properties default.</summary>
    public Tree() { }

    /// <summary>Positional constructor for inline use.</summary>
    /// <param name="roots">The top-level nodes.</param>
    /// <param name="state">Open nodes, selection and scroll.</param>
    public Tree(IReadOnlyList<TreeNode> roots, TreeState? state = null)
    {
        Roots = roots;
        State = state ?? new TreeState();
    }

    /// <inheritdoc/>
    public IFocusable WithFocus(string key, bool hasFocus) =>
        HasFocus == hasFocus && string.Equals(FocusKey, key, StringComparison.Ordinal)
            ? this
            : this with { FocusKey = key, HasFocus = hasFocus };

    // ── Key handling ─────────────────────────────────────────────────────────
    /// <inheritdoc/>
    /// <remarks>
    /// Delegates to <see cref="TreeState.HandleKey"/>. When the key opens a node whose
    /// children are not loaded, the returned command delivers a
    /// <see cref="TreeLoadRequestedMsg"/>; a model that keeps the <see cref="TreeState"/> itself
    /// reads <see cref="TreeResult.LoadRequested"/> instead.
    /// </remarks>
    public (IFocusable Next, ICmd? Cmd) Update(KeyMsg key)
    {
        var (state, load) = State.HandleKey(key, Roots);
        if (ReferenceEquals(state, State)) return (this, null);
        return (this with { State = state }, load is null ? null : Cmd.Msg(new TreeLoadRequestedMsg(load)));
    }

    // ── Render ───────────────────────────────────────────────────────────────
    /// <inheritdoc/>
    public void Render(IRenderContext ctx)
    {
        var region = ctx.Region;
        if (region.Width <= 0 || region.Height <= 0) return;

        var baseStyle = Style.Inherit(ctx.Theme.BaseStyle);
        // The theme's selected row is a background, so the row's own colours (guides, a
        // node's style, a detail's faintness) still apply on it; an explicit style is
        // taken as before, as the whole look of the row.
        bool themed = SelectedItemStyle.IsEmpty;
        var selectedStyle = themed
            ? ctx.Theme.ResolveSelectedRow(HasFocus || FocusKey is null, ctx.ColorProfile).Inherit(baseStyle)
            : HasFocus
                ? SelectedItemStyle.Inherit(ctx.Theme.FocusedStyle)
                : SelectedItemStyle.Inherit(ctx.Theme.BaseStyle);

        var rows = State.Rows(Roots);
        int selected = State.SelectedId is { } id ? rows.IndexOf(id) : -1;

        // The model keeps scroll in step when it knows the viewport; this makes the drawing
        // right when it does not, and after a reload that shortened the tree.
        int scroll = TreeState.NormalizeScroll(rows.Count, Math.Max(0, selected), State.ScrollOffset,
            selected >= 0 ? region.Height : 0);
        scroll = Math.Min(scroll, Math.Max(0, rows.Count - region.Height));

        var fill = TextUtils.Spaces(region.Width);
        int shown = Math.Min(rows.Count - scroll, region.Height);
        for (int i = 0; i < shown; i++)
        {
            int index = scroll + i;
            var rowStyle = index == selected ? selectedStyle : baseStyle;
            ctx.Write(region.Col, region.Row + i, fill, rowStyle);
            DrawRow(ctx, region, region.Row + i, rows, index, rowStyle, index == selected && !themed);
        }

        for (int i = Math.Max(0, shown); i < region.Height; i++)
            ctx.Write(region.Col, region.Row + i, fill, baseStyle);
    }

    private void DrawRow(IRenderContext ctx, Region region, int y, TreeRows rows, int index, Style rowStyle, bool isSelected)
    {
        var row = rows[index];
        int x = region.Col + Math.Max(0, PaddingLeft);
        int right = region.Col + region.Width - Math.Max(0, PaddingRight);
        if (x >= right) return;

        var guideStyle = isSelected ? rowStyle : GuideStyle.Inherit(rowStyle);

        // Indent: two columns per level, a guide or blanks.
        if (row.Depth > 0)
        {
            Span<bool> continues = row.Depth <= 128 ? stackalloc bool[row.Depth] : new bool[row.Depth];
            // continues[k]: the ancestor at depth k+1 has siblings after it, so its line runs on.
            int ancestor = row.Parent;
            for (int k = row.Depth - 2; k >= 0 && ancestor >= 0; k--)
            {
                continues[k] = !rows[ancestor].IsLast;
                ancestor = rows[ancestor].Parent;
            }

            for (int k = 0; k < row.Depth && x + 2 <= right; k++)
            {
                string cell = !Guides ? "  "
                    : k < row.Depth - 1 ? (continues[k] ? "│ " : "  ")
                    : row.IsLast ? "└─" : "├─";
                ctx.Write(x, y, cell, guideStyle);
                x += 2;
            }
        }
        if (x >= right) return;

        if (row.Node is not { } node)
        {
            // The loading row: no glyph, no icon.
            ctx.Write(x + 2, y, Cut(LoadingText, right - x - 2), guideStyle);
            return;
        }

        if (node.HasChildren && x + 2 <= right)
            ctx.Write(x, y, row.IsExpanded ? ExpandedGlyph : CollapsedGlyph, rowStyle);
        x += 2;
        if (x >= right) return;

        var nodeStyle = isSelected || node.Style is null ? rowStyle : node.Style.Value.Inherit(rowStyle);

        if (node.Icon is { Length: > 0 } icon)
        {
            int iw = TextUtils.VisualWidth(icon);
            if (x + iw + 1 > right) return;
            ctx.Write(x, y, icon, nodeStyle);
            x += iw + 1;
        }

        int remaining = right - x;
        int detailWidth = 0;
        string? detail = node.DetailText;
        if (detail is { Length: > 0 })
        {
            // The label gives way first, down to MinLabelWidth (or what it needs, if less);
            // the detail takes the rest and is cut only when even that is too little.
            int labelFloor = Math.Min(TextUtils.VisualWidth(node.Text), Math.Max(0, MinLabelWidth));
            int room = Math.Max(0, remaining - labelFloor - 1);
            detailWidth = Math.Min(TextUtils.VisualWidth(detail), room);
        }
        int labelWidth = remaining - (detailWidth > 0 ? detailWidth + 1 : 0);

        if (labelWidth > 0) DrawText(ctx, x, y, node.Text, node.StyledLabel, labelWidth, nodeStyle);
        if (detailWidth > 0)
            DrawText(ctx, right - detailWidth, y, detail!, node.StyledDetail, detailWidth,
                isSelected ? rowStyle : DetailStyle.Inherit(rowStyle));
    }

    // One cut-with-ellipsis rule for labels and details, plain or styled.
    private void DrawText(IRenderContext ctx, int x, int y, string plain, StyledText? styled, int width, Style style)
    {
        if (styled is not null)
        {
            if (TextUtils.VisualWidth(plain) <= width)
            {
                StyledWriter.WriteLine(ctx, x, y, styled, 0, plain.Length, width, style, out _);
                return;
            }
            int room = Math.Max(0, width - TextUtils.VisualWidth(Ellipsis));
            int written = StyledWriter.WriteLine(ctx, x, y, styled, 0, plain.Length, room, style, out _);
            ctx.Write(x + written, y, TextUtils.TruncateToWidth(Ellipsis, width - written), style);
            return;
        }

        ctx.Write(x, y, Cut(plain, width), style);
    }

    // The text, or as much of it as leaves room for the ellipsis.
    private string Cut(string text, int width)
    {
        if (width <= 0) return string.Empty;
        if (TextUtils.VisualWidth(text) <= width) return text;
        int ew = TextUtils.VisualWidth(Ellipsis);
        return width <= ew ? TextUtils.TruncateToWidth(Ellipsis, width) : TextUtils.TruncateToWidth(text, width - ew) + Ellipsis;
    }
}

/// <summary>
/// Raised by <see cref="Tree.Update"/> when a key opened a node whose children are not loaded.
/// Answer with <see cref="TreeNode.WithChildren"/> on the model's roots and
/// <see cref="TreeState.Loaded"/> on its state.
/// </summary>
/// <param name="Id">The <see cref="TreeNode.Id"/> of the node to load.</param>
public sealed record TreeLoadRequestedMsg(string Id) : IMsg;
