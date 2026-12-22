using ConsoleForge.Layout;
using ConsoleForge.Styling;

namespace ConsoleForge.Widgets;

/// <summary>
/// A layout container that arranges child widgets along a given axis.
/// Participates in two-pass layout via <see cref="IContainer"/>.
/// Supports optional scrolling along the main axis.
/// </summary>
public sealed record Container : IWidget, IContainer, IMeasurable, IScrollableContainer
{
    /// <summary>
    /// Primary constructor matching quickstart usage:
    /// <code>
    /// new Container(Axis.Vertical, children)
    /// new Container(Axis.Horizontal, width: SizeConstraint.Fixed(24), children: [...])
    /// </code>
    /// </summary>
    public Container(
        Axis direction,
        IWidget[]? children = null,
        SizeConstraint? width = null,
        SizeConstraint? height = null,
        Style? style = null,
        bool scrollable = false)
    {
        Direction  = direction;
        Children   = children ?? [];
        Width      = width  ?? SizeConstraint.Flex(1);
        Height     = height ?? SizeConstraint.Flex(1);
        if (style is not null) Style = style.Value;
        Scrollable = scrollable;
    }

    // ── IContainer ──────────────────────────────────────────────────────────
    /// <summary>Axis children are stacked along.</summary>
    public Axis Direction { get; init; }
    /// <summary>Child widgets in declaration order.</summary>
    public IReadOnlyList<IWidget> Children { get; init; } = [];

    /// <summary>
    /// Empty cells between each pair of neighbouring children along <see cref="Direction"/>;
    /// none before the first or after the last. 0 by default.
    /// </summary>
    /// <remarks>
    /// Gaps come off the container's space before children are sized, so flex children share
    /// what fixed sizes and gaps leave. <c>Percent</c> and <c>Ratio</c> stay a share of the
    /// whole extent. A child of size zero is still a child: it has a gap on each side. The
    /// gap shows the container's own background; nothing is drawn into it. In a scrollable
    /// container the gaps are part of the content and scroll with it.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
    public int Gap
    {
        get => _gap;
        init => _gap = value >= 0 ? value
            : throw new ArgumentOutOfRangeException(nameof(value), value, "Gap cannot be negative.");
    }
    private readonly int _gap;

    /// <summary>
    /// Where the space the children leave along <see cref="Direction"/> goes:
    /// <see cref="Layout.Justify.Start"/> by default. A flex child takes leftover space
    /// first, so this places fixed, measured and bounded children; a scrollable container
    /// ignores it.
    /// </summary>
    /// <example>
    /// A help line at the bottom of a box, with no spacer:
    /// <code>
    /// new Container(Axis.Vertical, [body, help]) { Justify = Justify.SpaceBetween }
    /// </code>
    /// </example>
    public Justify Justify { get; init; }

    // ── IWidget ─────────────────────────────────────────────────────────────
    /// <inheritdoc/>
    public SizeConstraint Width  { get; init; } = SizeConstraint.Flex(1);
    /// <inheritdoc/>
    public SizeConstraint Height { get; init; } = SizeConstraint.Flex(1);

    // ── Container-specific ──────────────────────────────────────────────────
    /// <summary>Visual style applied as background fill before children render.</summary>
    public Style Style      { get; init; } = Style.Default;
    /// <summary>
    /// When true, children keep their own sizes along the main axis even when together they
    /// overflow the container; the overflow is clipped and scrolled through with
    /// <see cref="ScrollOffset"/>. <c>Auto</c> children are measured without a limit along
    /// that axis, and flex children share only what the viewport has left over.
    /// </summary>
    public bool  Scrollable { get; init; }

    /// <summary>
    /// Row/column offset for scrollable containers. 0-based lines/columns
    /// from the start of the children along the main axis. Clamped when laid out, to
    /// between 0 and the point where the last child's end meets the viewport's, so a
    /// model can add to it freely without knowing how long the content is.
    /// </summary>
    public int ScrollOffset { get; init; }

    // ── Render ───────────────────────────────────────────────────────────────
    /// <summary>
    /// Renders each child into a sub-region computed at render time from
    /// <see cref="IRenderContext.Region"/>. This avoids dependency on
    /// <see cref="ResolvedLayout"/> child regions, which are only valid when
    /// the container sits directly at the layout root (not inside a
    /// <see cref="BorderBox"/> or other non-<see cref="IContainer"/> wrapper).
    /// </summary>

    /// <summary>
    /// Returns <see langword="true"/> for composite widgets whose render cost
    /// justifies cache lookup overhead. Leaf widgets (TextBlock, TextInput, etc.)
    /// render faster than the cache lookup — skip them.
    /// </summary>
    [System.Runtime.CompilerServices.MethodImpl(
        System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool IsComposite(IWidget w) =>
        w is not Popup && w is IContainer or ISingleBodyWidget or ILayeredContainer;

    /// <inheritdoc cref="IMeasurable.Measure"/>
    /// <remarks>
    /// Children are summed along <see cref="Direction"/> and maxed across it, including
    /// their margins and this container's padding.
    /// <para>
    /// A flex child contributes nothing along the stacking axis: flex means "fill what is
    /// left over", which is not a content size. So an <c>Auto</c> container whose children
    /// are all flex measures to zero along that axis — give it a <see cref="SizeConstraint.Fixed"/>
    /// or <see cref="SizeConstraint.Flex"/> size instead. Across the axis a flex child does
    /// take the full width on offer, since that is what it will fill.
    /// </para>
    /// </remarks>
    public Size Measure(int availableWidth, int availableHeight)
    {
        int padH = Style.HasPadding ? Style.PaddingLeft + Style.PaddingRight  : 0;
        int padV = Style.HasPadding ? Style.PaddingTop  + Style.PaddingBottom : 0;

        int innerW = Math.Max(0, availableWidth  - padH);
        int innerH = Math.Max(0, availableHeight - padV);

        bool horizontal = Direction == Axis.Horizontal;
        int alongAvail  = horizontal ? innerW : innerH;
        int crossAvail  = horizontal ? innerH : innerW;

        int along = 0, cross = 0;
        for (var i = 0; i < Children.Count; i++)
        {
            var child = Children[i];
            var st    = child.Style;

            int mAlong = 0, mCross = 0;
            if (st.HasMargin)
            {
                mAlong = horizontal ? st.MarginLeft + st.MarginRight  : st.MarginTop  + st.MarginBottom;
                mCross = horizontal ? st.MarginTop  + st.MarginBottom : st.MarginLeft + st.MarginRight;
            }

            // The gap before this child is already spent when it is measured.
            if (i > 0) along += Gap;
            int alongLeft = Math.Max(0, alongAvail - along - mAlong);
            int crossRoom = Math.Max(0, crossAvail - mCross);

            var desired = LayoutSolver.DesiredSize(
                child,
                availableWidth:  horizontal ? alongLeft : crossRoom,
                availableHeight: horizontal ? crossRoom : alongLeft,
                flexWidth:       horizontal ? 0 : crossRoom,
                flexHeight:      horizontal ? crossRoom : 0);

            along += (horizontal ? desired.Width  : desired.Height) + mAlong;
            cross  = Math.Max(cross, (horizontal ? desired.Height : desired.Width) + mCross);
        }

        return new Size(
            Math.Min(availableWidth,  (horizontal ? along : cross) + padH),
            Math.Min(availableHeight, (horizontal ? cross : along) + padV));
    }

    /// <inheritdoc/>
    public void Render(IRenderContext ctx)
    {
        var region = ctx.Region;
        if (region.Width <= 0 || region.Height <= 0) return;

        // Fill background using theme BaseStyle when the effective style has any properties
        var bgStyle = Style.Inherit(ctx.Theme.BaseStyle);
        if (!bgStyle.Equals(Styling.Style.Default))
        {
            var fill = TextUtils.Spaces(region.Width);
            for (var r = 0; r < region.Height; r++)
                ctx.Write(region.Col, region.Row + r, fill, bgStyle);
        }

        if (Children.Count == 0) return;

        // The layout pass has already placed every child, through the same LayoutSolver
        // call this method would make; read the regions back instead of solving — and
        // measuring every Auto child — a second time per frame. Only when the layout is
        // this tree's and this container is where it says: a container rendered outside
        // the layout pass, or a widget instance used twice, solves for itself below.
        if (TryRenderFromLayout(ctx, region)) return;

        // ── Fast-path gate: no container padding and no child margins ───────────────
        // Pre-check is O(1) + O(n) scan with early exit.
        // When true, falls through to the original compact loop (zero overhead vs baseline).
        if (!Style.HasPadding)
        {
            bool anyMargin = false;
            for (int k = 0; k < Children.Count; k++)
                if (Children[k].Style.HasMargin) { anyMargin = true; break; }

            if (!anyMargin)
            {
                // ── ORIGINAL TIGHT LOOP — exact baseline code ──────────────────
                bool isHO = Direction == Axis.Horizontal;
                int availO = isHO ? region.Width : region.Height;
                var resO = new int[Children.Count];
                // Same clamping as LayoutEngine, so the regions children render into match
                // the ones focus and hit-testing were given. Only the throw differs: the
                // layout pass has already raised it, and doing so again here would turn a
                // frame that could still be drawn into a crash.
                LayoutSolver.ResolveSizes(
                    Children, Direction, availO,
                    crossAvailable: isHO ? region.Height : region.Width,
                    includeMargins: false, throwWhenImpossible: false, resO, Scrollable, Gap);

                int curO = (isHO ? region.Col : region.Row)
                         - (Scrollable ? LayoutSolver.ClampScroll(ScrollOffset, resO, availO, Gap) : 0);
                var justO = Scrollable ? Justify.Start : Justify;
                int leftO = justO == Justify.Start ? 0 : LayoutSolver.Leftover(resO, availO, Gap);
                for (var i = 0; i < Children.Count; i++)
                {
                    int sz = Math.Max(0, resO[i]); if (sz == 0) { curO += Gap; continue; }
                    int atO = curO + LayoutSolver.JustifyShift(justO, i, Children.Count, leftO);
                    Region cr = isHO ? new Region(atO, region.Row, sz, region.Height)
                                     : new Region(region.Col, atO, region.Width, sz);
                    curO += sz + Gap;
                    RenderChild(ctx, Children[i], cr, region);
                }
                return; // ← fast path exits here
            }
        }

        // ── Full path: container padding and/or at least one child has margin ────────
        int cPL = Style.HasPadding ? Style.PaddingLeft   : 0;
        int cPT = Style.HasPadding ? Style.PaddingTop    : 0;
        int cPR = Style.HasPadding ? Style.PaddingRight  : 0;
        int cPB = Style.HasPadding ? Style.PaddingBottom : 0;
        int lW  = region.Width  - cPL - cPR;
        int lH  = region.Height - cPT - cPB;
        if (lW <= 0 || lH <= 0) return;
        int lCol = region.Col + cPL, lRow = region.Row + cPT;
        var lReg = new Region(lCol, lRow, lW, lH);

        bool isH = Direction == Axis.Horizontal;
        int avail = isH ? lW : lH;
        var resolved = new int[Children.Count];
        LayoutSolver.ResolveSizes(
            Children, Direction, avail,
            crossAvailable: isH ? lH : lW,
            includeMargins: true, throwWhenImpossible: false, resolved, Scrollable, Gap);

        // Scrolled children must stop at the padding, not the container's edge.
        var viewCtx = Scrollable ? new SubRenderContext(ctx, lReg) : ctx;
        int cur = (isH ? lCol : lRow) - (Scrollable ? LayoutSolver.ClampScroll(ScrollOffset, resolved, avail, Gap) : 0);
        int cross = isH ? lH : lW, crossO = isH ? lRow : lCol;
        var just = Scrollable ? Justify.Start : Justify;
        int left = just == Justify.Start ? 0 : LayoutSolver.Leftover(resolved, avail, Gap);
        for (var i = 0; i < Children.Count; i++)
        {
            int ts = Math.Max(0, resolved[i]); if (ts == 0) { cur += Gap; continue; }
            int at = cur + LayoutSolver.JustifyShift(just, i, Children.Count, left);
            var cs = Children[i].Style;
            int mS = cs.HasMargin ? (isH ? cs.MarginLeft   : cs.MarginTop)    : 0;
            int mE = cs.HasMargin ? (isH ? cs.MarginRight  : cs.MarginBottom) : 0;
            int cS = cs.HasMargin ? (isH ? cs.MarginTop    : cs.MarginLeft)   : 0;
            int cE = cs.HasMargin ? (isH ? cs.MarginBottom : cs.MarginRight)  : 0;
            Region cr = isH
                ? new Region(at + mS, crossO + cS, Math.Max(0, ts - mS - mE), Math.Max(0, cross - cS - cE))
                : new Region(crossO + cS, at + mS, Math.Max(0, cross - cS - cE), Math.Max(0, ts - mS - mE));
            cur += ts + Gap;
            RenderChild(viewCtx, Children[i], cr, lReg);
        }
    }

    private bool TryRenderFromLayout(IRenderContext ctx, Region region)
    {
        var layout = ctx.Layout;
        if (layout is null || layout.HasDuplicates
            || !layout.TryGetRegion(this, out var placed) || placed != region)
            return false;

        for (int i = 0; i < Children.Count; i++)
            if (!layout.TryGetRegion(Children[i], out _)) return false;

        // Children are clipped to the area inside the padding, as the solving path does.
        var viewport = region;
        if (Style.HasPadding)
        {
            viewport = new Region(region.Col + Style.PaddingLeft, region.Row + Style.PaddingTop,
                Math.Max(0, region.Width  - Style.PaddingLeft - Style.PaddingRight),
                Math.Max(0, region.Height - Style.PaddingTop  - Style.PaddingBottom));
            if (viewport.Width <= 0 || viewport.Height <= 0) return true;
        }
        var viewCtx = Scrollable && Style.HasPadding ? new SubRenderContext(ctx, viewport) : ctx;

        for (int i = 0; i < Children.Count; i++)
        {
            layout.TryGetRegion(Children[i], out var cr);
            RenderChild(viewCtx, Children[i], cr, viewport);
        }
        return true;
    }

    /// <summary>
    /// Render one child at its full region <paramref name="cr"/>, or skip it when none of
    /// it is inside <paramref name="viewport"/>.
    /// </summary>
    /// <remarks>
    /// The child always renders at its whole region, never at the visible part of it: a
    /// child half scrolled out of view must draw its lower half, not squeeze its top half
    /// into the space that is left. The sub-context clips the writes to what is visible.
    /// </remarks>
    private static void RenderChild(IRenderContext ctx, IWidget child, Region cr, Region viewport)
    {
        if (cr.Width <= 0 || cr.Height <= 0 || !Overlaps(cr, viewport)) return;
        // A cache hit re-registers the widget itself; only the miss path registers here.
        if (IsComposite(child) && ctx.TryReuseWidget(child, cr)) return;
        child.Render(new SubRenderContext(ctx, cr));
        if (IsComposite(child)) ctx.RegisterWidget(child, cr);
    }

    private static bool Overlaps(Region a, Region b) =>
        a.Col < b.Col + b.Width  &&
        a.Col + a.Width  > b.Col &&
        a.Row < b.Row + b.Height &&
        a.Row + a.Height > b.Row;

}