using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Widgets;
using static ConsoleForge.Tests.Core.VimKit;

namespace ConsoleForge.Tests.Widgets;

/// <summary>
/// What a <see cref="TextArea"/> drawn from <see cref="VimState.DisplayText"/> and <see cref="VimState.HighlightEnd"/>
/// puts on the screen in Visual mode: the terminal cursor on Vim's own cursor, and the highlight over exactly the
/// characters from the anchor to the cursor, both included.
/// </summary>
public class VimDisplayRenderTests
{
    private const int W = 12, H = 4;

    private static TextArea Area(VimState vim) =>
        new TextArea(vim.DisplayText, vim.ScrollRow) { HasFocus = true, SelectionEnd = vim.HighlightEnd };

    /// <summary>The columns of one row drawn reversed.</summary>
    private static string Highlighted(TextArea area, int row)
    {
        var ctx = new WriteRecorder(W, H);
        area.Render(ctx);
        var cells = new char[W];
        Array.Fill(cells, '.');
        foreach (var (col, r, text, style) in ctx.Writes)
        {
            if (r != row) continue;
            for (int i = 0; i < text.Length && col + i < W; i++)
                cells[col + i] = style == Theme.Default.BaseStyle.Reverse() ? '#' : '.';
        }
        return new string(cells);
    }

    private static (int Row, int Col) Cursor(TextArea area)
    {
        var c = ViewDescriptor.From(area, width: W, height: H).Cursor;
        return (c.Row, c.Col);
    }

    [Theory]
    // v, forward: from the anchor to the cursor, the cursor's character included
    [InlineData("a|bcdef", "vll", 3, ".###........")]
    [InlineData("a|bcdef", "v", 1, ".#..........")]
    // v, backward: the same range, the cursor at its start
    [InlineData("abc|def", "vhh", 1, ".###........")]
    [InlineData("abc|def", "v", 3, "...#........")]
    // at the end of the line, and on the first character
    [InlineData("|abcdef", "v$", 5, "######......")]
    [InlineData("|abcdef", "vl", 1, "##..........")]
    public void CharacterwiseVisual_HighlightsAnchorToCursorInclusive_AndTheCursorStaysPut(string doc, string keys, int cursorCol, string expected)
    {
        var vim = From(doc).Run(keys);
        var area = Area(vim);

        Assert.Equal((0, cursorCol), Cursor(area));
        Assert.Equal((vim.Text.CursorRow, vim.Text.CursorCol), Cursor(area));
        Assert.Equal(expected, Highlighted(area, 0));
    }

    [Fact]
    public void CharacterwiseVisual_AcrossLines_HighlightsTheTailTheMiddleAndTheHeadInclusive()
    {
        var vim = From("ab|cd\nefgh\nijkl").Run("vjjl");   // from (0,2) to (2,3)
        var area = Area(vim);

        Assert.Equal((2, 3), Cursor(area));
        Assert.Equal("..###.......", Highlighted(area, 0));   // cd and the line break
        Assert.Equal("#####.......", Highlighted(area, 1));   // efgh and the line break
        Assert.Equal("####........", Highlighted(area, 2));   // ijkl, the cursor's l included
    }

    [Fact]
    public void CharacterwiseVisual_Backwards_AcrossLines_IsTheSameRangeWithTheCursorAtItsStart()
    {
        var vim = From("abcd\nefgh\nij|kl").Run("vkk");     // from (2,2) back to (0,2)
        var area = Area(vim);

        Assert.Equal((0, 2), Cursor(area));
        Assert.Equal("..###.......", Highlighted(area, 0));
        Assert.Equal("#####.......", Highlighted(area, 1));
        Assert.Equal("###.........", Highlighted(area, 2));   // ijk: the anchor's k included
    }

    [Theory]
    [InlineData("ab|cd\nefgh\nijkl", "Vj", 1, 2)]
    [InlineData("ab|cd\nefgh\nijkl", "V", 0, 2)]
    [InlineData("abcd\nef|gh\nijkl", "Vk", 0, 2)]
    [InlineData("abcd\nefgh\nij|kl", "Vkk", 0, 2)]
    public void LinewiseVisual_HighlightsWholeLines_AndTheCursorStaysOnTheRealColumn(string doc, string keys, int cursorRow, int cursorCol)
    {
        var vim = From(doc).Run(keys);
        var area = Area(vim);
        int top = Math.Min(vim.VisualAnchor!.Value.Row, vim.Text.CursorRow), bottom = Math.Max(vim.VisualAnchor!.Value.Row, vim.Text.CursorRow);

        Assert.Equal((cursorRow, cursorCol), Cursor(area));
        Assert.Equal((vim.Text.CursorRow, vim.Text.CursorCol), Cursor(area));
        for (int row = 0; row < 3; row++)
        {
            // Four characters, and the line break after every line but the last selected.
            string expected = row < top || row > bottom ? "............" : row < bottom ? "#####......." : "####........";
            Assert.Equal(expected, Highlighted(area, row));
        }
    }

    [Fact]
    public void OutsideVisualMode_NothingIsHighlighted_AndTheCursorIsTheRealOne()
    {
        var vim = From("a|bcdef");
        var area = Area(vim);
        Assert.Null(area.SelectionEnd);
        Assert.Null(area.SelectionAnchor);
        Assert.Equal((0, 1), Cursor(area));
        Assert.Equal("............", Highlighted(area, 0));
    }

    [Fact]
    public void DisplayText_KeepsTheRealCursor_InEveryMode()
    {
        foreach (var keys in new[] { "vll", "vhh", "V", "Vj", "v$", "vj" })
        {
            var vim = From("ab|cd\nefgh").Run(keys);
            Assert.Equal((vim.Text.CursorRow, vim.Text.CursorCol), (vim.DisplayText.CursorRow, vim.DisplayText.CursorCol));
        }
    }

    [Fact]
    public void TheSelectionEnd_DefaultsToTheCursor_SoOtherAreasDrawAsBefore()
    {
        var plain = new TextArea(new TextAreaState(["abcdef"], 0, 4, selectionAnchor: (0, 1))) { HasFocus = true };
        var explicitEnd = plain with { SelectionEnd = (0, 4) };
        Assert.Equal(Highlighted(plain, 0), Highlighted(explicitEnd, 0));
        Assert.Equal(".###........", Highlighted(plain, 0));
    }

    [Fact]
    public void ASelectionEnd_PastTheCursor_DrawsPastItWithoutMovingTheCursor()
    {
        var area = new TextArea(["abcdef"], 0, 1) { HasFocus = true, SelectionAnchor = (0, 0), SelectionEnd = (0, 4) };
        Assert.Equal("####........", Highlighted(area, 0));
        Assert.Equal((0, 1), Cursor(area));
    }
}
