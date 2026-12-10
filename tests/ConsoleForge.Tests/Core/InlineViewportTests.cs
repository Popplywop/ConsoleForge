using System.Collections.Concurrent;
using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Testing;
using ConsoleForge.Widgets;

namespace ConsoleForge.Tests.Core;

/// <summary>
/// <see cref="Viewport.Inline"/>: the app draws under the prompt on the primary screen,
/// addressing its rows relative to the cursor, and leaves its last frame behind.
/// </summary>
public class InlineViewportTests
{
    private const int W = 20;

    /// <summary>Three rows; N counts up, Q quits. Records every message.</summary>
    private sealed record Model(int N = 0, ConcurrentQueue<IMsg>? Seen = null, bool WithInput = false) : IModel
    {
        public ICmd? Init() => null;

        public (IModel Model, ICmd? Cmd) Update(IMsg msg)
        {
            Seen?.Enqueue(msg);
            return msg switch
            {
                KeyMsg { Key: ConsoleKey.Q } => (this, Cmd.Quit()),
                KeyMsg { Key: ConsoleKey.N } => (this with { N = N + 1 }, null),
                _ => (this, null),
            };
        }

        public IWidget View() => new Container(Axis.Vertical,
        [
            new TextBlock("top") { Height = SizeConstraint.Fixed(1) },
            WithInput
                ? new TextInput { Value = "ab", CursorPosition = 1, HasFocus = true, Height = SizeConstraint.Fixed(1) }
                : new TextBlock("middle") { Height = SizeConstraint.Fixed(1) },
            new TextBlock($"count {N}") { Height = SizeConstraint.Fixed(1) },
        ]);
    }

    private static string[] Rows(VirtualTerminal terminal) => [.. terminal.Lines.Select(l => l.TrimEnd())];

    private static async Task<VirtualTerminal> RunAndQuit(
        VirtualTerminal terminal, Viewport viewport, IModel? model = null, Func<VirtualTerminal, Task>? whileRunning = null)
    {
        int baseline = terminal.FramesFlushed;
        var run = App.Run(model ?? new Model(), terminal, Theme.Dark, viewport: viewport);
        await terminal.WaitForFrames(baseline + 1);
        if (whileRunning is not null) await whileRunning(terminal);
        terminal.EnqueueKey(new KeyMsg(ConsoleKey.Q, 'q'));
        await run;
        return terminal;
    }

    [Fact]
    public async Task Draws_under_the_prompt_and_leaves_the_frame_behind()
    {
        var terminal = new VirtualTerminal(W, 8);
        terminal.Write("$ demo\r\n");

        await RunAndQuit(terminal, Viewport.Inline(3));

        Assert.Equal(["$ demo", "top", "middle", "count 0", "", "", "", ""], Rows(terminal));
        var screen = terminal.Snapshot();
        Assert.Equal((4, 0), screen.Cursor);
        Assert.True(screen.CursorVisible);
        Assert.Equal(ScreenBuffer.Primary, screen.ActiveScreen);
        Assert.DoesNotContain(terminal.WriteHistory, w => w.Contains("\x1b[?1049h"));
    }

    [Fact]
    public async Task Near_the_bottom_the_screen_scrolls_to_make_room()
    {
        var terminal = new VirtualTerminal(W, 6);
        for (int i = 0; i < 5; i++) terminal.Write($"line {i}\r\n");

        await RunAndQuit(terminal, Viewport.Inline(3));

        // Two lines scrolled away to fit the viewport, one more for the cursor under it.
        Assert.Equal(["line 3", "line 4", "top", "middle", "count 0", ""], Rows(terminal));
        Assert.Equal((5, 0), terminal.Snapshot().Cursor);
    }

    [Fact]
    public async Task ClearOnExit_erases_the_viewport()
    {
        var terminal = new VirtualTerminal(W, 6);
        terminal.Write("$ pick\r\n");

        await RunAndQuit(terminal, Viewport.Inline(3, clearOnExit: true));

        Assert.Equal(["$ pick", "", "", "", "", ""], Rows(terminal));
        Assert.Equal((1, 0), terminal.Snapshot().Cursor);
    }

    [Fact]
    public async Task Later_frames_redraw_in_place()
    {
        var terminal = new VirtualTerminal(W, 8);
        terminal.Write("$ demo\r\n");

        await RunAndQuit(terminal, Viewport.Inline(3), whileRunning: async t =>
        {
            int frames = t.FramesFlushed;
            t.EnqueueKey(new KeyMsg(ConsoleKey.N, 'n'));
            await t.WaitForFrames(frames + 1);
            Assert.Equal(["$ demo", "top", "middle", "count 1", "", "", "", ""], Rows(t));
        });

        Assert.Equal(["$ demo", "top", "middle", "count 1", "", "", "", ""], Rows(terminal));
    }

    [Fact]
    public async Task A_visible_cursor_does_not_throw_the_next_frame_off()
    {
        // The cursor is parked in the middle row between frames; the next frame has to
        // move from there, not from where its last cell was written.
        var terminal = new VirtualTerminal(W, 8);
        terminal.Write("$ demo\r\n");

        await RunAndQuit(terminal, Viewport.Inline(3), new Model(WithInput: true), async t =>
        {
            Assert.Equal(2, t.Snapshot().Cursor.Row);
            Assert.True(t.Snapshot().CursorVisible);

            int frames = t.FramesFlushed;
            t.EnqueueKey(new KeyMsg(ConsoleKey.N, 'n'));
            await t.WaitForFrames(frames + 1);
            Assert.Equal("count 1", Rows(t)[3]);
            Assert.Equal("top", Rows(t)[1]);
        });

        Assert.Equal((4, 0), terminal.Snapshot().Cursor);
    }

    [Fact]
    public async Task The_model_is_told_the_viewports_size()
    {
        var seen = new ConcurrentQueue<IMsg>();
        await RunAndQuit(new VirtualTerminal(W, 8), Viewport.Inline(3), new Model(Seen: seen));

        Assert.Equal(new WindowResizeMsg(W, 3), seen.OfType<WindowResizeMsg>().First());
    }

    /// <summary>As many rows as <see cref="Count"/>; N adds one, D drops one, Q quits.</summary>
    private sealed record Growing(int Count = 1, bool Measurable = true, bool OneBlock = false) : IModel
    {
        public ICmd? Init() => null;

        public (IModel Model, ICmd? Cmd) Update(IMsg msg) => msg switch
        {
            KeyMsg { Key: ConsoleKey.Q } => (this, Cmd.Quit()),
            KeyMsg { Key: ConsoleKey.N } => (this with { Count = Count + 1 }, null),
            KeyMsg { Key: ConsoleKey.D } => (this with { Count = Count - 1 }, null),
            _ => (this, null),
        };

        public IWidget View()
        {
            if (OneBlock)
                return new TextBlock(string.Join("\n", Enumerable.Range(0, Count).Select(i => $"row {i}")));
            var rows = new Container(Axis.Vertical,
                [.. Enumerable.Range(0, Count).Select(i => (IWidget)new TextBlock($"row {i}"))]);
            return Measurable ? rows : new Unmeasured("first");
        }
    }

    /// <summary>Writes one line at its top without being <see cref="IMeasurable"/>.</summary>
    private sealed record Unmeasured(string Text) : IWidget
    {
        public SizeConstraint Width => SizeConstraint.Flex(1);
        public SizeConstraint Height => SizeConstraint.Flex(1);
        public Style Style => Style.Default;
        public void Render(IRenderContext ctx) => ctx.Write(ctx.Region.Col, ctx.Region.Row, Text, Style.Default);
    }

    private static async Task Press(VirtualTerminal terminal, ConsoleKey key)
    {
        int frames = terminal.FramesFlushed;
        terminal.EnqueueKey(new KeyMsg(key, char.ToLowerInvariant((char)key)));
        await terminal.WaitForFrames(frames + 1);
    }

    [Fact]
    public async Task Sized_to_content_it_grows_and_shrinks_with_the_view()
    {
        var terminal = new VirtualTerminal(W, 8);
        terminal.Write("$ demo\r\n");

        await RunAndQuit(terminal, Viewport.Inline(), new Growing(), async t =>
        {
            Assert.Equal(["$ demo", "row 0", "", "", "", "", "", ""], Rows(t));

            await Press(t, ConsoleKey.N);
            await Press(t, ConsoleKey.N);
            Assert.Equal(["$ demo", "row 0", "row 1", "row 2", "", "", "", ""], Rows(t));

            await Press(t, ConsoleKey.D);
            Assert.Equal(["$ demo", "row 0", "row 1", "", "", "", "", ""], Rows(t));
        });

        Assert.Equal((3, 0), terminal.Snapshot().Cursor);
    }

    [Fact]
    public async Task Growing_at_the_bottom_scrolls_the_screen()
    {
        var terminal = new VirtualTerminal(W, 4);
        terminal.Write("a\r\nb\r\nc\r\n");

        await RunAndQuit(terminal, Viewport.Inline(), new Growing(), async t =>
        {
            Assert.Equal(["a", "b", "c", "row 0"], Rows(t));
            await Press(t, ConsoleKey.N);
            Assert.Equal(["b", "c", "row 0", "row 1"], Rows(t));
        });

        Assert.Equal(["c", "row 0", "row 1", ""], Rows(terminal));
    }

    [Fact]
    public async Task Sized_to_content_it_stops_at_the_terminals_height()
    {
        var terminal = new VirtualTerminal(W, 4);

        await RunAndQuit(terminal, Viewport.Inline(), new Growing(Count: 10, OneBlock: true), t =>
        {
            Assert.Equal("row 0|row 1|row 2|row 3", string.Join("|", Rows(t)));
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task A_root_that_cannot_measure_itself_takes_the_terminals_height()
    {
        var terminal = new VirtualTerminal(W, 5);
        terminal.Write("$ demo\r\n");

        await RunAndQuit(terminal, Viewport.Inline(), new Growing(Measurable: false), t =>
        {
            // Five rows from the prompt's next line: the screen scrolled one to fit them.
            Assert.Equal("first||||", string.Join("|", Rows(t)));
            return Task.CompletedTask;
        });
    }

    /// <summary>
    /// Resize, then wait for the screen to read <paramref name="expected"/>. Not for a frame
    /// count: one resize can draw twice (the frame timer at the new size, then the resize's
    /// own redraw), so a count can be met by a frame left over from the resize before.
    /// </summary>
    private static async Task Resize(VirtualTerminal terminal, int width, int height, string expected)
    {
        terminal.SimulateResize(width, height);
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (string.Join("|", Rows(terminal)) != expected && DateTime.UtcNow < deadline)
            await Task.Delay(5, TestContext.Current.CancellationToken);
        Assert.Equal(expected, string.Join("|", Rows(terminal)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task On_a_terminal_that_cuts_rows_a_resize_redraws_in_place(bool withInput)
    {
        // VirtualScreen cuts rows off when it narrows, as xterm does: no rows re-wrap, so
        // the frame's top is exactly where the renderer left it, cursor visible or not.
        var terminal = new VirtualTerminal(W, 8);
        terminal.Write("$ demo\r\n");

        await RunAndQuit(terminal, Viewport.Inline(3), new Model(WithInput: withInput), async t =>
        {
            var middle = withInput ? "ab" : "middle";
            await Resize(t, 6, 8, $"$ demo|top|{middle}|count||||");
            await Resize(t, W, 8, $"$ demo|top|{middle}|count 0||||");
        });
    }

    [Fact]
    public async Task A_shorter_terminal_caps_a_fixed_viewport()
    {
        var terminal = new VirtualTerminal(W, 8);
        terminal.Write("$ demo\r\n");

        await RunAndQuit(terminal, Viewport.Inline(3), new Growing(Count: 3, OneBlock: true), async t =>
        {
            await Resize(t, W, 2, "row 0|row 1");
        });
    }

    [Fact]
    public void Mouse_tracking_is_refused()
    {
        // Thrown by Run itself, before it returns a task: nothing is started.
        var ex = Assert.Throws<ArgumentException>(() =>
        {
            _ = App.Run(new Model(), new VirtualTerminal(W, 8), enableMouse: true, viewport: Viewport.Inline(3));
        });
        Assert.Equal("enableMouse", ex.ParamName);
    }

    /// <summary>A red image, with whatever capabilities it is given.</summary>
    private sealed record ImageModel(Terminal.TerminalCapabilities? Capabilities) : IModel
    {
        public ICmd? Init() => null;

        public (IModel Model, ICmd? Cmd) Update(IMsg msg) =>
            msg is KeyMsg { Key: ConsoleKey.Q } ? (this, Cmd.Quit()) : (this, null);

        public IWidget View()
        {
            var pixels = new byte[2 * 4 * 4];
            for (int i = 0; i < pixels.Length; i += 4) (pixels[i], pixels[i + 3]) = (255, 255);
            return new ImageWidget(new RgbaImageData(pixels, 2, 4), Capabilities);
        }
    }

    [Fact]
    public async Task An_image_without_Kitty_draws_in_half_blocks()
    {
        var terminal = await RunAndQuit(new VirtualTerminal(W, 6), Viewport.Inline(2), new ImageModel(null));

        // The root takes the viewport's whole width, so the image scales to fill it.
        Assert.All(Rows(terminal)[..2], row => Assert.Equal(new string('▀', W), row));
    }

    [Fact]
    public async Task An_image_that_would_use_Kitty_draws_nothing()
    {
        // Kitty places images at absolute screen positions, which an inline viewport
        // does not know, so its raw output is skipped; the docs tell apps to pass
        // capabilities without Kitty when inline.
        var terminal = await RunAndQuit(
            new VirtualTerminal(W, 6), Viewport.Inline(2), new ImageModel(Terminal.TerminalCapabilities.WithKitty));

        Assert.Equal(["", ""], Rows(terminal)[..2]);
    }
}
