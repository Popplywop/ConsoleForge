using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Widgets;

namespace ConsoleForge.Tests.Widgets;

/// <summary>Edge text of <see cref="BorderBox"/>: titles, footers, styles, padding, truncation.</summary>
public class BorderBoxTitleTests
{
    private static CellGrid Draw(BorderBox box, int width = 20, int height = 4) =>
        CellGrid.Render(box, width, height);

    // ── Unchanged when the new options are off ────────────────────────────────

    [Fact]
    public void Title_Alone_DrawsAsItAlwaysHas_OneWriteInTheBorderStyle()
    {
        var rec = new WriteRecorder(20, 4);
        new BorderBox("Hi", new TextBlock("x")).Render(rec);

        // Corners, edges and the title in the second cell after the corner: no padding, and
        // nothing on the bottom edge but border.
        var titleWrites = rec.Writes.Where(w => w.Row == 0 && w.Text.Length > 1 && w.Text != "─").ToList();
        var title = Assert.Single(titleWrites, w => w.Text == "Hi");
        Assert.Equal(2, title.Col);
        Assert.Equal(Style.Default, title.Style);
        Assert.DoesNotContain(rec.Writes, w => w.Row == 3 && w.Text.Trim('─', '└', '┘').Length > 0);
    }

    [Fact]
    public void NoEdgeText_WritesNothingBeyondBorderAndBody()
    {
        var rec = new WriteRecorder(20, 4);
        new BorderBox("", new TextBlock("x")).Render(rec);
        Assert.All(rec.Writes.Where(w => w.Row is 0 or 3), w => Assert.Single(w.Text.Distinct()));
    }

    [Fact]
    public void Measure_TitleOnly_IsUnchanged()
    {
        var box = new BorderBox("Hello");
        Assert.Equal(new Size(9, 2), box.Measure(80, 24));
    }

    // ── Left and right titles ─────────────────────────────────────────────────

    [Fact]
    public void LeftAndRightTitles_SitAtOppositeEnds()
    {
        var g = Draw(new BorderBox("Left", new TextBlock("")) { TitleRight = "Right" });
        Assert.Equal("┌─Left───────Right─┐", g.Row(0));
    }

    [Fact]
    public void RightTitle_Alone_IsFlushRight()
    {
        var g = Draw(new BorderBox("") { TitleRight = "50 rows" });
        Assert.Equal("┌" + new string('─', 10) + "50 rows─┐", g.Row(0));
    }

    [Fact]
    public void Footer_LeftAndRight_UseTheBottomEdge()
    {
        var g = Draw(new BorderBox("T") { Footer = "foot", FooterRight = "Ln 3, Col 5" }, 30, 4);
        Assert.Equal("└─foot───────────Ln 3, Col 5─┘", g.Row(3));
        Assert.Equal("┌─T" + new string('─', 26) + "┐", g.Row(0));
    }

    [Fact]
    public void FooterRight_Alone_IsFlushRight()
    {
        var g = Draw(new BorderBox { FooterRight = "end" }, 12, 3);
        Assert.Equal("└──────end─┘", g.Row(2));
    }

    // ── Styles ────────────────────────────────────────────────────────────────

    [Fact]
    public void TitleStyle_ColoursTheTitleNotTheBorder()
    {
        var dim = Color.FromRgb(90, 90, 90);
        var box = new BorderBox("Hi") { Style = Style.Default.Border(Borders.Normal).BorderForeground(dim),
            TitleStyle = Style.Default.Bold() };
        var g = Draw(box, 10, 3);
        var border = Style.Default.Foreground(dim);
        Assert.Equal(border.RenderChar('─'), g.Cell(1, 0));
        // Bold laid over the border's colour: the colour is inherited.
        Assert.Equal(Style.Default.Bold().Inherit(border).RenderChar('H'), g.Cell(2, 0));
        Assert.Contains("1", g.Cell(2, 0)!);
        Assert.Contains("38;2;90;90;90", g.Cell(2, 0)!);
    }

    [Fact]
    public void TitleStyle_AppliesToFooterAndRightTexts()
    {
        var box = new BorderBox("A") { TitleRight = "B", Footer = "C", FooterRight = "D",
            TitleStyle = Style.Default.Italic() };
        var g = Draw(box, 12, 3);
        foreach (var (col, row) in new[] { (2, 0), (9, 0), (2, 2), (9, 2) })
            Assert.Contains("3", g.Cell(col, row)!);
    }

    [Fact]
    public void StyledTitle_SpansKeepTheirOwnStyles_AndWinOverTitle()
    {
        var red = Color.FromRgb(255, 0, 0);
        var box = new BorderBox("plain")
        {
            StyledTitle = StyledText.Of(
                new StyledSpan("ab", Style.Default.Foreground(red)), new StyledSpan("cd")),
        };
        var g = Draw(box, 12, 3);
        Assert.Equal("┌─abcd─────┐", g.Row(0));
        Assert.Contains("38;2;255;0;0", g.Cell(2, 0)!);
        Assert.DoesNotContain("38;2", g.Cell(4, 0)!);
    }

    [Fact]
    public void StyledTitle_Empty_FallsBackToTitle()
    {
        var g = Draw(new BorderBox("plain") { StyledTitle = StyledText.Empty }, 12, 3);
        Assert.Equal("┌─plain────┐", g.Row(0));
    }

    [Fact]
    public void StyledSpans_InheritTitleStyle()
    {
        var box = new BorderBox
        {
            StyledTitleRight = StyledText.Of(new StyledSpan("x")),
            TitleStyle = Style.Default.Underline(),
        };
        var g = Draw(box, 8, 3);
        Assert.Equal("┌────x─┐", g.Row(0));
        Assert.Contains("4", g.Cell(5, 0)!);
    }

    [Fact]
    public void StyledFooter_AndStyledFooterRight_Draw()
    {
        var box = new BorderBox
        {
            StyledFooter = StyledText.Of(new StyledSpan("L", Style.Default.Bold())),
            StyledFooterRight = StyledText.Of(new StyledSpan("R", Style.Default.Bold())),
        };
        var g = Draw(box, 10, 3);
        Assert.Equal("└─L────R─┘", g.Row(2));
    }

    // ── Padding ───────────────────────────────────────────────────────────────

    [Fact]
    public void TitlePadding_BlanksAroundEachPiece_InTheTitleStyle()
    {
        var box = new BorderBox("A") { TitleRight = "B", TitlePadding = 1,
            TitleStyle = Style.Default.Reverse() };
        var g = Draw(box, 12, 3);
        Assert.Equal("┌─ A ── B ─┐", g.Row(0));
        // Padding carries the title style, so a background forms a chip.
        Assert.Contains("7", g.Cell(2, 0)!);
        Assert.Contains("7", g.Cell(4, 0)!);
    }

    [Fact]
    public void TitlePadding_Default_IsZero()
    {
        Assert.Equal(0, new BorderBox().TitlePadding);
        Assert.Equal("┌─A─┐", Draw(new BorderBox("A"), 5, 3).Row(0));
    }

    [Fact]
    public void TitlePadding_NegativeCountsAsZero()
    {
        Assert.Equal("┌─A─┐", Draw(new BorderBox("A") { TitlePadding = -3 }, 5, 3).Row(0));
    }

    [Fact]
    public void TitlePadding_DroppedWithTheTextWhenNothingFits()
    {
        // Width 6 leaves 2 columns: padding of 1 each side leaves none for text.
        Assert.Equal("┌────┐", Draw(new BorderBox("Abc") { TitlePadding = 1 }, 6, 3).Row(0));
    }

    // ── Collisions and truncation ─────────────────────────────────────────────

    [Fact]
    public void Collision_LeftWins_RightIsCutToWhatIsLeft()
    {
        // 14 wide: 10 between the border cells. Left 4, one border cell, right gets 5.
        var g = Draw(new BorderBox("Left") { TitleRight = "Right-side" }, 14, 3);
        Assert.Equal("┌─Left─Right─┐", g.Row(0));
    }

    [Fact]
    public void Collision_RightDroppedWhenNothingRemains()
    {
        // 10 wide: 6 between. Left takes all 6; nothing is left for the right.
        var g = Draw(new BorderBox("Titled") { TitleRight = "R" }, 10, 3);
        Assert.Equal("┌─Titled─┐", g.Row(0));
    }

    [Fact]
    public void Collision_RightDroppedWhenOnlyTheGapRemains()
    {
        var g = Draw(new BorderBox("Titl") { TitleRight = "R" }, 10, 3);
        // 6 between, left 4, gap 1, one cell left for the right title.
        Assert.Equal("┌─Titl─R─┐", g.Row(0));
    }

    [Fact]
    public void LeftTitle_TooLong_IsCut_AsItAlwaysWas()
    {
        Assert.Equal("┌─Hello─┐", Draw(new BorderBox("Hello world") , 9, 3).Row(0));
    }

    [Fact]
    public void RightTitle_TooLong_Alone_IsCutAtTheEdge()
    {
        Assert.Equal("┌─Hello─┐", Draw(new BorderBox { TitleRight = "Hello world" }, 9, 3).Row(0));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void TinyWidths_DrawNoEdgeText_AndDoNotThrow(int width)
    {
        var box = new BorderBox("T") { TitleRight = "R", Footer = "F", FooterRight = "G", TitlePadding = 1 };
        var ex = Record.Exception(() => CellGrid.Render(box, width, 3));
        Assert.Null(ex);
        if (width >= 2)
            Assert.Equal("┌" + new string('─', width - 2) + "┐", CellGrid.Render(box, width, 3).Row(0));
    }

    [Fact]
    public void HeightTwo_HasTopAndFooterOnSeparateRows()
    {
        var g = Draw(new BorderBox("T") { Footer = "F" }, 8, 2);
        Assert.Equal("┌─T────┐", g.Row(0));
        Assert.Equal("└─F────┘", g.Row(1));
    }

    [Fact]
    public void WideCharacters_AreMeasuredInColumns_AndNeverSplit()
    {
        // "日本" is 4 columns; the right title "語語" is 4 more.
        var g = Draw(new BorderBox("日本") { TitleRight = "語語" }, 16, 3);
        Assert.Equal("┌─日本────語語─┐", g.Row(0));
        // 11 wide leaves 7 between: left 4, gap 1, two columns: one whole wide glyph.
        var tight = Draw(new BorderBox("日本") { TitleRight = "語語" }, 11, 3);
        Assert.Equal("┌─日本─語─┐", tight.Row(0));
        // A wide glyph that cannot fit whole is dropped, not split.
        var odd = Draw(new BorderBox { TitleRight = "語語" }, 7, 3);
        Assert.Equal("┌─語──┐", odd.Row(0));
    }

    // ── Measure ───────────────────────────────────────────────────────────────

    [Fact]
    public void Measure_CountsBothTitlesPaddingAndTheGap()
    {
        var box = new BorderBox("abc") { TitleRight = "de", TitlePadding = 1 };
        // 4 border + (3 + 2) + (2 + 2) + 1 gap
        Assert.Equal(14, box.Measure(80, 24).Width);
    }

    [Fact]
    public void Measure_FooterCanDriveTheWidth()
    {
        var box = new BorderBox("a") { Footer = "a long footer" };
        Assert.Equal(13 + 4, box.Measure(80, 24).Width);
    }

    [Fact]
    public void Measure_StyledTitleCountsItsPlainText()
    {
        var box = new BorderBox { StyledTitle = StyledText.Of(new StyledSpan("ab"), new StyledSpan("cd")) };
        Assert.Equal(8, box.Measure(80, 24).Width);
    }

    [Fact]
    public void AutoBox_ShowsBothTitlesWhole()
    {
        var box = new BorderBox("Left", new TextBlock("x")) { TitleRight = "Right",
            Width = SizeConstraint.Auto, Height = SizeConstraint.Auto };
        var g = CellGrid.Render(new Container(Axis.Horizontal, [box]), 40, 6);
        Assert.Equal("┌─Left─Right─┐", g.Row(0)[..14]);
    }
}
