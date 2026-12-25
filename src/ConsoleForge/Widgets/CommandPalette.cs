using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;

namespace ConsoleForge.Widgets;

/// <summary>
/// Draws a <see cref="CommandPaletteState"/>: the query on the first row, then the matching
/// entries as <c>description … key</c> with the highlighted one reversed.
/// </summary>
/// <remarks>
/// <para>
/// A view of the state and nothing more — it holds no query or selection of its own and
/// handles no keys; route those to <see cref="CommandPaletteState.Handle"/>. It is meant for
/// a <see cref="Modal"/> body, sized to the state's visible rows so the dialog does not
/// resize as the query narrows the list:
/// </para>
/// <code>
/// new Modal(title: "Commands", body: new CommandPalette(palette))
/// {
///     DialogWidth = 50,
///     DialogHeight = palette.Selection.ViewportHeight + 3,   // border + query row + rows
/// }
/// </code>
/// <para>
/// The first row carries the terminal cursor, since typing always goes to the query.
/// </para>
/// </remarks>
public sealed record CommandPalette : IWidget, IMeasurable
{
    /// <summary>Horizontal size constraint. Defaults to <see cref="SizeConstraint.Flex(int)"/> weight 1.</summary>
    public SizeConstraint Width { get; init; } = SizeConstraint.Flex(1);

    /// <summary>Vertical size constraint. Defaults to <see cref="SizeConstraint.Flex(int)"/> weight 1.</summary>
    public SizeConstraint Height { get; init; } = SizeConstraint.Flex(1);

    /// <summary>The state to draw.</summary>
    public CommandPaletteState State { get; init; } = CommandPaletteState.From([]);

    /// <summary>Base style. Inherits the theme's <see cref="Theme.BaseStyle"/> when unset.</summary>
    public Style Style { get; init; } = Style.Default;

    /// <summary>
    /// Style of the highlighted row. Left unset (the default), the theme's
    /// <see cref="Theme.SelectedRowStyle"/>: a background, or reverse video under 256 colours.
    /// </summary>
    public Style SelectedStyle { get; init; } = Style.Default;

    /// <summary>Text before the query. Default <c>"&gt; "</c>.</summary>
    public string Prompt { get; init; } = "> ";

    /// <summary>Shown in place of the rows when nothing matches. Default <c>"no matches"</c>.</summary>
    public string EmptyText { get; init; } = "no matches";

    /// <summary>Object-initializer constructor.</summary>
    public CommandPalette() { }

    /// <summary>Positional constructor.</summary>
    /// <param name="state">The state to draw.</param>
    /// <param name="style">Optional base style.</param>
    public CommandPalette(CommandPaletteState state, Style? style = null)
    {
        State = state;
        if (style is not null) Style = style.Value;
    }

    /// <summary>
    /// The widest row, capped at <paramref name="availableWidth"/>, by the query row plus
    /// the visible matches (one row of <see cref="EmptyText"/> when there are none),
    /// capped at <paramref name="availableHeight"/>.
    /// </summary>
    public Size Measure(int availableWidth, int availableHeight)
    {
        int width = TextUtils.VisualWidth(Prompt) + TextUtils.VisualWidth(State.Query.Value) + 1;
        foreach (var e in State.Matches)
            width = Math.Max(width, RowWidth(e));
        if (State.Matches.Count == 0)
            width = Math.Max(width, TextUtils.VisualWidth(EmptyText) + 1);

        int rows = 1 + Math.Max(1, Math.Min(State.Matches.Count, State.Selection.ViewportHeight));
        return new Size(Math.Min(width, Math.Max(availableWidth, 0)), Math.Min(rows, Math.Max(availableHeight, 0)));
    }

    private static int RowWidth(CommandPaletteEntry e) =>
        1 + TextUtils.VisualWidth(e.Description)
          + (e.Key.Length > 0 ? 2 + TextUtils.VisualWidth(e.Key) : 0) + 1;

    /// <summary>Draws the query row, then as many matches as fit below it.</summary>
    public void Render(IRenderContext ctx)
    {
        var region = ctx.Region;
        if (region.Width <= 0 || region.Height <= 0) return;

        var baseStyle = Style.Inherit(ctx.Theme.BaseStyle);
        var selectedStyle = (SelectedStyle.IsEmpty ? ctx.Theme.ResolveSelectedRow(active: true, ctx.ColorProfile) : SelectedStyle).Inherit(baseStyle);
        var dimStyle = ctx.Theme.DisabledStyle.Inherit(baseStyle);
        var fill = TextUtils.Spaces(region.Width);

        // Query row. The text scrolls to keep the cursor in view, as TextInput does.
        string query = State.Query.Value;
        int promptWidth = Math.Min(TextUtils.VisualWidth(Prompt), region.Width);
        int textWidth = Math.Max(0, region.Width - promptWidth);
        int cursorCol = TextUtils.VisualWidth(query.AsSpan(0, Math.Clamp(State.Query.Cursor, 0, query.Length)));
        int scroll = TextInput.HorizontalScroll(cursorCol, textWidth);

        ctx.Write(region.Col, region.Row, fill, baseStyle);
        ctx.Write(region.Col, region.Row, TextUtils.TruncateToWidth(Prompt, region.Width), dimStyle);
        if (textWidth > 0)
        {
            var textRegion = new Region(region.Col + promptWidth, region.Row, textWidth, 1);
            var clip = new SubRenderContext(ctx, textRegion);
            clip.Write(textRegion.Col - scroll, region.Row, query, baseStyle);
            // The query is a TextInputState, so Shift with a movement key selects in it; drawn
            // as TextInput draws it, since typing would replace text nobody can see.
            if (State.Query.HasSelection)
            {
                int start = State.Query.SelectionStart, end = State.Query.SelectionEnd;
                int before = TextUtils.VisualWidth(query.AsSpan(0, start));
                SubRenderContext.Write(clip, textRegion.Col - scroll + before, region.Row, query, start, end, StyledWriter.Lay(ctx.Theme.ResolveSelection(ctx.ColorProfile), baseStyle));
            }
            ctx.SetCursorDescriptor(new(true, textRegion.Col + cursorCol - scroll, region.Row));
        }

        // Rows.
        var (offset, length) = State.Selection.VisibleRange;
        int rows = Math.Min(length, region.Height - 1);
        for (int i = 0; i < rows; i++)
        {
            int index = offset + i;
            var entry = State.Matches[index];
            var style = index == State.Selection.SelectedIndex ? selectedStyle : baseStyle;
            int row = region.Row + 1 + i;

            ctx.Write(region.Col, row, fill, style);

            int keyWidth = entry.Key.Length > 0 ? TextUtils.VisualWidth(entry.Key) : 0;
            // The key keeps its column; a description too long for the rest is cut.
            int keyCol = region.Col + region.Width - keyWidth - 1;
            int descWidth = Math.Max(0, (keyWidth > 0 ? keyCol - 2 : region.Col + region.Width - 1) - (region.Col + 1));
            ctx.Write(region.Col + 1, row, TextUtils.TruncateToWidth(entry.Description, descWidth), style);
            if (keyWidth > 0 && keyCol > region.Col + 1)
                ctx.Write(keyCol, row, entry.Key, index == State.Selection.SelectedIndex ? style : dimStyle);
        }

        if (State.Matches.Count == 0 && region.Height > 1)
            ctx.Write(region.Col + 1, region.Row + 1,
                TextUtils.TruncateToWidth(EmptyText, Math.Max(0, region.Width - 1)), dimStyle);
    }
}
