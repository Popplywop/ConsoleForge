using ConsoleForge.Styling;

namespace ConsoleForge.Tests.Styling;

/// <summary>
/// The theme's highlight styles as drawn at a colour profile: what the widgets draw, and what an
/// app drawing its own rows gets from the same public methods.
/// </summary>
public class ThemeTests
{
    private static readonly Theme T = Theme.Dark;

    public static TheoryData<ColorProfile> Subtle => [ColorProfile.Ansi256, ColorProfile.TrueColor];
    public static TheoryData<ColorProfile> Thin => [ColorProfile.Ansi, ColorProfile.NoColor];

    [Theory, MemberData(nameof(Subtle))]
    public void FromTwoFiftySixColoursUp_EachIsTheThemeMember(ColorProfile profile)
    {
        Assert.Equal(T.SelectionStyle, T.ResolveSelection(profile));
        Assert.Equal(T.SearchMatchStyle, T.ResolveSearchMatch(profile));
        Assert.Equal(T.CurrentSearchMatchStyle, T.ResolveCurrentSearchMatch(profile));
        Assert.Equal(T.CursorLineStyle, T.ResolveCursorLine(profile));
        Assert.Equal(T.SelectedRowStyle, T.ResolveSelectedRow(active: true, profile));
        Assert.Equal(T.SelectedRowInactiveStyle, T.ResolveSelectedRow(active: false, profile));
        Assert.Equal(T.SelectedCellStyle, T.ResolveSelectedCell(active: true, profile));
    }

    [Theory, MemberData(nameof(Subtle))]
    public void AnInactiveCell_TakesTheActiveRowsBackground(ColorProfile profile)
    {
        var cell = T.ResolveSelectedCell(active: false, profile);
        Assert.Equal(T.SelectedRowStyle.Bg, cell.Bg);
        Assert.Equal(T.SelectedCellStyle.IsBold, cell.IsBold);
    }

    [Theory, MemberData(nameof(Thin))]
    public void BelowTwoFiftySixColours_RowsAndSelectionAreReverseVideo(ColorProfile profile)
    {
        Assert.Equal(Style.Default.Reverse(), T.ResolveSelection(profile));
        Assert.Equal(Style.Default.Reverse(), T.ResolveSelectedRow(active: true, profile));
        Assert.Equal(Style.Default.Reverse(), T.ResolveSelectedRow(active: false, profile));
        Assert.Equal(Style.Default.Reverse(false).Bold(), T.ResolveSelectedCell(active: true, profile));
        Assert.Equal(Style.Default.Underline(), T.ResolveCursorLine(profile));
    }

    [Fact]
    public void Matches_KeepTheirColoursUnderSixteen_AndFallBackOnlyWithNone()
    {
        Assert.Equal(T.SearchMatchStyle, T.ResolveSearchMatch(ColorProfile.Ansi));
        Assert.Equal(T.CurrentSearchMatchStyle, T.ResolveCurrentSearchMatch(ColorProfile.Ansi));
        Assert.Equal(Style.Default.Underline(), T.ResolveSearchMatch(ColorProfile.NoColor));
        Assert.Equal(Style.Default.Reverse().Bold(), T.ResolveCurrentSearchMatch(ColorProfile.NoColor));
    }

    [Fact]
    public void ATheme_SettingNone_DrawsReverseVideo()
    {
        Assert.True(Theme.Default.ResolveSelection(ColorProfile.TrueColor).IsReverse);
        Assert.True(Theme.Default.ResolveSelectedRow(true, ColorProfile.TrueColor).IsReverse);
        Assert.True(Theme.Default.ResolveSelectedRow(false, ColorProfile.TrueColor).IsReverse);
    }
}
