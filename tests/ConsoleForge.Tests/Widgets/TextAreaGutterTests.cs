using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Testing;
using ConsoleForge.Widgets;

namespace ConsoleForge.Tests.Widgets;

/// <summary><see cref="TextArea.LineNumbers"/> and <see cref="TextArea.GutterMarkers"/>: the gutter and what shifts for it.</summary>
public class TextAreaGutterTests
{
    private static (ScreenSnapshot Screen, CursorDescriptor Cursor) Draw(TextArea area, int width = 14, int height = 4)
    {
        var terminal = new VirtualTerminal(width, height);
        var renderer = new Renderer();
        var view = renderer.Render(area, width, height, Theme.Dark, ColorProfile.TrueColor);
        renderer.Flush(terminal);
        return (terminal.Snapshot(), view.Cursor);
    }

    private static string Text(ScreenSnapshot screen, int row, int width = 14) =>
        string.Concat(Enumerable.Range(0, width).Select(c => screen[row, c].Grapheme ?? " "));

    private static TextArea Lines(int count) =>
        new(Enumerable.Range(1, count).Select(i => $"line{i}").ToArray()) { HasFocus = true, LineNumbers = true };

    [Fact]
    public void Off_ByDefault_DrawsNoGutter()
    {
        var area = new TextArea(["ab", "cd"]);
        Assert.Equal(0, area.GutterWidth);
        var (screen, _) = Draw(area);
        Assert.StartsWith("ab", Text(screen, 0));
    }

    [Fact]
    public void LineNumbers_AreOneBasedAndRightAligned_AndTheTextShiftsRight()
    {
        var (screen, _) = Draw(Lines(12), 14, 12);
        Assert.Equal(3, Lines(12).GutterWidth); // two digits and a space
        Assert.Equal(" 1 line1      ", Text(screen, 0));
        Assert.Equal("10 line10     ", Text(screen, 9));
        Assert.Equal("12 line12     ", Text(screen, 11));
    }

    [Fact]
    public void GutterWidth_FollowsTheDigitsOfTheLineCount()
    {
        Assert.Equal(2, Lines(9).GutterWidth);
        Assert.Equal(3, Lines(10).GutterWidth);
        Assert.Equal(4, Lines(100).GutterWidth);
    }

    [Fact]
    public void ScrolledOffLines_KeepTheirNumbers()
    {
        var (screen, _) = Draw(Lines(12) with { ScrollRow = 7 }, 14, 4);
        Assert.Equal(" 8 line8      ", Text(screen, 0));
        Assert.Equal("11 line11     ", Text(screen, 3));
    }

    [Fact]
    public void LinesPastTheEnd_HaveNoNumber()
    {
        var (screen, _) = Draw(Lines(2), 14, 4);
        Assert.Equal("              ", Text(screen, 2));
    }

    [Fact]
    public void Markers_TakeAColumnBeforeTheNumbers_AndOnlyOnTheirLines()
    {
        var area = Lines(3) with
        {
            GutterMarkers = new Dictionary<int, StyledText> { [1] = StyledText.Of(new StyledSpan("*", Style.Default.Foreground(Color.Red))) },
        };
        Assert.Equal(3, area.GutterWidth); // marker, one digit, space
        var (screen, _) = Draw(area);
        Assert.Equal(" 1 line1      ", Text(screen, 0));
        Assert.Equal("*2 line2      ", Text(screen, 1));
        Assert.NotEqual(screen[1, 3].Style.Foreground, screen[1, 0].Style.Foreground); // red against the text
        Assert.Equal(screen[0, 1].Style.Foreground, screen[1, 1].Style.Foreground);
    }

    [Fact]
    public void EmptyMarkerMap_StillReservesTheColumn_SoTextDoesNotShift()
    {
        var area = Lines(3) with { GutterMarkers = new Dictionary<int, StyledText>() };
        Assert.Equal(3, area.GutterWidth);
    }

    [Fact]
    public void MarkersWithoutNumbers_AreOneColumnPlusASpace()
    {
        var area = new TextArea(["ab"]) { GutterMarkers = new Dictionary<int, StyledText> { [0] = StyledText.Of("!") } };
        Assert.Equal(2, area.GutterWidth);
        var (screen, _) = Draw(area);
        Assert.StartsWith("! ab", Text(screen, 0));
    }

    [Fact]
    public void AMarkerWiderThanItsColumn_IsCut()
    {
        var area = Lines(1) with { GutterMarkers = new Dictionary<int, StyledText> { [0] = StyledText.Of("ERR") } };
        var (screen, _) = Draw(area);
        Assert.Equal("E1 line1      ", Text(screen, 0));
    }

    [Fact]
    public void Cursor_IsPlacedPastTheGutter()
    {
        var area = new TextArea(["abcdef"], 0, 3) { HasFocus = true, LineNumbers = true };
        var (_, cursor) = Draw(area);
        Assert.Equal(2 + 3, cursor.Col);
        Assert.Equal(0, cursor.Row);
    }

    [Fact]
    public void SidewaysScroll_WorksInTheTextColumnsOnly()
    {
        // 14 columns less a 2-column gutter leaves 12 for the text.
        var area = new TextArea(["abcdefghijklmnopqrst"], 0, 20) { HasFocus = true, LineNumbers = true };
        var (screen, cursor) = Draw(area);
        Assert.Equal("1 jklmnopqrst ", Text(screen, 0)); // the number stays put, the text slides
        Assert.Equal(13, cursor.Col); // the last text column
    }

    [Fact]
    public void Selection_IsReversedInTheTextNotTheGutter()
    {
        var area = new TextArea(["abcd"], 0, 3) { HasFocus = true, LineNumbers = true, SelectionAnchor = (0, 1) };
        var (screen, _) = Draw(area);
        Assert.False(screen[0, 0].Style.Attributes.HasFlag(CellAttributes.Inverse));
        Assert.False(screen[0, 2].Style.Attributes.HasFlag(CellAttributes.Inverse)); // a
        Assert.True(screen[0, 3].Style.Attributes.HasFlag(CellAttributes.Inverse));  // b
        Assert.True(screen[0, 4].Style.Attributes.HasFlag(CellAttributes.Inverse));  // c
        Assert.False(screen[0, 5].Style.Attributes.HasFlag(CellAttributes.Inverse)); // d
    }

    [Fact]
    public void StyledLines_ShiftWithTheText()
    {
        var bold = Style.Default.Bold(true);
        var area = new TextArea(["ab"]) { LineNumbers = true, StyledLines = [StyledText.Of("a", new StyledSpan("b", bold))] };
        var (screen, _) = Draw(area);
        Assert.StartsWith("1 ab", Text(screen, 0));
        Assert.False(screen[0, 2].Style.Attributes.HasFlag(CellAttributes.Bold));
        Assert.True(screen[0, 3].Style.Attributes.HasFlag(CellAttributes.Bold));
    }

    [Fact]
    public void Numbers_UseGutterStyle()
    {
        var area = new TextArea(["ab"]) { LineNumbers = true, GutterStyle = Style.Default.Foreground(Color.Red) };
        var (screen, _) = Draw(area);
        Assert.NotEqual(screen[0, 3].Style.Foreground, screen[0, 1].Style.Foreground);
    }

    [Fact]
    public void AGutterAsWideAsTheArea_LeavesNoTextAndThrowsNothing()
    {
        var (screen, _) = Draw(Lines(100), 4, 2);
        Assert.Equal("  1 ", Text(screen, 0, 4)); // numbers only: the text has no column left
        Draw(Lines(100) with { CursorRow = 50, CursorCol = 2 }, 3, 2);
    }
}
