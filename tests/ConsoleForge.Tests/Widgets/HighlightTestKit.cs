using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Testing;

namespace ConsoleForge.Tests.Widgets;

/// <summary>Draws a widget through the real renderer and exposes the colours the theme's highlight styles come out as.</summary>
internal static class HighlightTestKit
{
    // The Dark theme's highlight colours, as the screen reads them back. Read from the theme,
    // so retuning a colour does not mean editing every test that checks where it lands.
    public static readonly CellColor Selection = Rgb(Theme.Dark.SelectionStyle.Bg);
    public static readonly CellColor Match = Rgb(Theme.Dark.SearchMatchStyle.Bg);
    public static readonly CellColor CurrentMatch = Rgb(Theme.Dark.CurrentSearchMatchStyle.Bg);
    public static readonly CellColor MatchText = Rgb(Theme.Dark.SearchMatchStyle.Fg);
    public static readonly CellColor CursorLine = Rgb(Theme.Dark.CursorLineStyle.Bg);
    public static readonly CellColor Row = Rgb(Theme.Dark.SelectedRowStyle.Bg);
    public static readonly CellColor RowInactive = Rgb(Theme.Dark.SelectedRowInactiveStyle.Bg);
    public static readonly CellColor Cell = Rgb(Theme.Dark.SelectedCellStyle.Bg);
    public static readonly CellColor Page = Rgb(Theme.Dark.BaseStyle.Bg);

    private static CellColor Rgb(IColor? color) => color is TrueColor t
        ? CellColor.FromRgb(t.R, t.G, t.B)
        : throw new InvalidOperationException($"Expected a true colour, got {color}");

    public static ScreenSnapshot Draw(
        IWidget widget, int width, int height, Theme? theme = null, ColorProfile profile = ColorProfile.TrueColor)
    {
        var terminal = new VirtualTerminal(width, height);
        var renderer = new Renderer();
        renderer.Render(widget, width, height, theme ?? Theme.Dark, profile);
        renderer.Flush(terminal);
        return terminal.Snapshot();
    }

    public static bool Inverse(ScreenSnapshot s, int row, int col) =>
        s[row, col].Style.Attributes.HasFlag(CellAttributes.Inverse);

    public static bool Has(ScreenSnapshot s, int row, int col, CellAttributes flag) =>
        s[row, col].Style.Attributes.HasFlag(flag);

    public static bool Underlined(ScreenSnapshot s, int row, int col) =>
        s[row, col].Style.Underline != ConsoleForge.Testing.UnderlineStyle.None;

    public static CellColor Bg(ScreenSnapshot s, int row, int col) => s[row, col].Style.Background;

    public static CellColor Fg(ScreenSnapshot s, int row, int col) => s[row, col].Style.Foreground;
}
