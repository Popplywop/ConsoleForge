using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Testing;

namespace ConsoleForge.Tests.Widgets;

/// <summary>Draws a widget through the real renderer and exposes the colours the theme's highlight styles come out as.</summary>
internal static class HighlightTestKit
{
    // The Dark theme's highlight colours, as the screen reads them back.
    public static readonly CellColor Selection = CellColor.FromRgb(0x3A, 0x4D, 0x70);
    public static readonly CellColor Match = CellColor.FromRgb(0xE5, 0xC0, 0x7B);
    public static readonly CellColor CurrentMatch = CellColor.FromRgb(0xFF, 0x9E, 0x3B);
    public static readonly CellColor MatchText = CellColor.FromRgb(0x1C, 0x1C, 0x1C);
    public static readonly CellColor CursorLine = CellColor.FromRgb(0x26, 0x26, 0x26);
    public static readonly CellColor Row = CellColor.FromRgb(0x2E, 0x3B, 0x52);
    public static readonly CellColor RowInactive = CellColor.FromRgb(0x2A, 0x2A, 0x2A);
    public static readonly CellColor Cell = CellColor.FromRgb(0x45, 0x5B, 0x80);
    public static readonly CellColor Page = CellColor.FromRgb(0x1C, 0x1C, 0x1C);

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
