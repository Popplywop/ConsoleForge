using ConsoleForge.Core;

namespace ConsoleForge.Tests.Core;

public class TextAreaStateReplaceLinesTests
{
    private static TextAreaState Doc(params string[] lines) => new(lines, 1, 1);

    [Fact]
    public void ReplacesTheRange_AndPutsTheCursorAtItsStart()
    {
        var t = Doc("a", "b", "c", "d").ReplaceLines(1, 2, ["x", "y", "z"]);
        Assert.Equal("a\nx\ny\nz\nd", t.Text());
        Assert.Equal((1, 0), (t.CursorRow, t.CursorCol));
    }

    [Fact]
    public void AnEmptyReplacement_RemovesTheLines()
    {
        Assert.Equal("a\nd", Doc("a", "b", "c", "d").ReplaceLines(1, 2, []).Text());
        Assert.Equal("", Doc("a", "b").ReplaceLines(0, 1, []).Text());
        Assert.Single(Doc("a", "b").ReplaceLines(0, 1, []).Lines);
    }

    [Fact]
    public void ARangeOutsideTheDocument_ChangesNothing()
    {
        var t = Doc("a", "b");
        Assert.Same(t, t.ReplaceLines(-1, 0, ["x"]));
        Assert.Same(t, t.ReplaceLines(1, 2, ["x"]));
        Assert.Same(t, t.ReplaceLines(1, 0, ["x"]));
    }

    [Fact]
    public void ReplacingWithTheSameLines_IsNotAnEdit()
    {
        var t = Doc("a", "b", "c");
        var same = t.ReplaceLines(0, 2, ["a", "b", "c"]);
        Assert.Equal(0, same.UndoDepth);
    }

    [Fact]
    public void RespectsMaxLines()
    {
        var t = new TextAreaState(["a", "b"], 0, 0, maxLines: 3);
        Assert.Same(t, t.ReplaceLines(0, 0, ["1", "2", "3"]));
        Assert.Equal("1\n2\nb", t.ReplaceLines(0, 0, ["1", "2"]).Text());
    }

    [Fact]
    public void IsOneUndoStep_AndUndoRestoresTextAndCursor()
    {
        var t = Doc("a", "b", "c", "d");
        var edited = t.ReplaceLines(1, 3, ["x"]);
        Assert.Equal(1, edited.UndoDepth);
        var back = edited.Undo();
        Assert.Equal("a\nb\nc\nd", back.Text());
        Assert.Equal((1, 1), (back.CursorRow, back.CursorCol));
        Assert.Equal("a\nx", back.Redo().Text());
    }
}
