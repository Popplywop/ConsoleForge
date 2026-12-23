using ConsoleForge.Styling;
using ConsoleForge.Testing;
using ConsoleForge.Widgets;
using static ConsoleForge.Tests.Widgets.HighlightTestKit;

namespace ConsoleForge.Tests.Widgets;

/// <summary>
/// <see cref="TextArea.Marks"/>: ranges in a style the model chooses, drawn under the matches and
/// the selection and over the cursor line, with or without focus.
/// </summary>
public class TextAreaMarkTests
{
    private static readonly IColor Red = Color.FromHex("#FF0000");
    private static readonly CellColor RedCell = CellColor.FromRgb(0xFF, 0, 0);
    private static readonly IColor Debug = Color.FromHex("#3D2E00");
    private static readonly CellColor DebugCell = CellColor.FromRgb(0x3D, 0x2E, 0x00);
    private static readonly Style DebugLine = Style.Default.Background(Debug);

    private static TextArea Doc(params string[] lines) =>
        new(lines) { HasFocus = true, FocusKey = "ed" };

    private static ScreenSnapshot Draw(TextArea area, int width = 16, int height = 4,
        Theme? theme = null, ColorProfile profile = ColorProfile.TrueColor) =>
        HighlightTestKit.Draw(area, width, height, theme, profile);

    [Fact]
    public void Mark_IsTheStylesBackground_KeepingTheSpansForeground()
    {
        var area = Doc("select x") with
        {
            Marks = [new TextMark(0, 2, 5, DebugLine)],
            StyledLines = [StyledText.Of(new StyledSpan("select x", Style.Default.Foreground(Red)))],
        };
        var screen = Draw(area);

        Assert.Equal(Page, Bg(screen, 0, 1));
        for (int c = 2; c < 5; c++)
        {
            Assert.Equal(DebugCell, Bg(screen, 0, c));
            Assert.Equal(RedCell, Fg(screen, 0, c));
        }
        Assert.Equal(Page, Bg(screen, 0, 5));
        Assert.Equal(Page, Bg(screen, 0, 12)); // a finite end does not run past the text
    }

    [Fact]
    public void Mark_SetsWhatItSets_ForegroundAndAttributesIncluded()
    {
        var area = Doc("abc") with { Marks = [new TextMark(0, 0, 3, Style.Default.Foreground(Red).Bold())] };
        var screen = Draw(area);
        Assert.Equal(RedCell, Fg(screen, 0, 1));
        Assert.True(Has(screen, 0, 1, CellAttributes.Bold));
        Assert.Equal(Page, Bg(screen, 0, 1));
    }

    [Fact]
    public void Line_FillsToTheRightEdge_OverSeveralRows_WithoutFocus()
    {
        // A debugger's statement from column 4 of row 0 to column 3 of row 2.
        var area = Doc("    exec a", "  b,", "  c;", "next") with
        {
            HasFocus = false,
            Marks = [new TextMark(0, 4, TextMark.ToEnd, DebugLine), TextMark.Line(1, DebugLine), new TextMark(2, 0, 4, DebugLine)],
        };
        var screen = Draw(area, width: 16, height: 4);

        Assert.Equal(Page, Bg(screen, 0, 3));
        Assert.Equal(DebugCell, Bg(screen, 0, 4));
        Assert.Equal(DebugCell, Bg(screen, 0, 15)); // past the text, to the edge
        Assert.Equal(DebugCell, Bg(screen, 1, 0));
        Assert.Equal(DebugCell, Bg(screen, 1, 15));
        Assert.Equal(DebugCell, Bg(screen, 2, 3));
        Assert.Equal(Page, Bg(screen, 2, 4));
        Assert.Equal(Page, Bg(screen, 3, 0));
    }

    [Fact]
    public void Line_OnAnEmptyLine_FillsTheRow()
    {
        var screen = Draw(Doc("a", "", "b") with { Marks = [TextMark.Line(1, DebugLine)] });
        Assert.Equal(DebugCell, Bg(screen, 1, 0));
        Assert.Equal(DebugCell, Bg(screen, 1, 15));
        Assert.Equal(Page, Bg(screen, 0, 5));
    }

    [Fact]
    public void Precedence_SelectionThenCurrentMatchThenMatchThenMarkThenCursorLine()
    {
        // Columns: 0-1 cursor line only, 2-3 mark, 4-5 match on the mark, 6-7 current match on
        // the mark, 8-9 selection on the mark, 10+ mark to the edge.
        var area = Doc("abcdefghijkl") with
        {
            CursorCol = 10, SelectionAnchor = (0, 8), HighlightCursorLine = true,
            Highlights = [new(0, 4, 6), new(0, 6, 8)], CurrentHighlight = 1,
            Marks = [new TextMark(0, 2, TextMark.ToEnd, DebugLine)],
        };
        var screen = Draw(area);

        Assert.Equal(CursorLine, Bg(screen, 0, 0));
        Assert.Equal(DebugCell, Bg(screen, 0, 2));
        Assert.Equal(Match, Bg(screen, 0, 4));
        Assert.Equal(CurrentMatch, Bg(screen, 0, 6));
        Assert.Equal(Selection, Bg(screen, 0, 8));
        Assert.Equal(DebugCell, Bg(screen, 0, 10));
        Assert.Equal(DebugCell, Bg(screen, 0, 15));
    }

    [Fact]
    public void AMatchInsideAMark_ResumesTheMarkAfterIt()
    {
        var area = Doc("aaaaaaaa") with { Highlights = [new(0, 3, 5)], Marks = [new TextMark(0, 1, 7, DebugLine)] };
        var screen = Draw(area);
        Assert.Equal(Page, Bg(screen, 0, 0));
        Assert.Equal(DebugCell, Bg(screen, 0, 2));
        Assert.Equal(Match, Bg(screen, 0, 3));
        Assert.Equal(DebugCell, Bg(screen, 0, 5));
        Assert.Equal(DebugCell, Bg(screen, 0, 6));
        Assert.Equal(Page, Bg(screen, 0, 7));
    }

    [Fact]
    public void SeveralMarksOnALine_EachInItsOwnStyle()
    {
        var other = Style.Default.Background(Color.FromHex("#003300"));
        var area = Doc("abcdef") with { Marks = [new TextMark(0, 0, 2, DebugLine), new TextMark(0, 3, 5, other)] };
        var screen = Draw(area);
        Assert.Equal(DebugCell, Bg(screen, 0, 1));
        Assert.Equal(Page, Bg(screen, 0, 2));
        Assert.Equal(CellColor.FromRgb(0, 0x33, 0), Bg(screen, 0, 4));
        Assert.Equal(Page, Bg(screen, 0, 5));
    }

    [Fact]
    public void Marks_DrawOnlyOnVisibleRows_AndBadOnesDrawNothing()
    {
        var area = Doc("x", "y", "zz", "w") with
        {
            ScrollRow = 2,
            Marks = [TextMark.Line(0, DebugLine), new TextMark(2, 1, 1, DebugLine), new TextMark(3, 5, 9, DebugLine), TextMark.Line(9, DebugLine)],
        };
        var screen = Draw(area, height: 3);
        for (int r = 0; r < 3; r++)
            for (int c = 0; c < 16; c++)
                Assert.NotEqual(DebugCell, Bg(screen, r, c));
    }

    [Fact]
    public void Line_ScrolledSideways_StillFillsFromTheLeftEdge()
    {
        var area = Doc("0123456789abcdefghij") with { CursorCol = 20, Marks = [TextMark.Line(0, DebugLine)] };
        var screen = Draw(area, width: 8, height: 1);
        for (int c = 0; c < 8; c++) Assert.Equal(DebugCell, Bg(screen, 0, c));
    }

    [Fact]
    public void Mark_OverTheGutter_LeavesTheGutterAlone()
    {
        var area = Doc("abc") with { LineNumbers = true, Marks = [TextMark.Line(0, DebugLine)] };
        var screen = Draw(area);
        Assert.NotEqual(DebugCell, Bg(screen, 0, 0));
        Assert.Equal(DebugCell, Bg(screen, 0, 2));
        Assert.Equal(DebugCell, Bg(screen, 0, 15));
    }

    // ── Thin colour ───────────────────────────────────────────────────────────

    [Theory]
    [InlineData(ColorProfile.Ansi)]
    [InlineData(ColorProfile.NoColor)]
    public void BelowTwoFiftySixColours_ABackgroundOnlyMark_IsReverseVideo(ColorProfile profile)
    {
        var area = Doc("abcd") with { HasFocus = false, Marks = [new TextMark(0, 1, TextMark.ToEnd, DebugLine)] };
        var screen = Draw(area, profile: profile);
        Assert.False(Inverse(screen, 0, 0));
        Assert.True(Inverse(screen, 0, 1));
        Assert.True(Inverse(screen, 0, 15));
    }

    [Fact]
    public void UnderSixteenColours_AMarkWithItsOwnForeground_KeepsItsColours()
    {
        var pair = Style.Default.Background(Color.Yellow).Foreground(Color.Black);
        Assert.Equal(pair, Theme.ResolveMark(pair, ColorProfile.Ansi));
        Assert.True(Theme.ResolveMark(pair, ColorProfile.NoColor).IsReverse);
        Assert.Equal(DebugLine, Theme.ResolveMark(DebugLine, ColorProfile.Ansi256));
        var bold = Style.Default.Bold();
        Assert.Equal(bold, Theme.ResolveMark(bold, ColorProfile.NoColor));
        var bgBold = DebugLine.Bold();
        var resolved = Theme.ResolveMark(bgBold, ColorProfile.Ansi);
        Assert.True(resolved.IsReverse && resolved.IsBold);
        Assert.Null(resolved.Bg);
    }
}
