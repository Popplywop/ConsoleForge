using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Testing;
using ConsoleForge.Widgets;

namespace ConsoleForge.Tests.Widgets;

/// <summary><see cref="Table.StyledRows"/>: cells drawn span by span, under the cell's style.</summary>
public class TableStyledTests
{
    private static readonly Style Bold = Style.Default.Bold(true);

    private static readonly Table Styled = new()
    {
        Columns = [new TableColumn("Name", 8), new TableColumn("State", 8, Style.Default.Italic())],
        StyledRows =
        [
            [StyledText.Of("api"), StyledText.Of(new StyledSpan("down", Bold))],
            [StyledText.Of("web")], // missing cell: empty, as in Rows
        ],
        SelectedIndex = 0,
    };

    private static ScreenSnapshot Draw(IWidget widget, int width = 16, int height = 3)
    {
        var terminal = new VirtualTerminal(width, height);
        var renderer = new Renderer();
        renderer.Render(widget, width, height, Theme.Dark, ColorProfile.TrueColor);
        renderer.Flush(terminal);
        return terminal.Snapshot();
    }

    private static string Text(ScreenSnapshot screen, int row) =>
        string.Concat(Enumerable.Range(0, 16).Select(c => screen[row, c].Grapheme ?? " "));

    [Fact]
    public void Styled_cells_draw_where_plain_ones_do()
    {
        var plain = Draw(new Table
        {
            Columns = Styled.Columns, Rows = [["api", "down"], ["web"]], SelectedIndex = 0,
        });
        var styled = Draw(Styled);

        for (int r = 0; r < 3; r++) Assert.Equal(Text(plain, r), Text(styled, r));
    }

    [Fact]
    public void A_span_inherits_the_column_and_the_selected_row()
    {
        var screen = Draw(Styled);
        var cell = screen[1, 9].Style.Attributes; // "d" of "down", row 0 under the header

        Assert.Equal("d", screen[1, 9].Grapheme);
        Assert.True(cell.HasFlag(CellAttributes.Bold));
        Assert.True(cell.HasFlag(CellAttributes.Italic));
        Assert.False(cell.HasFlag(CellAttributes.Inverse));
        Assert.Equal(CellColor.FromRgb(0x2E, 0x3B, 0x52), screen[1, 9].Style.Background);
    }

    [Fact]
    public void A_cell_is_cut_at_its_text_width()
    {
        var table = Styled with { StyledRows = [[StyledText.Of("abc", new StyledSpan("defghij", Bold))]] };
        var screen = Draw(table);
        Assert.Equal(" abcdef ", Text(screen, 1)[..8]);
    }
}
