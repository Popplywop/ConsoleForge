using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Testing;
using ConsoleForge.Widgets;

namespace ConsoleForge.Tests.Core;

/// <summary>
/// <see cref="Cmd.Println(string)"/>: permanent lines above an inline viewport, which
/// stays below them.
/// </summary>
public class PrintlnTests
{
    private const int W = 20;

    /// <summary>Prints a line per key: P plain, B styled, M two lines, X controls; E prints then quits; Q quits.</summary>
    private sealed record Model(int Printed = 0, ICmd? OnInit = null) : IModel
    {
        public ICmd? Init() => OnInit;

        public (IModel Model, ICmd? Cmd) Update(IMsg msg) => msg switch
        {
            KeyMsg { Key: ConsoleKey.Q } => (this, Cmd.Quit()),
            KeyMsg { Key: ConsoleKey.P } => Next(Cmd.Println($"built {Printed}")),
            KeyMsg { Key: ConsoleKey.B } => Next(Cmd.Println(StyledText.Of("ok ", new StyledSpan("bold", Style.Default.Bold())))),
            KeyMsg { Key: ConsoleKey.M } => Next(Cmd.Println("one\ntwo")),
            KeyMsg { Key: ConsoleKey.X } => Next(Cmd.Println("a\x1b[2Jb\tc\rd")),
            KeyMsg { Key: ConsoleKey.E } => (this, Cmd.Sequence(Cmd.Println("last words"), Cmd.Quit())),
            _ => (this, null),
        };

        private (IModel, ICmd?) Next(ICmd cmd) => (this with { Printed = Printed + 1 }, cmd);

        public IWidget View() => new Container(Axis.Vertical,
        [
            new TextBlock("[viewport]") { Height = SizeConstraint.Fixed(1) },
            new TextBlock($"printed {Printed}") { Height = SizeConstraint.Fixed(1) },
        ]);
    }

    private static string Screen(VirtualTerminal t) => string.Join("|", t.Lines.Select(l => l.TrimEnd()));

    private static async Task Press(VirtualTerminal terminal, ConsoleKey key)
    {
        int frames = terminal.FramesFlushed;
        terminal.EnqueueKey(new KeyMsg(key, char.ToLowerInvariant((char)key)));
        await terminal.WaitForFrames(frames + 1);
    }

    private static async Task<VirtualTerminal> Run(int height, Model model, Func<VirtualTerminal, Task> whileRunning,
        Viewport? viewport = null, bool quit = true)
    {
        var terminal = new VirtualTerminal(W, height);
        terminal.Write("$ build\r\n");
        int baseline = terminal.FramesFlushed;
        var run = App.Run(model, terminal, Theme.Dark, viewport: viewport ?? Viewport.Inline(2));
        await terminal.WaitForFrames(baseline + 1);
        await whileRunning(terminal);
        if (quit) terminal.EnqueueKey(new KeyMsg(ConsoleKey.Q, 'q'));
        await run;
        return terminal;
    }

    [Fact]
    public async Task Lines_go_above_the_viewport_which_stays_below_them()
    {
        var terminal = await Run(8, new Model(), async t =>
        {
            await Press(t, ConsoleKey.P);
            Assert.Equal("$ build|built 0|[viewport]|printed 1||||", Screen(t));
            await Press(t, ConsoleKey.P);
            Assert.Equal("$ build|built 0|built 1|[viewport]|printed 2|||", Screen(t));
        });

        Assert.Equal("$ build|built 0|built 1|[viewport]|printed 2|||", Screen(terminal));
        Assert.Equal((5, 0), terminal.Snapshot().Cursor);
    }

    [Fact]
    public async Task At_the_bottom_printed_lines_scroll_the_screen()
    {
        var terminal = await Run(4, new Model(), async t =>
        {
            await Press(t, ConsoleKey.P);
            await Press(t, ConsoleKey.P);
            Assert.Equal("built 0|built 1|[viewport]|printed 2", Screen(t));
        });

        Assert.Equal("built 1|[viewport]|printed 2|", Screen(terminal));
    }

    [Fact]
    public async Task A_newline_starts_a_new_line()
    {
        await Run(8, new Model(), async t =>
        {
            await Press(t, ConsoleKey.M);
            Assert.Equal("$ build|one|two|[viewport]|printed 1|||", Screen(t));
        });
    }

    [Fact]
    public async Task Control_characters_are_dropped()
    {
        await Run(8, new Model(), async t =>
        {
            await Press(t, ConsoleKey.X);
            Assert.Equal("$ build|a[2Jb cd|[viewport]|printed 1||||", Screen(t));
        });
    }

    [Fact]
    public async Task Styled_spans_keep_their_style()
    {
        await Run(8, new Model(), async t =>
        {
            await Press(t, ConsoleKey.B);
            var screen = t.Snapshot();
            Assert.Equal("ok bold", screen.RowText(1).TrimEnd());
            Assert.False(screen[1, 0].Style.Attributes.HasFlag(CellAttributes.Bold));
            Assert.True(screen[1, 3].Style.Attributes.HasFlag(CellAttributes.Bold));
        });
    }

    [Fact]
    public async Task Printed_from_Init_it_comes_before_the_first_frame()
    {
        await Run(8, new Model(OnInit: Cmd.Println("starting")), async t =>
        {
            await t.WaitForWrite(w => w.Contains("starting"));
            // Not Press: the frame carrying "starting" may not be counted as flushed yet, so a
            // frame count taken here could be satisfied by it instead of by the key's frame.
            // "built 0" is written by the frame that follows the key, together with the viewport redraw.
            var drawn = t.WaitForWrite(w => w.Contains("built 0"));
            t.EnqueueKey(new KeyMsg(ConsoleKey.P, 'p'));
            await drawn;
            Assert.Equal("$ build|starting|built 0|[viewport]|printed 1|||", Screen(t));
        });
    }

    [Fact]
    public async Task A_line_printed_as_the_app_quits_is_still_printed()
    {
        var terminal = await Run(8, new Model(), t =>
        {
            t.EnqueueKey(new KeyMsg(ConsoleKey.E, 'e'));
            return Task.CompletedTask;
        }, quit: false);

        Assert.Equal("$ build|last words|[viewport]|printed 0||||", Screen(terminal));
        Assert.Equal((4, 0), terminal.Snapshot().Cursor);
    }

    [Fact]
    public async Task Printed_lines_outlive_a_cleared_viewport()
    {
        var terminal = await Run(8, new Model(), async t => await Press(t, ConsoleKey.P),
            Viewport.Inline(2, clearOnExit: true));

        Assert.Equal("$ build|built 0||||||", Screen(terminal));
        Assert.Equal((2, 0), terminal.Snapshot().Cursor);
    }

    [Fact]
    public async Task On_the_alternate_screen_it_does_nothing()
    {
        var terminal = await Run(8, new Model(), async t =>
        {
            int frames = t.FramesFlushed;
            t.EnqueueKey(new KeyMsg(ConsoleKey.P, 'p'));
            await t.WaitForFrames(frames + 1); // the model's count changes, so a frame follows
            Assert.Contains("printed 1", t.ScreenContent);
        }, Viewport.FullScreen);

        Assert.DoesNotContain(terminal.WriteHistory, w => w.Contains("built 0"));
    }
}
