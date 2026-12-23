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

    // ── The highlight ladder ──────────────────────────────────────────────────
    //
    // Each built-in theme's row backgrounds must read as distinct steps away from the page:
    // cursor line (faintest), an unfocused widget's row, a focused one's, a table's cell;
    // and the selection must not be mistaken for a focused row. Measured as WCAG contrast
    // ratios ((L1 + 0.05) / (L2 + 0.05) of relative luminance), which is what the eye
    // compares. 0.11.0 shipped Dark's inactive row 1.05 from its cursor line and Tokyo
    // Night's identical to it; these floors keep a new or retuned theme from doing that.

    private const double PageToCursorLine = 1.05;
    private const double Step = 1.08;     // cursor line to inactive row, inactive to active
    private const double CellStep = 1.15; // active row to its cell
    private const double ReadableText = 4.5; // WCAG AA for body text

    /// <summary>Every built-in theme, both sides of Adaptive, with the page it is drawn on.</summary>
    public static TheoryData<string> Ladders => ["Dark", "Light", "Dracula", "Nord", "Monokai", "Tokyo Night", "Adaptive (dark)", "Adaptive (light)"];

    // Adaptive sets no page colour (the terminal's shows through), so each side is measured on
    // the page of the theme whose palette it borrows.
    private static (Theme Theme, bool Dark, IColor? Page) Find(string name) => name switch
    {
        "Adaptive (dark)" => (Theme.Adaptive, true, Theme.Dark.BaseStyle.Bg),
        "Adaptive (light)" => (Theme.Adaptive, false, Theme.Light.BaseStyle.Bg),
        _ => Theme.BuiltIn.Single(t => t.Name == name) is var t ? (t, t != Theme.Light, t.BaseStyle.Bg) : default,
    };

    private static double Luminance(IColor? color, bool dark)
    {
        var c = color is AdaptiveColor a ? a.Resolve(dark) : color;
        var t = Assert.IsType<TrueColor>(c);
        static double Channel(byte v)
        {
            double s = v / 255.0;
            return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Channel(t.R) + 0.7152 * Channel(t.G) + 0.0722 * Channel(t.B);
    }

    private static double Contrast(double a, double b) => (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);

    [Theory, MemberData(nameof(Ladders))]
    public void RowBackgrounds_StepAwayFromThePage_InOrder(string name)
    {
        var (theme, dark, page) = Find(name);
        double bg = Luminance(page, dark);
        double fg = Luminance(theme.BaseStyle.Fg, dark);
        double cursor = Luminance(theme.CursorLineStyle.Bg, dark);
        double inactive = Luminance(theme.SelectedRowInactiveStyle.Bg, dark);
        double active = Luminance(theme.SelectedRowStyle.Bg, dark);
        double cell = Luminance(theme.SelectedCellStyle.Bg, dark);
        double selection = Luminance(theme.SelectionStyle.Bg, dark);

        // Every step moves towards the text's luminance: lighter on a dark page, darker on a light one.
        int toward = Math.Sign(fg - bg);
        foreach (var (what, l) in new[] { ("cursor line", cursor), ("inactive row", inactive), ("active row", active), ("cell", cell), ("selection", selection) })
            Assert.True(Math.Sign(l - bg) == toward, $"{name}: the {what} is on the wrong side of the page");

        Assert.True(Contrast(cursor, bg) >= PageToCursorLine, $"{name}: cursor line {Contrast(cursor, bg):F3} from the page");
        Assert.True(Contrast(inactive, cursor) >= Step && Math.Abs(inactive - bg) > Math.Abs(cursor - bg),
            $"{name}: inactive row {Contrast(inactive, cursor):F3} from the cursor line");
        Assert.True(Contrast(active, inactive) >= Step && Math.Abs(active - bg) > Math.Abs(inactive - bg),
            $"{name}: active row {Contrast(active, inactive):F3} from the inactive row");
        Assert.True(Contrast(cell, active) >= CellStep && Math.Abs(cell - bg) > Math.Abs(active - bg),
            $"{name}: cell {Contrast(cell, active):F3} from the active row");
        Assert.True(Contrast(selection, active) >= Step, $"{name}: selection {Contrast(selection, active):F3} from the active row");
    }

    [Theory, MemberData(nameof(Ladders))]
    public void TheText_StaysReadable_OnEveryRowBackground(string name)
    {
        var (theme, dark, _) = Find(name);
        double fg = Luminance(theme.BaseStyle.Fg, dark);
        foreach (var (what, style) in new[]
        {
            ("cursor line", theme.CursorLineStyle), ("inactive row", theme.SelectedRowInactiveStyle),
            ("active row", theme.SelectedRowStyle), ("cell", theme.SelectedCellStyle), ("selection", theme.SelectionStyle),
        })
        {
            double ratio = Contrast(fg, Luminance(style.Bg, dark));
            Assert.True(ratio >= ReadableText, $"{name}: text on the {what} is {ratio:F2}:1");
        }
    }
}
