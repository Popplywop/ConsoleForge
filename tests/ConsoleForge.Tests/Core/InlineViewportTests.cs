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
        VirtualTerminal terminal, Viewport viewport, Model? model = null, Func<VirtualTerminal, Task>? whileRunning = null)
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
}
