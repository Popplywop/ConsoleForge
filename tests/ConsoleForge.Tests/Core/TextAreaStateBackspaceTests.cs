using ConsoleForge.Core;

namespace ConsoleForge.Tests.Core;

/// <summary><see cref="TextAreaState.Backspace"/>: taking back what a Tab key that types spaces put in.</summary>
public class TextAreaStateBackspaceTests
{
    private static TextAreaState At(string line, int col) => new([line], 0, col);

    [Theory]
    [InlineData("    x", 4, "x", 0)]
    [InlineData("a    x", 5, "ax", 1)]
    [InlineData("      x", 6, "  x", 2)]
    [InlineData("   x", 3, "  x", 2)]
    [InlineData("    x", 5, "    ", 4)]
    [InlineData("    x", 0, "    x", 0)]
    public void DeletesAWholeUnit_OnlyWhenOneIsRightBeforeTheCursor(string line, int col, string after, int afterCol)
    {
        var s = At(line, col).Backspace("    ");
        Assert.Equal([after], s.Lines);
        Assert.Equal(afterCol, s.CursorCol);
    }

    [Theory]
    [InlineData("")]
    [InlineData("ab")]
    public void AUnitThatIsNotWhiteSpace_IsThePlainKey(string unit) =>
        Assert.Equal(["a"], At("ab", 2).Backspace(unit).Lines);

    [Fact]
    public void ASelection_IsWhatGoes()
    {
        var s = At("    x", 4) with { SelectionAnchor = (0, 3) };
        Assert.Equal(["   x"], s.Backspace("    ").Lines);
    }

    [Fact]
    public void AtTheStartOfALine_JoinsIt()
    {
        var s = new TextAreaState(["    ", "x"], 1, 0).Backspace("    ");
        Assert.Equal(["    x"], s.Lines);
    }

    [Fact]
    public void PressesInARow_AreOneUndoStep()
    {
        var s = At("          x", 10).Backspace("    ").Backspace("    ").Backspace("    ");
        Assert.Equal([" x"], s.Lines);
        Assert.Equal(1, s.UndoDepth);

        var undone = s.Undo();
        Assert.Equal(["          x"], undone.Lines);
        Assert.Equal(10, undone.CursorCol);
    }
}
