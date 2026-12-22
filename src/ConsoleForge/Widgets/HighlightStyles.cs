using ConsoleForge.Layout;
using ConsoleForge.Styling;

namespace ConsoleForge.Widgets;

/// <summary>
/// Picks the highlight styles a widget draws with: the theme's, or reverse video where the
/// terminal could not show the theme's. The one place that rule lives, so every widget falls
/// back at the same colour profile.
/// </summary>
internal static class HighlightStyles
{
    // A subtle background (a muted grey-blue) quantised to the 16 ANSI colours comes out as
    // black, the colour of the page, or as a bright grey that hides the text. From 256
    // colours up the cube holds a close neighbour, so the theme's styles are used there.
    private static bool HasSubtleColors(IRenderContext ctx) => ctx.ColorProfile >= ColorProfile.Ansi256;

    private static Style Reverse => Style.Default.Reverse();

    public static Style Selection(IRenderContext ctx) =>
        HasSubtleColors(ctx) ? ctx.Theme.SelectionStyle : Reverse;

    /// <summary>The selected row; <paramref name="active"/> is false for a widget without the focus.</summary>
    public static Style Row(IRenderContext ctx, bool active) =>
        !HasSubtleColors(ctx) ? Reverse
        : active ? ctx.Theme.SelectedRowStyle
        : ctx.Theme.SelectedRowInactiveStyle;

    /// <summary>The current cell of a table, on a row drawn by <see cref="Row"/>.</summary>
    public static Style Cell(IRenderContext ctx, bool active)
    {
        if (!HasSubtleColors(ctx)) return Style.Default.Reverse(false).Bold();
        var cell = ctx.Theme.SelectedCellStyle;
        // An inactive table's row is dim, so its cell takes the row's full-strength colour:
        // still a step above the row it sits on, but quieter than a focused table's cell.
        return !active && ctx.Theme.SelectedRowStyle.Bg is { } bg ? cell.Background(bg) : cell;
    }

    public static Style CursorLine(IRenderContext ctx) =>
        HasSubtleColors(ctx) ? ctx.Theme.CursorLineStyle : Style.Default.Underline();

    // Matches lose their colours only with none: the 16 ANSI colours hold a yellow and a
    // dark foreground that read well.
    public static Style Match(IRenderContext ctx, bool current) =>
        ctx.ColorProfile == ColorProfile.NoColor
            ? (current ? Reverse.Bold() : Style.Default.Underline())
            : (current ? ctx.Theme.CurrentSearchMatchStyle : ctx.Theme.SearchMatchStyle);
}
