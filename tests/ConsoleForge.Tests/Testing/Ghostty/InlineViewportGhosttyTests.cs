using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Widgets;

namespace ConsoleForge.Testing.Ghostty;

/// <summary>
/// <see cref="Viewport.Inline"/> through the production byte path, read back from
/// libghostty-vt: relative cursor moves, the line feeds that make room, and the
/// cursor left under the last frame once the terminal is disposed.
/// </summary>
public sealed class InlineViewportGhosttyTests
{
    private const int W = 30;

    private sealed record Model(int N = 0) : IModel
    {
        public ICmd? Init() => null;

        public (IModel Model, ICmd? Cmd) Update(IMsg msg) => msg switch
        {
            KeyMsg { Key: ConsoleKey.Q } => (this, Cmd.Quit()),
            KeyMsg { Key: ConsoleKey.N } => (this with { N = N + 1 }, null),
            _ => (this, null),
        };

        public IWidget View() => new Container(Axis.Vertical,
        [
            new TextBlock("top") { Height = SizeConstraint.Fixed(1) },
            new TextBlock("middle") { Height = SizeConstraint.Fixed(1) },
            new TextBlock($"count {N}") { Height = SizeConstraint.Fixed(1) },
        ]);
    }

    private static string[] Rows(GhosttyTerminal terminal) => [.. terminal.Lines.Select(l => l.TrimEnd())];

    private static async Task Run(GhosttyTerminal terminal, Viewport viewport)
    {
        var baseline = terminal.FramesFlushed;
        var run = App.Run(new Model(), terminal, Theme.Dark, viewport: viewport);
        await terminal.WaitForFrames(baseline + 1);

        var frames = terminal.FramesFlushed;
        terminal.EnqueueKey(new KeyMsg(ConsoleKey.N, 'n'));
        await terminal.WaitForFrames(frames + 1);

        terminal.EnqueueKey(new KeyMsg(ConsoleKey.Q, 'q'));
        await run;
        terminal.Dispose();
    }

    [GhosttyFact]
    public async Task The_last_frame_stays_under_the_prompt_with_the_cursor_below_it()
    {
        var terminal = new GhosttyTerminal(W, 8);
        terminal.Write("$ demo\r\n");
        terminal.Flush();

        await Run(terminal, Viewport.Inline(3));

        Assert.Equal(GhosttyTerminalScreen.Primary, terminal.Screen.ActiveScreen);
        Assert.Equal(["$ demo", "top", "middle", "count 1", "", "", "", ""], Rows(terminal));
        Assert.Equal((4, 0), terminal.Screen.Cursor);
        Assert.True(terminal.Screen.CursorVisible);
    }

    [GhosttyFact]
    public async Task At_the_bottom_the_screen_scrolls_up_to_fit_the_viewport()
    {
        var terminal = new GhosttyTerminal(W, 6);
        for (int i = 0; i < 5; i++) terminal.Write($"line {i}\r\n");
        terminal.Flush();

        await Run(terminal, Viewport.Inline(3));

        Assert.Equal(["line 3", "line 4", "top", "middle", "count 1", ""], Rows(terminal));
        Assert.Equal((5, 0), terminal.Screen.Cursor);
    }

    [GhosttyFact]
    public async Task ClearOnExit_leaves_only_the_prompt()
    {
        var terminal = new GhosttyTerminal(W, 6);
        terminal.Write("$ pick\r\n");
        terminal.Flush();

        await Run(terminal, Viewport.Inline(3, clearOnExit: true));

        Assert.Equal(["$ pick", "", "", "", "", ""], Rows(terminal));
        Assert.Equal((1, 0), terminal.Screen.Cursor);
    }
}
