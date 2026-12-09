using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Widgets;

namespace ConsoleForge.Testing.Ghostty;

/// <summary>
/// The profile a host states for its terminal decides the colours that reach the screen:
/// ghostty's cell holds the RGB the app asked for only when the host said truecolor.
/// </summary>
public sealed class GhosttyColorProfileTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private sealed record Red : IModel
    {
        public ICmd? Init() => null;
        public (IModel Model, ICmd? Cmd) Update(IMsg msg) =>
            msg is KeyMsg { Key: ConsoleKey.Q } ? (this, Cmd.Quit()) : (this, null);
        public IWidget View() => new TextBlock("red", Style.Default.Foreground(Color.FromHex("#ff0000")));
    }

    private static async Task<CellColor> ForegroundOfFirstCell(ColorProfile profile)
    {
        var terminal = new GhosttyTerminal(20, 3, colorProfile: profile);
        var run = App.Run(new Red(), terminal);
        await terminal.WaitForFrames(1).WaitAsync(Patience, TestContext.Current.CancellationToken);
        var cell = terminal.Snapshot()[0, 0];

        terminal.SendInput("q");
        await run.WaitAsync(Patience, TestContext.Current.CancellationToken);
        terminal.Dispose();

        Assert.Equal("r", cell.Grapheme);
        return cell.Style.Foreground;
    }

    [GhosttyFact]
    public async Task TrueColor_reaches_the_cell_as_rgb() =>
        Assert.Equal(CellColor.FromRgb(0xff, 0x00, 0x00), await ForegroundOfFirstCell(ColorProfile.TrueColor));

    [GhosttyFact]
    public async Task Ansi_reaches_the_cell_as_a_palette_colour() =>
        Assert.Equal(CellColor.FromPalette(9), await ForegroundOfFirstCell(ColorProfile.Ansi));
}
