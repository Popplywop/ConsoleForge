using ConsoleForge.Core;
using ConsoleForge.Gallery;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Terminal;
using ConsoleForge.Widgets;

namespace ConsoleForge.Testing.Ghostty;

/// <summary>
/// The production byte path — <see cref="Renderer"/> and <see cref="App"/> writing through a
/// host-stream <c>AnsiTerminal</c> — read back from libghostty-vt.
/// </summary>
public sealed class GhosttyTerminalTests
{
    private const int W = 100;
    private const int H = 30;

    private static void DrawGalleryFrame(GhosttyTerminal terminal) =>
        new Renderer().RenderIfDirty(
            GalleryModel.Initial(), terminal.Width, terminal.Height, Theme.Dark, ColorProfile.TrueColor, terminal);

    [GhosttyFact]
    public void A_gallery_frame_reads_back_as_text()
    {
        using var terminal = new GhosttyTerminal(W, H);

        DrawGalleryFrame(terminal);

        Assert.Equal(1, terminal.FramesFlushed);
        var lines = terminal.Lines;
        Assert.Equal(H, lines.Length);
        Assert.All(lines, line => Assert.Equal(W, line.Length)); // the first page has no wide glyphs

        // Sidebar: a rounded box titled "Widgets" listing every page, one per row.
        Assert.StartsWith("╭", lines[0]);
        Assert.Contains("Widgets", lines[0]);
        string[] pages = ["TextBlock", "Borders", "Layout", "List", "TextInput", "Styles", "ProgressBar",
                          "Spinner", "Table", "Checkbox", "Tabs", "TextArea", "Modal"];
        for (var i = 0; i < pages.Length; i++)
            Assert.Contains(pages[i], lines[1 + i][..22]);

        // Content: the TextBlock page, and the status bar on the last row.
        Assert.Contains("TextBlock Widget", terminal.ScreenContent);
        Assert.Contains("A plain TextBlock renders UTF-8 text with no styling.", terminal.ScreenContent);
        Assert.Contains("↑ up · ↓ down", lines[H - 1]); // the HelpBar, from the sidebar's bindings
        Assert.Contains("◆ Dark", lines[H - 1]);
    }

    [GhosttyFact]
    public void Leaving_the_alternate_screen_restores_the_primary_screen_untouched()
    {
        using var terminal = new GhosttyTerminal(W, H);
        terminal.Write("shell prompt $");
        terminal.Flush();

        terminal.EnterAlternateScreen();
        DrawGalleryFrame(terminal);
        Assert.Equal(GhosttyTerminalScreen.Alternate, terminal.Screen.ActiveScreen);
        Assert.Contains("TextBlock Widget", terminal.ScreenContent);

        terminal.ExitAlternateScreen();

        Assert.Equal(GhosttyTerminalScreen.Primary, terminal.Screen.ActiveScreen);
        var lines = terminal.Lines;
        Assert.Equal("shell prompt $".PadRight(W), lines[0]);
        Assert.All(lines[1..], line => Assert.Equal(new string(' ', W), line));
    }

    private sealed record QuitOnQ(string Text) : IModel
    {
        public ICmd? Init() => null;

        public (IModel Model, ICmd? Cmd) Update(IMsg msg) => msg switch
        {
            KeyMsg { Key: ConsoleKey.Q } => (this, Cmd.Quit()),
            _ => (this, null),
        };

        public IWidget View() => new BorderBox("App", new TextBlock(Text));
    }

    [GhosttyFact]
    public async Task An_app_run_leaves_the_primary_screen_as_it_found_it()
    {
        var terminal = new GhosttyTerminal(40, 8);
        terminal.Write("before");
        terminal.Flush();
        var baseline = terminal.FramesFlushed;

        var run = App.Run(new QuitOnQ("hello from the app"), terminal, Theme.Dark);
        await terminal.WaitForFrames(baseline + 1);
        Assert.Equal(GhosttyTerminalScreen.Alternate, terminal.Screen.ActiveScreen);
        Assert.Contains("hello from the app", terminal.ScreenContent);

        terminal.EnqueueKey(new KeyMsg(ConsoleKey.Q, 'q'));
        await run;
        terminal.Dispose();

        Assert.Equal(GhosttyTerminalScreen.Primary, terminal.Screen.ActiveScreen);
        Assert.True(terminal.Screen.CursorVisible);
        Assert.Equal("before", terminal.Screen.PlainText());
    }

    [GhosttyFact]
    public void Simulated_resize_resizes_the_grid_and_raises_the_event()
    {
        using var terminal = new GhosttyTerminal(W, H);
        TerminalResizedEventArgs? raised = null;
        terminal.Resized += (_, e) => raised = e;

        terminal.SimulateResize(60, 20);

        Assert.Equal((60, 20), (terminal.Width, terminal.Height));
        Assert.Equal((60, 20), (terminal.Screen.Columns, terminal.Screen.Rows));
        Assert.Equal(20, terminal.Lines.Length);
        Assert.NotNull(raised);
        Assert.Equal((60, 20), (raised.Width, raised.Height));
    }
}
