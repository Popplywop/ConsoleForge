using ConsoleForge.Core;

namespace ConsoleForge.Tests.Core;

/// <summary><see cref="TextAreaState.InsertTab"/> and <see cref="TextAreaState.Backspace"/>: moving by tab stops.</summary>
public class TextAreaStateBackspaceTests
{
    private static TextAreaState At(string line, int col) => new([line], 0, col);

    [Theory]
    [InlineData("x", 0, "    x", 4)]
    [InlineData("  x", 2, "    x", 4)]
    [InlineData("abc", 3, "abc ", 4)]
    [InlineData("abcd", 4, "abcd    ", 8)]
    [InlineData("\u4e16a", 2, "\u4e16a ", 3)] // the wide character is two columns
    public void Tab_FillsToTheNextStop(string line, int col, string after, int afterCol)
    {
        var s = At(line, col).InsertTab(4);
        Assert.Equal([after], s.Lines);
        Assert.Equal(afterCol, s.CursorCol);
    }

    [Fact]
    public void Tab_OverASelection_FillsFromWhereItStarted()
    {
        var s = At("abcdef", 6) with { SelectionAnchor = (0, 1) };
        Assert.Equal(["a   "], s.InsertTab(4).Lines);
    }

    [Theory]
    [InlineData("    x", 4, "x", 0)]
    [InlineData("      x", 6, "    x", 4)]
    [InlineData("   x", 3, "x", 0)]
    [InlineData("a    x", 5, "a   x", 4)]
    [InlineData("a   x", 4, "ax", 1)]
    [InlineData("\u4e16  x", 3, "\u4e16x", 1)]
    [InlineData("    x", 5, "    ", 4)]
    [InlineData("    x", 0, "    x", 0)]
    public void Backspace_GoesBackToThePreviousStop_AndNoFurtherThanTheSpaces(string line, int col, string after, int afterCol)
    {
        var s = At(line, col).Backspace(4);
        Assert.Equal([after], s.Lines);
        Assert.Equal(afterCol, s.CursorCol);
    }

    [Fact]
    public void Backspace_TakesBackEveryTab()
    {
        for (int col = 0; col <= 8; col++)
        {
            var s = At("abcdefgh", col);
            Assert.Equal(s.Lines, s.InsertTab(4).Backspace(4).Lines);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void AWidthBelowOne_IsNoTabAndAPlainBackspace(int width)
    {
        Assert.Equal(["    x"], At("    x", 4).InsertTab(width).Lines);
        Assert.Equal(["   x"], At("    x", 4).Backspace(width).Lines);
    }

    [Fact]
    public void ASelection_IsWhatGoes()
    {
        var s = At("    x", 4) with { SelectionAnchor = (0, 3) };
        Assert.Equal(["   x"], s.Backspace(4).Lines);
    }

    [Fact]
    public void AtTheStartOfALine_JoinsIt() =>
        Assert.Equal(["    x"], new TextAreaState(["    ", "x"], 1, 0).Backspace(4).Lines);

    [Fact]
    public void PressesInARow_AreOneUndoStep()
    {
        var s = At("          x", 10).Backspace(4).Backspace(4).Backspace(4);
        Assert.Equal(["x"], s.Lines);
        Assert.Equal(1, s.UndoDepth);

        var undone = s.Undo();
        Assert.Equal(["          x"], undone.Lines);
        Assert.Equal(10, undone.CursorCol);
    }
}
