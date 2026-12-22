using ConsoleForge.Layout;
using ConsoleForge.Styling;

namespace ConsoleForge.Tests.Widgets;

/// <summary>
/// A widget rendered into a real <see cref="RenderContext"/>, read back a cell at a time: the
/// text of a row and the pre-rendered style of each cell.
/// </summary>
internal sealed class CellGrid
{
    private readonly RenderContext _ctx;
    public int Width { get; }
    public int Height { get; }

    private CellGrid(RenderContext ctx, int width, int height) =>
        (_ctx, Width, Height) = (ctx, width, height);

    public static CellGrid Render(IWidget widget, int width, int height,
        Action<RenderContext>? before = null)
    {
        var layout = LayoutEngine.Resolve(widget, width, height);
        var ctx = new RenderContext(new Region(0, 0, width, height), Theme.Default,
            ColorProfile.TrueColor, layout);
        before?.Invoke(ctx);
        widget.Render(ctx);
        return new CellGrid(ctx, width, height);
    }

    /// <summary>The raw pre-rendered cell, null where nothing was drawn.</summary>
    public string? Cell(int col, int row) => _ctx.CellAt(col, row);

    /// <summary>The glyph in a cell: its text with the escape codes removed; a blank when empty.</summary>
    public string Glyph(int col, int row)
    {
        var cell = Cell(col, row);
        if (cell is null) return " ";
        if (ReferenceEquals(cell, RenderContext.WideCharSpacer)) return "";
        return TestHelpers.StripAnsi(cell);
    }

    public string Row(int row)
    {
        var sb = new System.Text.StringBuilder();
        for (int c = 0; c < Width; c++) sb.Append(Glyph(c, row));
        return sb.ToString();
    }
}
