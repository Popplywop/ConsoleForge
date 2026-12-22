using ConsoleForge.Styling;
using ConsoleForge.Testing;
using ConsoleForge.Widgets;
using static ConsoleForge.Tests.Widgets.HighlightTestKit;

namespace ConsoleForge.Tests.Widgets;

/// <summary>
/// Selection, search matches and the cursor line: backgrounds from the theme that leave each
/// character's own foreground alone, and fall back to reverse video where colour is thin.
/// </summary>
public class TextAreaHighlightTests
{
    private static readonly IColor Red = Color.FromHex("#FF0000");
    private static readonly CellColor RedCell = CellColor.FromRgb(0xFF, 0, 0);

    private static TextArea Doc(params string[] lines) =>
        new(lines) { HasFocus = true, FocusKey = "ed" };

    private static ScreenSnapshot Draw(TextArea area, int width = 16, int height = 4,
        Theme? theme = null, ColorProfile profile = ColorProfile.TrueColor) =>
        HighlightTestKit.Draw(area, width, height, theme, profile);

    // ── Selection ─────────────────────────────────────────────────────────────

    [Fact]
    public void Selection_IsABackgroundThatKeepsTheSpansForeground()
    {
        var area = Doc("select x") with
        {
            CursorCol = 8,
            SelectionAnchor = (0, 0),
            StyledLines = [StyledText.Of(new StyledSpan("select", Style.Default.Foreground(Red)), new StyledSpan(" x"))],
        };
        var screen = Draw(area);

        for (int c = 0; c < 8; c++)
        {
            Assert.Equal(Selection, Bg(screen, 0, c));
            Assert.False(Inverse(screen, 0, c));
        }
        Assert.Equal(RedCell, Fg(screen, 0, 0));
        Assert.Equal(RedCell, Fg(screen, 0, 5));
        Assert.NotEqual(RedCell, Fg(screen, 0, 7)); // the plain tail keeps the theme's text colour
    }

    [Fact]
    public void Selection_BeatsABackgroundTheSpanSetsItself()
    {
        var badge = Style.Default.Background(Color.FromHex("#00FF00"));
        var area = Doc("ab") with
        {
            CursorCol = 2, SelectionAnchor = (0, 0),
            StyledLines = [StyledText.Of(new StyledSpan("ab", badge))],
        };
        Assert.Equal(Selection, Bg(Draw(area), 0, 0));
    }

    [Fact]
    public void Selection_RunsPastTheLineEnd_WithABlank()
    {
        var area = Doc("ab", "cd") with { CursorRow = 1, CursorCol = 1, SelectionAnchor = (0, 1) };
        var screen = Draw(area);
        Assert.Equal(Selection, Bg(screen, 0, 1)); // b
        Assert.Equal(Selection, Bg(screen, 0, 2)); // the selected line break
        Assert.NotEqual(Selection, Bg(screen, 0, 3));
        Assert.Equal(Selection, Bg(screen, 1, 0)); // c
        Assert.NotEqual(Selection, Bg(screen, 1, 1));
    }

    [Fact]
    public void Selection_IsNotDrawnWithoutFocus()
    {
        var area = Doc("ab") with { HasFocus = false, CursorCol = 2, SelectionAnchor = (0, 0) };
        Assert.NotEqual(Selection, Bg(Draw(area), 0, 0));
    }

    [Fact]
    public void SelectionEnd_DrawsPastTheCursor()
    {
        var area = Doc("abcd") with { CursorCol = 1, SelectionAnchor = (0, 1), SelectionEnd = (0, 3) };
        var screen = Draw(area);
        Assert.NotEqual(Selection, Bg(screen, 0, 0));
        Assert.Equal(Selection, Bg(screen, 0, 1));
        Assert.Equal(Selection, Bg(screen, 0, 2));
        Assert.NotEqual(Selection, Bg(screen, 0, 3));
    }

    [Theory]
    [InlineData(ColorProfile.NoColor)]
    [InlineData(ColorProfile.Ansi)]
    public void Selection_FallsBackToReverseVideo_WhereTheThemeColoursCannotBeShown(ColorProfile profile)
    {
        var area = Doc("abcd") with { CursorCol = 3, SelectionAnchor = (0, 1) };
        var screen = Draw(area, profile: profile);
        Assert.False(Inverse(screen, 0, 0));
        Assert.True(Inverse(screen, 0, 1));
        Assert.True(Inverse(screen, 0, 2));
        Assert.False(Inverse(screen, 0, 3));
    }

    [Fact]
    public void Selection_InAThemeThatSetsNone_IsReverseVideoAsBefore()
    {
        var area = Doc("abcd") with { CursorCol = 3, SelectionAnchor = (0, 1) };
        var screen = Draw(area, theme: Theme.Default);
        Assert.True(Inverse(screen, 0, 1));
        Assert.False(Inverse(screen, 0, 0));
    }

    [Fact]
    public void Selection_ComposesWithTheGutterAndSidewaysScroll()
    {
        var area = Doc("0123456789abcdef") with
        {
            LineNumbers = true, CursorCol = 16, SelectionAnchor = (0, 12),
            StyledLines = [StyledText.Of(new StyledSpan("0123456789abcdef", Style.Default.Foreground(Red)))],
        };
        var screen = Draw(area, width: 10);
        // Width 10 less a 2-column gutter: the tail is scrolled in; the last four are selected.
        Assert.NotEqual(Selection, Bg(screen, 0, 0));
        Assert.Equal(Selection, Bg(screen, 0, 5));
        Assert.Equal(Selection, Bg(screen, 0, 8));
        Assert.Equal(RedCell, Fg(screen, 0, 8));
        Assert.NotEqual(Selection, Bg(screen, 0, 1)); // the gutter's blank
    }

    // ── Search matches ────────────────────────────────────────────────────────

    [Fact]
    public void Match_DrawsInTheMatchStyle_WithItsOwnForeground()
    {
        var area = Doc("find me, find") with
        {
            Highlights = [new(0, 0, 4), new(0, 9, 13)],
            StyledLines = [StyledText.Of(new StyledSpan("find me, find", Style.Default.Foreground(Red)))],
        };
        var screen = Draw(area, width: 20);

        foreach (int c in new[] { 0, 3, 9, 12 })
        {
            Assert.Equal(Match, Bg(screen, 0, c));
            // Forced, not kept: red on yellow would be hard to read.
            Assert.Equal(MatchText, Fg(screen, 0, c));
        }
        Assert.NotEqual(Match, Bg(screen, 0, 4));
        Assert.NotEqual(Match, Bg(screen, 0, 8));
        Assert.Equal(RedCell, Fg(screen, 0, 5));
    }

    [Fact]
    public void CurrentHighlight_IsBrighterAndBold()
    {
        var area = Doc("aa aa") with { Highlights = [new(0, 0, 2), new(0, 3, 5)], CurrentHighlight = 1 };
        var screen = Draw(area);
        Assert.Equal(Match, Bg(screen, 0, 0));
        Assert.False(Has(screen, 0, 0, CellAttributes.Bold));
        Assert.Equal(CurrentMatch, Bg(screen, 0, 3));
        Assert.True(Has(screen, 0, 3, CellAttributes.Bold));
    }

    [Fact]
    public void Selection_BeatsTheCurrentMatch_WhichBeatsAMatch_WhichBeatsSyntax()
    {
        // Columns: 0-1 syntax only, 2-3 match, 4-5 current match, 6-7 current match under the selection.
        var area = Doc("abcdefghij") with
        {
            CursorCol = 8, SelectionAnchor = (0, 6),
            Highlights = [new(0, 2, 4), new(0, 4, 8)], CurrentHighlight = 1,
            StyledLines = [StyledText.Of(new StyledSpan("abcdefghij", Style.Default.Foreground(Red)))],
        };
        var screen = Draw(area);

        Assert.Equal(Page, Bg(screen, 0, 0));
        Assert.Equal(RedCell, Fg(screen, 0, 0));
        Assert.Equal(Match, Bg(screen, 0, 2));
        Assert.Equal(CurrentMatch, Bg(screen, 0, 4));
        Assert.Equal(CurrentMatch, Bg(screen, 0, 5));
        Assert.Equal(Selection, Bg(screen, 0, 6));
        Assert.Equal(Selection, Bg(screen, 0, 7));
        Assert.Equal(RedCell, Fg(screen, 0, 6)); // the selection keeps the span's colour
        Assert.Equal(Page, Bg(screen, 0, 8));
    }

    [Fact]
    public void Matches_DrawWithoutFocus_AndOnlyOnVisibleRows()
    {
        var area = Doc("x", "y", "x", "x") with
        {
            HasFocus = false, ScrollRow = 2,
            Highlights = [new(0, 0, 1), new(2, 0, 1), new(3, 0, 1)],
        };
        var screen = Draw(area, height: 2);
        Assert.Equal(Match, Bg(screen, 0, 0)); // row 2
        Assert.Equal(Match, Bg(screen, 1, 0)); // row 3
    }

    [Fact]
    public void Matches_AreClippedToTheLine_AndBadOnesDrawNothing()
    {
        var area = Doc("abc") with
        {
            Highlights = [new(0, 2, 99), new(0, 5, 6), new(1, 0, 3), new(7, 0, 1)],
            CurrentHighlight = 99,
        };
        var screen = Draw(area);
        Assert.Equal(Match, Bg(screen, 0, 2));
        Assert.NotEqual(Match, Bg(screen, 0, 3));
        Assert.NotEqual(Match, Bg(screen, 1, 0));
    }

    [Fact]
    public void AnEmptyMatch_DrawsNothing_AndDoesNotStallTheWalk()
    {
        var area = Doc("abc") with { Highlights = [new(0, 1, 1)] };
        var screen = Draw(area);
        Assert.Equal("abc", string.Concat(Enumerable.Range(0, 3).Select(c => screen[0, c].Grapheme)));
        Assert.NotEqual(Match, Bg(screen, 0, 1));
    }

    [Fact]
    public void Matches_ShiftWithTheGutter()
    {
        var area = Doc("abc") with { LineNumbers = true, Highlights = [new(0, 1, 2)] };
        var screen = Draw(area);
        Assert.Equal(Match, Bg(screen, 0, 3)); // gutter is "1 ": text starts at column 2
        Assert.NotEqual(Match, Bg(screen, 0, 2));
    }

    [Fact]
    public void Matches_InNoColour_AreUnderlined_AndTheCurrentOneReversed()
    {
        var area = Doc("aa aa") with { Highlights = [new(0, 0, 2), new(0, 3, 5)], CurrentHighlight = 1 };
        var screen = Draw(area, profile: ColorProfile.NoColor);
        Assert.True(Underlined(screen, 0, 0));
        Assert.False(Inverse(screen, 0, 0));
        Assert.True(Inverse(screen, 0, 3));
    }

    [Fact]
    public void Matches_KeepTheirColoursOnTheSixteenColourPalette()
    {
        var area = Doc("aa") with { Highlights = [new(0, 0, 2)] };
        var screen = Draw(area, profile: ColorProfile.Ansi);
        Assert.False(Inverse(screen, 0, 0));
        Assert.NotEqual(Page, Bg(screen, 0, 0));
    }

    // ── Cursor line ───────────────────────────────────────────────────────────

    [Fact]
    public void CursorLine_IsOffByDefault()
    {
        var screen = Draw(Doc("abc", "def"));
        Assert.Equal(Page, Bg(screen, 0, 15));
    }

    [Fact]
    public void CursorLine_TintsTheCursorsRowToTheEdge_KeepingTheSpansForeground()
    {
        var area = Doc("abc", "def") with
        {
            HighlightCursorLine = true, CursorRow = 1, CursorCol = 1,
            StyledLines = [StyledText.Of("abc"), StyledText.Of(new StyledSpan("def", Style.Default.Foreground(Red)))],
        };
        var screen = Draw(area);
        Assert.Equal(Page, Bg(screen, 0, 0));
        Assert.Equal(CursorLine, Bg(screen, 1, 0));
        Assert.Equal(CursorLine, Bg(screen, 1, 2));
        Assert.Equal(CursorLine, Bg(screen, 1, 15)); // past the end of the text, to the edge
        Assert.Equal(RedCell, Fg(screen, 1, 0));
        Assert.Equal(Page, Bg(screen, 2, 0));
    }

    [Fact]
    public void CursorLine_NeedsFocus()
    {
        var area = Doc("abc") with { HighlightCursorLine = true, HasFocus = false };
        Assert.Equal(Page, Bg(Draw(area), 0, 5));
    }

    [Fact]
    public void CursorLine_IsUnderTheSelection_AndTheMatches()
    {
        var area = Doc("abcdef") with
        {
            HighlightCursorLine = true, CursorCol = 6, SelectionAnchor = (0, 4),
            Highlights = [new(0, 1, 2)],
        };
        var screen = Draw(area);
        Assert.Equal(CursorLine, Bg(screen, 0, 0));
        Assert.Equal(Match, Bg(screen, 0, 1));
        Assert.Equal(CursorLine, Bg(screen, 0, 2));
        Assert.Equal(Selection, Bg(screen, 0, 5));
        Assert.Equal(CursorLine, Bg(screen, 0, 9));
    }

    [Fact]
    public void CursorLine_TintsTheGutterNumber_AndLosesItsFaintness()
    {
        var area = Doc("abc", "def") with { LineNumbers = true, HighlightCursorLine = true, CursorRow = 1 };
        var screen = Draw(area);
        Assert.Equal(Page, Bg(screen, 0, 0));
        Assert.True(Has(screen, 0, 0, CellAttributes.Faint));
        Assert.Equal(CursorLine, Bg(screen, 1, 0));
        Assert.False(Has(screen, 1, 0, CellAttributes.Faint));
    }

    [Fact]
    public void CursorLine_WithoutRichColour_IsUnderlinedNotReversed()
    {
        var area = Doc("abc") with { HighlightCursorLine = true };
        var screen = Draw(area, profile: ColorProfile.NoColor);
        Assert.True(Underlined(screen, 0, 0));
        Assert.False(Inverse(screen, 0, 0));
    }

    // ── Themes ────────────────────────────────────────────────────────────────

    [Fact]
    public void EveryBuiltInTheme_SetsEveryHighlightStyle()
    {
        foreach (var theme in Theme.BuiltIn.Append(Theme.Adaptive))
        {
            Assert.NotNull(theme.SelectionStyle.Bg);
            Assert.Null(theme.SelectionStyle.Fg); // keeps the text's colour
            Assert.NotNull(theme.SearchMatchStyle.Bg);
            Assert.NotNull(theme.SearchMatchStyle.Fg);
            Assert.NotNull(theme.CurrentSearchMatchStyle.Bg);
            Assert.NotNull(theme.CursorLineStyle.Bg);
            Assert.NotNull(theme.SelectedRowStyle.Bg);
            Assert.NotNull(theme.SelectedRowInactiveStyle.Bg);
            Assert.NotNull(theme.SelectedCellStyle.Bg);
            Assert.NotEqual(theme.SelectedRowStyle.Bg, theme.SelectedCellStyle.Bg);
            Assert.NotEqual(theme.SelectedRowStyle.Bg, theme.SelectedRowInactiveStyle.Bg);
        }
    }
}
