using ConsoleForge.Core;
using static ConsoleForge.Tests.Core.VimKit;

namespace ConsoleForge.Tests.Core;

/// <summary>Paging and scrolling: Ctrl+D/U/F/B/E/Y, H M L and zz zt zb, which need <see cref="VimState.WithViewport"/>.</summary>
public class VimStatePagingTests
{
    private static VimState Doc(int row, int top, int height = 10, int lines = 100)
    {
        var text = Enumerable.Range(0, lines).Select(i => $"  l{i}").ToArray();
        return (new VimState(new TextAreaState(text, row, 2)) { ScrollRow = top }).WithViewport(height);
    }

    /// <summary>Where the cursor and the window ended up, for comparing with what Vim does.</summary>
    private static (int Row, int Top) At(VimState s) => (s.Text.CursorRow, s.ScrollRow);

    [Theory]
    [InlineData(0, 0, "<C-d>", 5, 5)]
    [InlineData(0, 0, "<C-d><C-d>", 10, 10)]
    [InlineData(7, 3, "<C-d>", 12, 8)]
    [InlineData(95, 88, "<C-d>", 99, 90)]            // the window stops with the last line at the bottom; the cursor goes on
    [InlineData(99, 90, "<C-d>", 99, 90)]
    [InlineData(10, 10, "<C-u>", 5, 5)]
    [InlineData(3, 0, "<C-u>", 0, 0)]
    [InlineData(0, 0, "<C-u>", 0, 0)]
    [InlineData(0, 0, "<C-f>", 8, 8)]
    [InlineData(0, 0, "<C-f><C-f>", 16, 16)]
    [InlineData(9, 0, "<C-f>", 9, 8)]
    [InlineData(0, 0, "2<C-f>", 16, 16)]
    [InlineData(16, 16, "<C-b>", 16, 8)]
    [InlineData(25, 16, "<C-b>", 17, 8)]
    [InlineData(0, 0, "<C-b>", 0, 0)]
    [InlineData(0, 0, "<C-e>", 1, 1)]
    [InlineData(5, 0, "<C-e>", 5, 1)]
    [InlineData(5, 0, "3<C-e>", 5, 3)]
    [InlineData(14, 5, "<C-y>", 13, 4)]
    [InlineData(7, 5, "<C-y>", 7, 4)]
    [InlineData(0, 0, "<C-y>", 0, 0)]
    public void ScrollingKeys_MoveTheCursorAndTheWindowTogether(int row, int top, string keys, int endRow, int endTop) =>
        Assert.Equal((endRow, endTop), At(Doc(row, top).Run(keys)));

    [Fact]
    public void ACountOnCtrlDAndU_IsTheNumberOfLines()
    {
        Assert.Equal((3, 3), At(Doc(0, 0).Run("3<C-d>")));
        Assert.Equal((17, 17), At(Doc(20, 20).Run("3<C-u>")));
    }

    [Fact]
    public void PageKeys_LandOnTheFirstCharacterOfTheLine()
    {
        var s = Doc(0, 0).Run("<C-d>");
        Assert.Equal(2, s.Text.CursorCol);   // the indent is two spaces, so column 2 is the first character
        Assert.Equal(2, Doc(0, 0).Run("<C-f>").Text.CursorCol);
    }

    [Fact]
    public void CtrlEAndCtrlY_KeepTheColumn()
    {
        var s = Doc(5, 0).Run("$<C-e>");
        Assert.Equal(5, s.Text.CursorRow);
        Assert.Equal(s.Text.CurrentLine.Length - 1, s.Text.CursorCol);
    }

    [Theory]
    [InlineData(25, 20, "H", 20)]
    [InlineData(25, 20, "L", 29)]
    [InlineData(25, 20, "M", 24)]
    [InlineData(25, 20, "3H", 22)]
    [InlineData(25, 20, "3L", 27)]
    [InlineData(25, 20, "99H", 29)]
    [InlineData(25, 20, "99L", 20)]
    public void HML_GoToTheTopMiddleAndBottomOfTheWindow(int row, int top, string keys, int endRow)
    {
        var s = Doc(row, top).Run(keys);
        Assert.Equal((endRow, top), At(s));
        Assert.Equal(2, s.Text.CursorCol);
    }

    [Fact]
    public void HML_OnADocumentShorterThanTheWindow_UseTheLinesThatAreThere()
    {
        var s = Doc(1, 0, height: 20, lines: 5);
        Assert.Equal(4, s.Run("L").Text.CursorRow);
        Assert.Equal(2, s.Run("M").Text.CursorRow);
        Assert.Equal(0, s.Run("L").Run("H").Text.CursorRow);
    }

    [Fact]
    public void AnOperatorCanTakeHML_Linewise()
    {
        var s = Doc(22, 20).Run("dL");
        Assert.Equal(92, s.Text.Lines.Count);
        Assert.Equal("  l20", s.Text.Lines[20]);
        Assert.Equal("  l21", s.Text.Lines[21]);
        Assert.Equal("  l30", s.Text.Lines[22]);
        Assert.Equal(1, s.Text.UndoDepth);
    }

    [Theory]
    [InlineData("zz", 45)]
    [InlineData("zt", 50)]
    [InlineData("zb", 41)]
    public void Z_PutsTheCursorLineInTheMiddleTopOrBottom(string keys, int top)
    {
        var s = Doc(50, 0).Run(keys);
        Assert.Equal((50, top), At(s));
        Assert.Equal(2, s.Text.CursorCol);
        Assert.Equal(0, s.Text.UndoDepth);
    }

    [Fact]
    public void ZAtTheTopOfTheDocument_DoesNotScrollAboveIt()
    {
        Assert.Equal((2, 0), At(Doc(2, 0).Run("zz")));
        Assert.Equal((2, 0), At(Doc(2, 0).Run("zb")));
    }

    [Fact]
    public void ZWithAnythingElse_IsSwallowed()
    {
        var s = Doc(5, 0).Run("zq");
        Assert.Equal("", s.PendingKeys);
        Assert.Equal((5, 0), At(s));
        Assert.Equal("z", Doc(5, 0).Run("z").PendingKeys);
    }

    [Fact]
    public void WithoutAViewport_PagingAndHMLDoNothing()
    {
        var s = Doc(5, 0, height: 0);
        Assert.Equal(5, s.Run("<C-d><C-f><C-u><C-b><C-e><C-y>HLMzzztzb").Text.CursorRow);
        Assert.Equal(0, s.Run("<C-d>").ScrollRow);
    }

    [Fact]
    public void TheWindowFollowsTheCursor()
    {
        var s = Doc(0, 0);
        Assert.Equal(0, s.Run("9j").ScrollRow);
        Assert.Equal(1, s.Run("10j").ScrollRow);
        Assert.Equal(90, s.Run("G").ScrollRow);
        Assert.Equal(0, s.Run("G").Run("gg").ScrollRow);
        Assert.Equal(39, s.Run("50G").Run("10k").ScrollRow);
    }

    [Fact]
    public void WithViewport_PullsTheWindowBackToTheCursor()
    {
        var s = Doc(50, 45, height: 10);
        Assert.Equal(45, s.ScrollRow);
        Assert.Equal(48, s.WithViewport(3).ScrollRow);    // 45..47 would hide line 50: the least scroll that shows it
        Assert.Equal(45, s.WithViewport(30).ScrollRow);
        Assert.Equal(45, s.WithViewport(0).ScrollRow);    // unknown: left alone
    }

    [Fact]
    public void ScrollRow_StaysInsideAShrunkDocument()
    {
        var s = Doc(99, 90).Run("dgg");
        Assert.True(s.ScrollRow <= s.Text.Lines.Count - 1);
        Assert.InRange(s.Text.CursorRow, s.ScrollRow, s.ScrollRow + 9);
    }

    [Fact]
    public void PageUpAndPageDown_ArePagedLikeCtrlBAndCtrlF()
    {
        var down = Doc(0, 0).HandleKey(new KeyMsg(ConsoleKey.PageDown, null)).State;
        Assert.Equal((8, 8), At(down));
        var up = down.HandleKey(new KeyMsg(ConsoleKey.PageUp, null)).State;
        Assert.Equal(0, up.ScrollRow);
    }

    [Fact]
    public void Paging_InVisualMode_ExtendsTheSelection()
    {
        var s = Doc(0, 0).Run("V<C-d>");
        Assert.Equal(VimMode.VisualLine, s.Mode);
        Assert.Equal(6, VimStateModeTests.Highlighted(s).Split('\n').Length);
    }

    [Fact]
    public void Paging_IsNotAnEditAndDoesNotTouchTheRepeat()
    {
        var s = Doc(0, 0).Run("dd<C-d><C-f>zz");
        Assert.Equal("dd", s.LastChange!.Keys);
        Assert.Equal(1, s.Text.UndoDepth);
    }

    [Fact]
    public void AnOperatorWithACtrlKey_IsSwallowed()
    {
        var s = Doc(0, 0).Run("d<C-d>");
        Assert.Equal(100, s.Text.Lines.Count);
        Assert.Equal("", s.PendingKeys);
    }
}
