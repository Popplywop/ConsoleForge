using ConsoleForge.Core;
using ConsoleForge.Styling;
using ConsoleForge.Testing;
using ConsoleForge.Widgets;
using static ConsoleForge.Tests.Widgets.HighlightTestKit;
using List = ConsoleForge.Widgets.List;

namespace ConsoleForge.Tests.Widgets;

/// <summary>
/// The selected row of a List, Table, Tree and CommandPalette, and a TextInput's selection: a theme
/// background that keeps each span's foreground, dimmer when the widget is not focused, and
/// reverse video under 256 colours or when the app set a style itself.
/// </summary>
public class RowHighlightTests
{
    private static readonly IColor Red = Color.FromHex("#FF0000");
    private static readonly CellColor RedCell = CellColor.FromRgb(0xFF, 0, 0);

    // ── List ──────────────────────────────────────────────────────────────────

    private static List Items(bool focused = true) => new()
    {
        StyledItems = [StyledText.Of(new StyledSpan("red", Style.Default.Foreground(Red))), StyledText.Of("two")],
        SelectedIndex = 0, FocusKey = "l", HasFocus = focused,
    };

    [Fact]
    public void List_SelectedRow_IsABackground_KeepingTheSpanColour()
    {
        var screen = Draw(Items(), 8, 2);
        Assert.Equal(Row, Bg(screen, 0, 1));
        Assert.Equal(Row, Bg(screen, 0, 7)); // edge to edge
        Assert.False(Inverse(screen, 0, 1));
        Assert.Equal(RedCell, Fg(screen, 0, 1));
        Assert.Equal(Page, Bg(screen, 1, 1));
    }

    [Fact]
    public void List_WithNoRow_DrawsNoHighlight_FocusedOrNot()
    {
        foreach (var focused in new[] { true, false })
        {
            var screen = Draw(Items(focused) with { SelectedIndex = -1 }, 8, 2);
            Assert.Equal(Page, Bg(screen, 0, 1));
            Assert.Equal(Page, Bg(screen, 1, 1));
            Assert.False(Inverse(screen, 0, 1));
        }
        Assert.False(Inverse(Draw(Items() with { SelectedIndex = -1 }, 8, 2, profile: ColorProfile.Ansi), 0, 1));
    }

    [Fact]
    public void Table_WithNoRow_DrawsNoHighlight()
    {
        var table = new Table([new TableColumn("A")], [["x"], ["y"]], selectedIndex: -1) { FocusKey = "t", HasFocus = true };
        var screen = Draw(table, 6, 4);
        for (int r = 0; r < 4; r++) Assert.NotEqual(Row, Bg(screen, r, 1));
    }

    [Fact]
    public void List_WithoutFocus_DrawsTheDimmerRow()
    {
        Assert.Equal(RowInactive, Bg(Draw(Items(focused: false), 8, 2), 0, 1));
    }

    [Fact]
    public void List_AnExplicitSelectedStyle_IsUsedAsGiven()
    {
        var screen = Draw(Items() with { SelectedItemStyle = Style.Default.Reverse() }, 8, 2);
        Assert.True(Inverse(screen, 0, 1));
        Assert.NotEqual(Row, Bg(screen, 0, 1));
    }

    [Fact]
    public void List_UnderTwoFiftySixColours_IsReverseVideo()
    {
        var screen = Draw(Items(), 8, 2, profile: ColorProfile.Ansi);
        Assert.True(Inverse(screen, 0, 1));
        Assert.False(Inverse(screen, 1, 1));
    }

    // ── Tree ──────────────────────────────────────────────────────────────────

    private static Tree Nodes(bool focused = true) => new(
        [new TreeNode("a", "a")
        {
            Children = [new TreeNode("b", "b")
            {
                StyledLabel = StyledText.Of(new StyledSpan("lab", Style.Default.Foreground(Red))),
                Detail = "det",
            }],
        }],
        new TreeState(["a"], "b")) { FocusKey = "t", HasFocus = focused };

    [Fact]
    public void Tree_SelectedRow_KeepsLabelColour_AndFaintGuidesAndDetail()
    {
        var screen = Draw(Nodes(), 20, 3);
        Assert.Equal(Row, Bg(screen, 1, 0));
        Assert.Equal(Row, Bg(screen, 1, 19));
        Assert.False(Inverse(screen, 1, 3));
        Assert.Equal(RedCell, Fg(screen, 1, 6));                 // "lab"
        Assert.True(Has(screen, 1, 2, CellAttributes.Faint));    // the guide
        Assert.True(Has(screen, 1, 16, CellAttributes.Faint));   // the detail
    }

    [Fact]
    public void Tree_WithoutFocus_IsDimmer_AndUnderTwoFiftySixColoursReversed()
    {
        Assert.Equal(RowInactive, Bg(Draw(Nodes(focused: false), 20, 3), 1, 0));
        Assert.True(Inverse(Draw(Nodes(), 20, 3, profile: ColorProfile.NoColor), 1, 0));
    }

    [Fact]
    public void Tree_AnExplicitSelectedStyle_IsTheWholeLookOfTheRowAsItAlwaysWas()
    {
        var screen = Draw(Nodes() with { SelectedItemStyle = Style.Default.Reverse() }, 20, 3);
        Assert.True(Inverse(screen, 1, 0));
        Assert.NotEqual(Row, Bg(screen, 1, 0));
        Assert.False(Has(screen, 1, 2, CellAttributes.Faint)); // the guide is drawn in the row's style
    }

    // ── Table ─────────────────────────────────────────────────────────────────

    private static Table Grid(bool focused = true, int column = 1) => new()
    {
        Columns = [new TableColumn("a", 6), new TableColumn("b", 6)],
        StyledRows = [[StyledText.Of(new StyledSpan("r0", Style.Default.Foreground(Red))), StyledText.Of("x0")],
                      [StyledText.Of("r1"), StyledText.Of("x1")]],
        SelectedIndex = 0, SelectedColumn = column, FocusKey = "g", HasFocus = focused,
    };

    [Fact]
    public void Table_RowIsDim_TheCellABrighterStep_AndSpanColoursSurvive()
    {
        var screen = Draw(Grid(), 12, 3);
        Assert.Equal(Row, Bg(screen, 1, 1));       // the row, in column a
        Assert.Equal(RedCell, Fg(screen, 1, 1));
        Assert.Equal(Cell, Bg(screen, 1, 7));      // the cursor cell, column b
        Assert.True(Has(screen, 1, 7, CellAttributes.Bold));
        Assert.Equal(Page, Bg(screen, 2, 1));
    }

    [Fact]
    public void Table_WithoutACellCursor_IsOnlyTheRow()
    {
        var screen = Draw(Grid(column: -1), 12, 3);
        Assert.Equal(Row, Bg(screen, 1, 7));
    }

    [Fact]
    public void Table_WithoutFocus_DrawsADimRow_AndACellBetweenTheTwo()
    {
        var screen = Draw(Grid(focused: false), 12, 3);
        Assert.Equal(RowInactive, Bg(screen, 1, 1));
        Assert.Equal(Row, Bg(screen, 1, 7)); // the cell takes the active row's colour
    }

    [Fact]
    public void Table_UnderTwoFiftySixColours_IsAReversedRowWithAnUnreversedBoldCell()
    {
        var screen = Draw(Grid(), 12, 3, profile: ColorProfile.NoColor);
        Assert.True(Inverse(screen, 1, 1));
        Assert.False(Inverse(screen, 1, 7));
        Assert.True(Has(screen, 1, 7, CellAttributes.Bold));
    }

    [Fact]
    public void Table_AnExplicitRowStyle_KeepsTheOldReversedOffBoldCell()
    {
        var screen = Draw(Grid() with { SelectedRowStyle = Style.Default.Reverse() }, 12, 3);
        Assert.True(Inverse(screen, 1, 1));
        Assert.False(Inverse(screen, 1, 7));
        Assert.True(Has(screen, 1, 7, CellAttributes.Bold));
    }

    [Fact]
    public void Table_AnExplicitCellStyle_IsUsedOverTheRow()
    {
        var screen = Draw(Grid() with { SelectedCellStyle = Style.Default.Background(Color.FromHex("#00FF00")) }, 12, 3);
        Assert.Equal(CellColor.FromRgb(0, 0xFF, 0), Bg(screen, 1, 7));
        Assert.Equal(Row, Bg(screen, 1, 1));
    }

    // ── CommandPalette ────────────────────────────────────────────────────────

    private static CommandPalette Palette(string query = "") => new(
        CommandPaletteState.From(
            [new CommandPaletteEntry("a", "alpha", Cmd.Quit()), new CommandPaletteEntry("b", "beta", Cmd.Quit())])
            .WithQuery(query));

    [Fact]
    public void CommandPalette_SelectedRow_IsABackground()
    {
        var screen = Draw(Palette(), 20, 3);
        Assert.Equal(Row, Bg(screen, 1, 1));
        Assert.Equal(Row, Bg(screen, 1, 19));
        Assert.False(Inverse(screen, 1, 1));
        Assert.Equal(Page, Bg(screen, 2, 1));
    }

    [Fact]
    public void CommandPalette_AnExplicitSelectedStyle_IsUsedAsGiven()
    {
        var screen = Draw(Palette() with { SelectedStyle = Style.Default.Reverse() }, 20, 3);
        Assert.True(Inverse(screen, 1, 1));
    }

    [Fact]
    public void CommandPalette_QuerySelection_IsABackground()
    {
        var state = CommandPaletteState.From([new CommandPaletteEntry("a", "alpha", Cmd.Quit())]);
        // Typed "abc", then Shift+Left twice: "bc" is selected.
        state = state.WithQuery("abc");
        for (int i = 0; i < 2; i++) state = state.Handle(new KeyMsg(ConsoleKey.LeftArrow, null, Shift: true)).Next!; // Next is non-null for a key the query handles
        var palette = new CommandPalette(state);
        var screen = Draw(palette, 20, 2);
        Assert.NotEqual(Selection, Bg(screen, 0, 2)); // "a"
        Assert.Equal(Selection, Bg(screen, 0, 3));
        Assert.Equal(Selection, Bg(screen, 0, 4));
        Assert.False(Inverse(screen, 0, 3));
    }

    // ── TextInput ─────────────────────────────────────────────────────────────

    [Fact]
    public void TextInput_Selection_IsABackground_AndReverseVideoUnderTwoFiftySixColours()
    {
        var input = new TextInput { Value = "abcd", CursorPosition = 3, SelectionAnchor = 1, HasFocus = true, FocusKey = "i" };
        var screen = Draw(input, 10, 1);
        Assert.NotEqual(Selection, Bg(screen, 0, 0));
        Assert.Equal(Selection, Bg(screen, 0, 1));
        Assert.Equal(Selection, Bg(screen, 0, 2));
        Assert.NotEqual(Selection, Bg(screen, 0, 3));
        Assert.False(Inverse(screen, 0, 1));

        var plain = Draw(input, 10, 1, profile: ColorProfile.NoColor);
        Assert.True(Inverse(plain, 0, 1));
        Assert.False(Inverse(plain, 0, 0));
    }

    // ── Theme ─────────────────────────────────────────────────────────────────

    [Fact]
    public void AThemeThatSetsNone_KeepsTheReverseVideoRows()
    {
        var screen = Draw(Items(), 8, 2, theme: Theme.Default);
        Assert.True(Inverse(screen, 0, 1));
    }
}
