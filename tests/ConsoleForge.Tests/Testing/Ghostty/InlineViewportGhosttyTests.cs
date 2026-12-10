using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Widgets;
using ConsoleForge.Testing;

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

    /// <summary>As many rows as <see cref="Count"/>; N adds one, D drops one, Q quits.</summary>
    private sealed record Growing(int Count = 1) : IModel
    {
        public ICmd? Init() => null;

        public (IModel Model, ICmd? Cmd) Update(IMsg msg) => msg switch
        {
            KeyMsg { Key: ConsoleKey.Q } => (this, Cmd.Quit()),
            KeyMsg { Key: ConsoleKey.N } => (this with { Count = Count + 1 }, null),
            KeyMsg { Key: ConsoleKey.D } => (this with { Count = Count - 1 }, null),
            _ => (this, null),
        };

        public IWidget View() => new Container(Axis.Vertical,
            [.. Enumerable.Range(0, Count).Select(i => (IWidget)new TextBlock($"row {i}"))]);
    }

    private static async Task Press(GhosttyTerminal terminal, ConsoleKey key)
    {
        var frames = terminal.FramesFlushed;
        terminal.EnqueueKey(new KeyMsg(key, char.ToLowerInvariant((char)key)));
        await terminal.WaitForFrames(frames + 1);
    }

    [GhosttyFact]
    public async Task Sized_to_content_it_grows_past_the_bottom_and_shrinks_back()
    {
        var terminal = new GhosttyTerminal(W, 4);
        terminal.Write("a\r\nb\r\nc\r\n");
        terminal.Flush();

        var baseline = terminal.FramesFlushed;
        var run = App.Run(new Growing(), terminal, Theme.Dark, viewport: Viewport.Inline());
        await terminal.WaitForFrames(baseline + 1);
        Assert.Equal(["a", "b", "c", "row 0"], Rows(terminal));

        await Press(terminal, ConsoleKey.N);
        await Press(terminal, ConsoleKey.N);
        Assert.Equal(["c", "row 0", "row 1", "row 2"], Rows(terminal));

        await Press(terminal, ConsoleKey.D);
        Assert.Equal(["c", "row 0", "row 1", ""], Rows(terminal));

        terminal.EnqueueKey(new KeyMsg(ConsoleKey.Q, 'q'));
        await run;
        terminal.Dispose();

        Assert.Equal(["c", "row 0", "row 1", ""], Rows(terminal));
        Assert.Equal((3, 0), terminal.Screen.Cursor);
    }

    /// <summary>Three full-width rows, so narrowing re-wraps every one; N counts, Q quits.</summary>
    private sealed record Wide(int N = 0, bool WithInput = false) : IModel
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
            new TextBlock("first row of the frame") { Height = SizeConstraint.Fixed(1), Wrap = false },
            WithInput
                ? new TextInput { Value = "typed", CursorPosition = 5, HasFocus = true, Height = SizeConstraint.Fixed(1) }
                : new TextBlock("second row") { Height = SizeConstraint.Fixed(1) },
            new TextBlock($"count {N}") { Height = SizeConstraint.Fixed(1) },
        ]);
    }

    /// <summary>
    /// Resize, then wait for the screen to read <paramref name="expected"/>. Not for a frame
    /// count: one resize can draw twice (the frame timer at the new size, then the resize's
    /// own redraw), so a count can be met by a frame left over from the resize before.
    /// </summary>
    private static async Task Resize(GhosttyTerminal terminal, int width, int height, string expected)
    {
        terminal.SimulateResize(width, height);
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (string.Join("|", Rows(terminal)) != expected && DateTime.UtcNow < deadline)
            await Task.Delay(5, TestContext.Current.CancellationToken);
        Assert.Equal(expected, string.Join("|", Rows(terminal)));
    }

    [GhosttyFact]
    public async Task Narrowing_redraws_the_frame_once_where_the_rows_re_wrapped()
    {
        var terminal = new GhosttyTerminal(W, 10);
        terminal.Write("$ demo\r\n");
        terminal.Flush();

        var baseline = terminal.FramesFlushed;
        var run = App.Run(new Wide(), terminal, Theme.Dark, viewport: Viewport.Inline(3));
        await terminal.WaitForFrames(baseline + 1);

        await Resize(terminal, 12, 10, "$ demo|first row o…|second row|count 0||||||");
        await Resize(terminal, W, 10, "$ demo|first row of the frame|second row|count 0||||||");

        terminal.EnqueueKey(new KeyMsg(ConsoleKey.Q, 'q'));
        await run;
        terminal.Dispose();
        Assert.Equal((4, 0), terminal.Screen.Cursor);
    }

    [GhosttyFact]
    public async Task With_a_visible_cursor_narrowing_never_erases_the_prompt()
    {
        // The accepted cost of a visible cursor: rows above it re-wrapped, so the erase
        // starts below the frame's true top and stale rows stay above the new frame. What
        // it must not do is reach above the frame into the user's own output.
        var terminal = new GhosttyTerminal(W, 10);
        terminal.Write("$ demo\r\n");
        terminal.Flush();

        var baseline = terminal.FramesFlushed;
        var run = App.Run(new Wide(WithInput: true), terminal, Theme.Dark, viewport: Viewport.Inline(3));
        await terminal.WaitForFrames(baseline + 1);

        terminal.SimulateResize(12, 10);
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (!Rows(terminal).Contains("count 0") && DateTime.UtcNow < deadline)
            await Task.Delay(5, TestContext.Current.CancellationToken);
        var rows = Rows(terminal);
        Assert.Equal("$ demo", rows[0]);
        Assert.Equal("count 0", rows.Last(r => r.Length > 0));

        terminal.EnqueueKey(new KeyMsg(ConsoleKey.Q, 'q'));
        await run;
        terminal.Dispose();
    }

    /// <summary>P prints a numbered line, styled in part; Q quits.</summary>
    private sealed record Printer(int N = 0) : IModel
    {
        public ICmd? Init() => null;

        public (IModel Model, ICmd? Cmd) Update(IMsg msg) => msg switch
        {
            KeyMsg { Key: ConsoleKey.Q } => (this, Cmd.Quit()),
            KeyMsg { Key: ConsoleKey.P } => (this with { N = N + 1 },
                Cmd.Println(StyledText.Of(new StyledSpan("✓", Style.Default.Bold()), $" step {N}"))),
            _ => (this, null),
        };

        public IWidget View() => new Container(Axis.Vertical,
        [
            new TextBlock("[viewport]") { Height = SizeConstraint.Fixed(1) },
            new TextBlock($"done {N}") { Height = SizeConstraint.Fixed(1) },
        ]);
    }

    [GhosttyFact]
    public async Task Printed_lines_scroll_up_above_the_viewport()
    {
        var terminal = new GhosttyTerminal(W, 4);
        terminal.Write("$ build\r\n");
        terminal.Flush();

        var baseline = terminal.FramesFlushed;
        var run = App.Run(new Printer(), terminal, Theme.Dark, viewport: Viewport.Inline());
        await terminal.WaitForFrames(baseline + 1);

        for (int i = 0; i < 3; i++) await Press(terminal, ConsoleKey.P);
        Assert.Equal(["✓ step 1", "✓ step 2", "[viewport]", "done 3"], Rows(terminal));

        terminal.EnqueueKey(new KeyMsg(ConsoleKey.Q, 'q'));
        await run;
        terminal.Dispose();

        var screen = terminal.Snapshot();
        Assert.True(screen[0, 0].Style.Attributes.HasFlag(CellAttributes.Bold));
        Assert.False(screen[0, 2].Style.Attributes.HasFlag(CellAttributes.Bold));
        Assert.Equal(["✓ step 2", "[viewport]", "done 3", ""], Rows(terminal));
    }
}
