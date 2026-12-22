using ConsoleForge.Layout;
using ConsoleForge.Styling;

namespace ConsoleForge.Widgets;

/// <summary>
/// A widget drawn over everything beneath it, hanging off one cell of the screen: the list
/// of completions under the text cursor, a dropdown under its button, a tooltip over a
/// word. Put it in the top layer of a <see cref="ZStack"/> while it is open and leave it
/// out when it is closed.
/// <code>
/// new ZStack([
///     editorLayout,
///     completions is [] ? new TextBlock("") : new Popup(
///         new BorderBox(body: new List(completions) { SelectedIndex = picked }),
///         anchorKey: "editor")
///     {
///         AnchorText = (cursorRow, wordStart),
///         ChildWidth = 24,
///         ChildHeight = Math.Min(completions.Count, 8) + 2,
///     },
/// ])
/// </code>
/// </summary>
/// <remarks>
/// <para><b>The anchor</b> is one cell. By default it is <see cref="AnchorCol"/> and
/// <see cref="AnchorRow"/> from the popup's own top-left corner, which under a full-screen
/// <see cref="ZStack"/> is the screen's. Set <see cref="AnchorKey"/> and they count from
/// the top-left of the keyed widget instead (its <see cref="IFocusable.FocusKey"/>), found
/// while the layout is resolved: it follows the widget when it moves or resizes, in the
/// same frame, with no <see cref="Core.RegionChangedMsg"/> round trip. With
/// <see cref="AnchorText"/> too, the keyed widget is asked where that line and column are
/// drawn (<see cref="ITextLocator"/>; <see cref="TextArea"/> implements it), so the model
/// passes the position in the text it already holds and scrolling, a gutter and wide
/// characters are the widget's business.</para>
/// <para><b>Placement</b> — see <see cref="Place"/>: below the anchor cell, above it when
/// <see cref="Body"/> does not fit below and fits above, shifted left to stay inside the
/// popup's region, and clamped to what is left of the region when it fits neither way. The
/// region is the one the popup is allocated — the whole terminal in a ZStack layer — so
/// the popup never leaves the screen.</para>
/// <para><b>Hidden</b> — nothing is drawn, and nothing is laid out, when
/// <see cref="Body"/> is null, when no widget has <see cref="AnchorKey"/>, when the anchor
/// cell is not in the part of the keyed widget that is on screen (the cursor scrolled out
/// of view), or when there is no room for even one row.</para>
/// <para><b>Size</b> — <see cref="ChildWidth"/> and <see cref="ChildHeight"/>, else what
/// <see cref="Body"/> asks for as <see cref="Center"/> reads it (a flex body asks for the
/// whole region, which then shrinks to the room there is), limited by
/// <see cref="MaxWidth"/> and <see cref="MaxHeight"/>. A <see cref="List"/> does not
/// measure itself, so give a list's popup its size.</para>
/// <para><b>Focus</b> — a popup takes none: keys stay with the widget being edited, and the
/// model, which knows the popup is open, sends Up, Down, Enter, Tab and Escape to the
/// <see cref="Core.ListState"/> behind it. A <see cref="List"/> with no
/// <see cref="List.FocusKey"/> is outside the focus order, which is what makes that work;
/// <see cref="Core.FocusManager"/> still traverses the body, so a keyed widget in it can be
/// focused while the popup is in the tree.</para>
/// <para><b>Pointer</b> — the popup covers only its placed region: a click there reaches
/// nothing beneath it, a click anywhere else goes to the layers below as if the popup
/// were not there. A keyed <see cref="List"/> in the body is focused and reported by its
/// region like any other, and <see cref="Core.ListState.HandleMouse"/> turns the click into a
/// selection, so choosing an item by click is a line in the model's <c>Update</c>.</para>
/// <para><b>Cache</b> — a popup is drawn afresh every frame, and a keyed one keeps any
/// panel around it out of the widget cache too, since where it goes depends on a widget
/// the cache does not watch. A keyed popup in a stored panel therefore costs that panel's
/// reuse; put it in a top <see cref="ZStack"/> layer instead.</para>
/// </remarks>
public sealed record Popup : IWidget, ISingleBodyWidget, IAnchoredLayer, IPointerOpaque
{
    /// <summary>Object-initializer constructor; all properties default.</summary>
    public Popup() { }

    /// <summary>Positional constructor for inline usage.</summary>
    /// <param name="body">What to draw; usually a <see cref="List"/> in a <see cref="BorderBox"/>.</param>
    /// <param name="anchorKey">Focus key of the widget to hang off, or null for the popup's own region.</param>
    /// <param name="anchorCol">Columns right of the anchor origin.</param>
    /// <param name="anchorRow">Rows below the anchor origin.</param>
    public Popup(IWidget? body, string? anchorKey = null, int anchorCol = 0, int anchorRow = 0)
    {
        Body = body;
        AnchorKey = anchorKey;
        AnchorCol = anchorCol;
        AnchorRow = anchorRow;
    }

    /// <summary>
    /// Width constraint of the <em>outer</em> region the popup is placed in and clamped to,
    /// not of the popup. Flex, so under a <see cref="ZStack"/> that is the whole terminal.
    /// </summary>
    public SizeConstraint Width { get; init; } = SizeConstraint.Flex(1);
    /// <summary>Height constraint of the <em>outer</em> region; see <see cref="Width"/>.</summary>
    public SizeConstraint Height { get; init; } = SizeConstraint.Flex(1);

    /// <summary>
    /// Fills the placed region before <see cref="Body"/> draws, so whatever the body leaves
    /// blank does not show the screen beneath. Inherits the theme's base style.
    /// </summary>
    public Style Style { get; init; } = Style.Default;

    /// <summary>The widget to draw.</summary>
    public IWidget? Body { get; init; }

    /// <summary>
    /// Focus key of the widget the anchor is measured from. Null, the default, measures
    /// from this popup's own top-left corner.
    /// </summary>
    public string? AnchorKey { get; init; }

    /// <summary>
    /// Columns from the anchor origin to the anchor cell; with <see cref="AnchorText"/>, from
    /// the text position to the anchor cell instead. Default 0.
    /// </summary>
    public int AnchorCol { get; init; }

    /// <summary>Rows from the anchor origin to the anchor cell; see <see cref="AnchorCol"/>. Default 0.</summary>
    public int AnchorRow { get; init; }

    /// <summary>
    /// A line and column of the text in the keyed widget, as the model holds them. When set
    /// with <see cref="AnchorKey"/>, the anchor cell is where the widget draws that position,
    /// and <see cref="AnchorCol"/> and <see cref="AnchorRow"/> become a nudge from it —
    /// <c>AnchorCol = -1</c> lines the text of a bordered list up with the word, even at the
    /// widget's left edge. The popup is hidden while the position is out of view, and if the
    /// widget cannot say where it is (it is not an <see cref="ITextLocator"/>). Ignored
    /// without a key.
    /// </summary>
    public (int Row, int Col)? AnchorText { get; init; }

    /// <summary>Which side of the anchor cell to try first. <see cref="PopupSide.Below"/> by default.</summary>
    public PopupSide Prefer { get; init; } = PopupSide.Below;

    /// <summary>Columns for the popup. Null, the default, is what <see cref="Body"/> asks for.</summary>
    public int? ChildWidth { get; init; }

    /// <summary>Rows for the popup. Null, the default, is what <see cref="Body"/> asks for.</summary>
    public int? ChildHeight { get; init; }

    /// <summary>The most columns the popup takes, whatever the body asks for. Null is no limit beyond the region.</summary>
    public int? MaxWidth { get; init; }

    /// <summary>The most rows the popup takes, whatever the body asks for. Null is no limit beyond the region.</summary>
    public int? MaxHeight { get; init; }

    // ── Placement ────────────────────────────────────────────────────────────

    /// <summary>
    /// Where a <paramref name="width"/> by <paramref name="height"/> box goes when it hangs
    /// off the cell (<paramref name="anchorCol"/>, <paramref name="anchorRow"/>) inside
    /// <paramref name="bounds"/>: the one copy of the rules, used by layout, rendering and
    /// hit-testing alike, and public so a model can predict it.
    /// <list type="number">
    /// <item>The box is no larger than <paramref name="bounds"/>.</item>
    /// <item>Vertically it sits wholly below the anchor row, or wholly above it, never over
    /// it. The <paramref name="prefer"/>red side wins if the box fits there; else the other
    /// if it fits; else the side with more room, with the box cut to it.</item>
    /// <item>Horizontally its left edge is the anchor column, moved left as far as it takes
    /// to keep the right edge inside <paramref name="bounds"/>.</item>
    /// </list>
    /// </summary>
    /// <returns>
    /// The region, or null when nothing is drawn: the anchor cell is outside
    /// <paramref name="bounds"/>, or the box is empty, or there is no row left beside the
    /// anchor row.
    /// </returns>
    /// <param name="bounds">Where the box may go: normally the whole terminal.</param>
    /// <param name="anchorCol">Column of the anchor cell, absolute.</param>
    /// <param name="anchorRow">Row of the anchor cell, absolute.</param>
    /// <param name="width">Columns wanted.</param>
    /// <param name="height">Rows wanted.</param>
    /// <param name="prefer">The side to try first.</param>
    public static Region? Place(
        Region bounds, int anchorCol, int anchorRow, int width, int height,
        PopupSide prefer = PopupSide.Below)
    {
        if (!bounds.Contains(anchorCol, anchorRow)) return null;

        int w = Math.Min(width, bounds.Width);
        int h = height;
        if (w <= 0 || h <= 0) return null;

        int below = bounds.Row + bounds.Height - (anchorRow + 1);
        int above = anchorRow - bounds.Row;

        bool useBelow;
        if (prefer == PopupSide.Below)
            useBelow = h <= below || (h > above && below >= above);
        else
            useBelow = h > above && (h <= below || below > above);

        int room = useBelow ? below : above;
        h = Math.Min(h, room);
        if (h <= 0) return null;

        int col = Math.Max(bounds.Col, Math.Min(anchorCol, bounds.Col + bounds.Width - w));
        return new Region(col, useBelow ? anchorRow + 1 : anchorRow - h, w, h);
    }

    /// <summary>
    /// Where <see cref="Body"/> goes inside <paramref name="outer"/> given
    /// <paramref name="layout"/>, or null when the popup is hidden. The layout is needed
    /// only with an <see cref="AnchorKey"/>.
    /// </summary>
    internal Region? Locate(Region outer, ResolvedLayout? layout)
    {
        if (Body is null || outer.Width <= 0 || outer.Height <= 0) return null;

        int anchorCol = outer.Col + AnchorCol, anchorRow = outer.Row + AnchorRow;
        if (AnchorKey is { } key)
        {
            if (layout is null || !layout.TryGetKeyed(key, out var anchor, out var anchorRegion)) return null;

            // The target is the cell the popup is about: the offset, or the text position.
            // With a text position the offset only nudges where the popup is placed from it,
            // so a nudge off the widget's edge does not read as the target being off it.
            int targetCol = anchorRegion.Col + AnchorCol, targetRow = anchorRegion.Row + AnchorRow;
            int nudgeCol = 0, nudgeRow = 0;
            if (AnchorText is { } text)
            {
                if (anchor is not ITextLocator locator) return null;
                var (c, r) = locator.LocateText(text.Row, text.Col, anchorRegion);
                (nudgeCol, nudgeRow) = (AnchorCol, AnchorRow);
                targetCol = anchorRegion.Col + c;
                targetRow = anchorRegion.Row + r;
            }

            // The cell of a widget scrolled out of view lies over some other widget; a
            // popup there would point at nothing.
            var visible = layout.GetVisibleRegion(anchor) ?? anchorRegion;
            if (!visible.Contains(targetCol, targetRow)) return null;
            anchorCol = targetCol + nudgeCol;
            anchorRow = targetRow + nudgeRow;
        }

        int w = ChildWidth ?? 0, h = ChildHeight ?? 0;
        if (ChildWidth is null || ChildHeight is null)
        {
            var desired = LayoutSolver.DesiredSize(
                Body, outer.Width, outer.Height,
                flexWidth: outer.Width, flexHeight: outer.Height);
            w = ChildWidth ?? desired.Width;
            h = ChildHeight ?? desired.Height;
        }
        if (MaxWidth is { } maxW) w = Math.Min(w, maxW);
        if (MaxHeight is { } maxH) h = Math.Min(h, maxH);

        return Place(outer, anchorCol, anchorRow, w, h, Prefer);
    }

    Region? IAnchoredLayer.LocateBody(Region outer, ResolvedLayout layout) => Locate(outer, layout);

    /// <inheritdoc/>
    /// <remarks>
    /// Without the finished layout there is nothing to resolve an <see cref="AnchorKey"/>
    /// against, so this is only right for a popup anchored to its own region; the layout
    /// engine asks the layer itself, with the layout, and so does <see cref="Render"/>.
    /// A keyed popup answers an empty region here.
    /// </remarks>
    Region ISingleBodyWidget.ComputeBodyRegion(Region outer) =>
        Locate(outer, layout: null) ?? new Region(outer.Col, outer.Row, 0, 0);

    /// <inheritdoc/>
    /// <remarks>The placed region, as laid out: the one place the popup can be clicked.</remarks>
    bool IPointerOpaque.BlocksPointerAt(Region region, ResolvedLayout layout, int col, int row) =>
        Body is not null && layout.TryGetRegion(Body, out var placed) && placed.Contains(col, row);

    // ── Render ───────────────────────────────────────────────────────────────

    /// <summary>
    /// Fills the placed region, then draws <see cref="Body"/> in it. Nothing is drawn when
    /// the popup is hidden.
    /// </summary>
    public void Render(IRenderContext ctx)
    {
        if (Body is null) return;

        // A keyed popup's place, or its absence, depends on where another widget is, which
        // the widget cache does not look at: a panel replayed from last frame would keep
        // the old one. Hidden counts too — a popup whose anchor appears next frame.
        if (AnchorKey is not null)
        {
            switch (ctx)
            {
                case RenderContext root: root.MarkOpenRendersUnservable(); break;
                case SubRenderContext open: open.MarkOpenRendersUnservable(); break;
            }
        }

        if (Locate(ctx.Region, ctx.Layout) is not { } placed) return;

        var sub = new SubRenderContext(ctx, placed);
        var fillStyle = Style.Inherit(ctx.Theme.BaseStyle);
        var blank = TextUtils.Spaces(placed.Width);
        for (var r = 0; r < placed.Height; r++)
            sub.Write(placed.Col, placed.Row + r, blank, fillStyle);
        Body.Render(sub);
    }
}

/// <summary>Which side of the anchor cell a <see cref="Popup"/> tries first.</summary>
public enum PopupSide
{
    /// <summary>On the rows under the anchor cell; the default, as a menu opens.</summary>
    Below,
    /// <summary>On the rows over the anchor cell.</summary>
    Above,
}
