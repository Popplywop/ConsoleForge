using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;

namespace ConsoleForge.Widgets;

/// <summary>
/// A scrollable list widget that displays items and highlights the selected one.
/// Dispatches <see cref="ListItemSelectedMsg"/> when the user presses Enter.
/// </summary>
public sealed record List : IFocusable
{
    // ── IFocusable ───────────────────────────────────────────────────────────
    /// <inheritdoc/>
    public bool HasFocus { get; init; }

    /// <inheritdoc/>
    public string? FocusKey { get; init; }

    // ── IWidget ─────────────────────────────────────────────────────────────
    /// <inheritdoc/>
    public SizeConstraint Width { get; init; } = SizeConstraint.Flex(1);
    /// <inheritdoc/>
    public SizeConstraint Height { get; init; } = SizeConstraint.Flex(1);

    // ── List-specific ────────────────────────────────────────────────────────
    /// <summary>The display strings shown in the list. Ignored when <see cref="StyledItems"/> is set.</summary>
    public IReadOnlyList<string> Items { get; init; } = [];
    /// <summary>
    /// Items whose spans each have a style, shown in place of <see cref="Items"/> when set.
    /// A span takes what its style leaves unset from the row's style, so the selected row
    /// keeps its highlight; <see cref="ListItemSelectedMsg"/> carries the item's
    /// <see cref="StyledText.PlainText"/>.
    /// </summary>
    public IReadOnlyList<StyledText>? StyledItems { get; init; }

    // The list on screen, whichever property holds it.
    private int ItemCount => StyledItems?.Count ?? Items.Count;
    private string ItemText(int index) => StyledItems is { } styled ? styled[index].PlainText : Items[index];
    /// <summary>
    /// Zero-based index of the currently highlighted item, or -1 for none: the list draws
    /// every row in <see cref="Style"/>, Enter does nothing, and Down (or Up, Home) marks the
    /// first row. Since an unset <see cref="SelectedItemStyle"/> means the theme's row, -1
    /// is how a list shows nothing chosen.
    /// </summary>
    public int SelectedIndex { get; init; }
    /// <summary>Visual style for unselected rows. Inherits theme base style when no properties set.</summary>
    public Style Style { get; init; } = Style.Default;
    /// <summary>
    /// Visual style applied to the highlighted row. Left unset
    /// (the default), the row is drawn in the theme's <see cref="Theme.SelectedRowStyle"/> while the
    /// widget has the focus (or no <see cref="FocusKey"/>, so nothing else could) and in
    /// <see cref="Theme.SelectedRowInactiveStyle"/> otherwise: a background that keeps each
    /// span's foreground, and reverse video under 256 colours. Set, it is used as given.
    /// </summary>
    public Style SelectedItemStyle { get; init; } = Style.Default;
    /// <summary>
    /// Number of blank columns inserted to the left of each item's text.
    /// Provides breathing room when the list is placed inside a <see cref="BorderBox"/>.
    /// Defaults to <c>1</c>.
    /// </summary>
    public int PaddingLeft { get; init; } = 1;
    /// <summary>
    /// Number of blank columns reserved to the right of each item's text.
    /// Defaults to <c>0</c>.
    /// </summary>
    public int PaddingRight { get; init; } = 0;

    /// <summary>
    /// Zero-based index of the first item rendered in the viewport.
    /// The widget cannot maintain this — it has no viewport until render time — so a
    /// model updates it with <see cref="ComputeScrollOffset"/> after storing the widget
    /// <see cref="Update"/> returned, or holds a <see cref="ListState"/> instead and lets
    /// it keep scroll and selection consistent.
    /// </summary>
    public int ScrollOffset { get; init; }

    /// <summary>Object-initializer constructor; all properties default.</summary>
    public List() { }

    /// <summary>
    /// Positional constructor for inline usage.
    /// </summary>
    /// <param name="items">Display strings to show.</param>
    /// <param name="selectedIndex">Initially highlighted row index (clamped), or -1 (any negative) for none.</param>
    /// <param name="style">Optional style for unselected rows.</param>
    /// <param name="selectedItemStyle">Optional style for the highlighted row.</param>
    /// <param name="paddingLeft">
    ///   Blank columns inserted to the left of each item's text.
    ///   Provides breathing room when the list is placed inside a <see cref="BorderBox"/>.
    ///   Defaults to <c>1</c>.
    /// </param>
    /// <param name="paddingRight">
    ///   Blank columns reserved to the right of each item's text.
    ///   Defaults to <c>0</c>.
    /// </param>
    /// <param name="scrollOffset">First visible item index. Defaults to 0.</param>
    public List(
        IReadOnlyList<string> items,
        int selectedIndex = 0,
        Style? style = null,
        Style? selectedItemStyle = null,
        int paddingLeft = 1,
        int paddingRight = 0,
        int scrollOffset = 0)
    {
        Items = items;
        SelectedIndex = selectedIndex < 0 ? -1 : Math.Clamp(selectedIndex, 0, Math.Max(0, items.Count - 1));
        if (style is not null) Style = style.Value;
        if (selectedItemStyle is not null) SelectedItemStyle = selectedItemStyle.Value;
        PaddingLeft = paddingLeft;
        PaddingRight = paddingRight;
        ScrollOffset = Math.Max(0, scrollOffset);
    }

    /// <summary>
    /// Show <paramref name="items"/> with the selection and scroll of
    /// <paramref name="state"/>, as a model holding a <see cref="ListState"/> keeps them.
    /// </summary>
    /// <param name="items">Display strings to show; <paramref name="state"/> should count them.</param>
    /// <param name="state">The selected row and the first visible row.</param>
    /// <param name="style">Optional style for unselected rows.</param>
    /// <param name="selectedItemStyle">Optional style for the highlighted row.</param>
    /// <param name="paddingLeft">Blank columns to the left of each item's text.</param>
    /// <param name="paddingRight">Blank columns reserved to the right of each item's text.</param>
    public List(
        IReadOnlyList<string> items,
        ListState state,
        Style? style = null,
        Style? selectedItemStyle = null,
        int paddingLeft = 1,
        int paddingRight = 0)
        : this(items, state.SelectedIndex, style, selectedItemStyle, paddingLeft, paddingRight, state.ScrollOffset) { }

    /// <inheritdoc/>
    public IFocusable WithFocus(string key, bool hasFocus) =>
        HasFocus == hasFocus && string.Equals(FocusKey, key, StringComparison.Ordinal)
            ? this
            : this with { FocusKey = key, HasFocus = hasFocus };

    // ── Key handling ─────────────────────────────────────────────────────────
    /// <inheritdoc/>
    /// <remarks>
    /// Navigation lives in <see cref="ListState"/>; this only carries it across, so a
    /// model that keeps its own <see cref="ListState"/> and one that stores the widget
    /// behave identically.
    /// <para>
    /// The widget has no viewport to hand over — it learns its region only at render
    /// time — so <see cref="ScrollOffset"/> is left to the model via
    /// <see cref="ComputeScrollOffset"/>, and PageUp/PageDown do nothing here. A model
    /// holding a <see cref="ListState"/> with <c>WithViewport</c> gets both.
    /// </para>
    /// </remarks>
    public (IFocusable Next, ICmd? Cmd) Update(KeyMsg key)
    {
        if (key.Key == ConsoleKey.Enter)
            return SelectedIndex >= 0 && SelectedIndex < ItemCount
                ? (this, Cmd.Msg(new ListItemSelectedMsg(SelectedIndex, ItemText(SelectedIndex))))
                : (this, null);

        var before = new ListState(ItemCount, SelectedIndex, ScrollOffset);
        var after = before.HandleKey(key);
        if (ReferenceEquals(after, before)) return (this, null);

        return (this with
        {
            SelectedIndex = after.SelectedIndex,
            ScrollOffset = after.ScrollOffset,
        }, null);
    }

    // ── Render ───────────────────────────────────────────────────────────────
    /// <inheritdoc/>
    public void Render(IRenderContext ctx)
    {
        var region = ctx.Region;
        if (region.Width <= 0 || region.Height <= 0) return;

        var baseStyle = Style.Inherit(ctx.Theme.BaseStyle);
        var selectedStyle = SelectedItemStyle.IsEmpty
            ? ctx.Theme.ResolveSelectedRow(HasFocus || FocusKey is null, ctx.ColorProfile).Inherit(baseStyle)
            : HasFocus
                ? SelectedItemStyle.Inherit(ctx.Theme.FocusedStyle)
                : SelectedItemStyle.Inherit(ctx.Theme.BaseStyle);

        var fill = TextUtils.Spaces(region.Width);
        var padLeft = Math.Max(0, PaddingLeft);
        var padRight = Math.Max(0, PaddingRight);
        // Width available for item text after subtracting horizontal padding
        var textWidth = Math.Max(0, region.Width - padLeft - padRight);

        // Clamp as ListState does once it knows the viewport. An offset left past the end
        // — the list was filtered down under it — used to draw no rows at all.
        int count = ItemCount;
        int scroll = Math.Clamp(ScrollOffset, 0, Math.Max(0, count - region.Height));
        var maxRows = Math.Min(count - scroll, region.Height);
        for (var i = 0; i < maxRows; i++)
        {
            var itemIdx = scroll + i;
            var rowStyle = itemIdx == SelectedIndex ? selectedStyle : baseStyle;

            // 1. Fill the entire row so the background colour covers edge-to-edge
            ctx.Write(region.Col, region.Row + i, fill, rowStyle);

            // 2. Write the padded text on top (fit to textWidth using visual width)
            if (textWidth > 0 && StyledItems is { } styled)
            {
                var item = styled[itemIdx];
                StyledWriter.WriteLine(ctx, region.Col + padLeft, region.Row + i, item,
                    0, item.PlainText.Length, textWidth, rowStyle, out _);
            }
            else if (textWidth > 0)
            {
                var text = TextUtils.FitToWidth(Items[itemIdx], textWidth);
                ctx.Write(region.Col + padLeft, region.Row + i, text, rowStyle);
            }
        }

        // Fill rows below items with base style so background is uniform
        for (var i = maxRows; i < region.Height; i++)
            ctx.Write(region.Col, region.Row + i, fill, baseStyle);
    }

    // ── Scroll helper ──────────────────────────────────────────────────────────

    /// <summary>
    /// Computes a new <see cref="ScrollOffset"/> that keeps
    /// <paramref name="selectedIndex"/> within the visible viewport.
    /// Call this from your model's Update handler after storing the widget
    /// <see cref="Update"/> returned.
    /// </summary>
    /// <param name="selectedIndex">The newly selected item index.</param>
    /// <param name="viewportHeight">Number of visible rows in the List's region.</param>
    /// <param name="currentScrollOffset">Current <see cref="ScrollOffset"/>.</param>
    /// <remarks>
    /// Kept for a model that stores the widget rather than a <see cref="ListState"/>. It
    /// has no item count to clamp against, so it only slides the offset far enough to
    /// show the selection — <see cref="ListState"/> does that and bounds the offset too.
    /// </remarks>
    public static int ComputeScrollOffset(
        int selectedIndex, int viewportHeight, int currentScrollOffset)
        => ListState.EnsureVisible(selectedIndex, currentScrollOffset, viewportHeight);
}

/// <summary>
/// Was dispatched when the highlighted row in a <see cref="List"/> changed, back when
/// widgets emitted messages through a callback. Nothing raises it now —
/// <see cref="List.Update"/> returns the moved widget directly.
/// </summary>
[Obsolete("Unused since widgets stopped emitting messages. List.Update returns the next widget; store that instead.")]
public sealed record ListSelectionChangedMsg(List Source, int NewIndex) : IMsg;