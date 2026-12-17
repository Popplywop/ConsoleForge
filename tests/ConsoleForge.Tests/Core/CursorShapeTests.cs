using System.Collections.Concurrent;
using System.Diagnostics;
using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Terminal;
using ConsoleForge.Testing;
using ConsoleForge.Widgets;
using Shape = ConsoleForge.Layout.CursorShape;

namespace ConsoleForge.Tests.Core;

/// <summary>
/// The cursor's shape: what <see cref="Renderer"/> sends and when, and that the terminal's
/// own default comes back on every path that gives the terminal back.
/// </summary>
public class CursorShapeTests
{
    /// <summary>Places the cursor as told. Counts renders, so a test can see a cache hit.</summary>
    private sealed class Placed(CursorDescriptor cursor) : IWidget
    {
        public int Renders;
        public Style Style => Style.Default;
        public SizeConstraint Width => SizeConstraint.Flex(1);
        public SizeConstraint Height => SizeConstraint.Flex(1);

        public void Render(IRenderContext ctx)
        {
            Renders++;
            ctx.SetCursorDescriptor(cursor);
        }
    }

    private static CursorDescriptor At(Shape shape, bool blink = false, bool visible = true) =>
        new(visible, 0, 0) { Shape = shape, Blink = blink };

    private static ViewDescriptor Frame(Renderer renderer, IWidget root, VirtualTerminal terminal)
    {
        var view = renderer.Render(root, 10, 2, Theme.Dark, ColorProfile.TrueColor);
        renderer.Flush(terminal);
        return view;
    }

    // ── The descriptor ────────────────────────────────────────────────────────

    [Fact]
    public void A_descriptor_is_the_terminals_default_unless_told_otherwise()
    {
        var cursor = new CursorDescriptor(true, 3, 4);
        Assert.Equal(Shape.Default, cursor.Shape);
        Assert.False(cursor.Blink);

        var (visible, col, row) = cursor; // deconstruction is still three values
        Assert.True(visible);
        Assert.Equal((3, 4), (col, row));
    }

    [Fact]
    public void The_shape_reaches_the_view_descriptor()
    {
        var view = new Renderer().Render(new Placed(At(Shape.Bar, blink: true)), 10, 2, Theme.Dark, ColorProfile.TrueColor);

        Assert.Equal(Shape.Bar, view.Cursor.Shape);
        Assert.True(view.Cursor.Blink);
    }

    // ── What Renderer sends ───────────────────────────────────────────────────

    [Theory]
    [InlineData(Shape.Block, true)]
    [InlineData(Shape.Block, false)]
    [InlineData(Shape.Underline, true)]
    [InlineData(Shape.Underline, false)]
    [InlineData(Shape.Bar, true)]
    [InlineData(Shape.Bar, false)]
    public void A_visible_cursor_with_a_shape_sets_it(Shape shape, bool blink)
    {
        var terminal = new VirtualTerminal(10, 2);

        Frame(new Renderer(), new Placed(At(shape, blink)), terminal);

        Assert.Equal([(shape, blink)], terminal.CursorShapeCalls);
    }

    [Fact]
    public void An_unchanged_shape_is_not_sent_again()
    {
        var terminal = new VirtualTerminal(10, 2);
        var renderer = new Renderer();
        var root = new Placed(At(Shape.Bar));

        Frame(renderer, root, terminal);
        Frame(renderer, root, terminal);
        Frame(renderer, root, terminal);

        Assert.Single(terminal.CursorShapeCalls);
    }

    [Fact]
    public void A_frame_where_only_the_shape_changed_reaches_the_terminal()
    {
        var terminal = new VirtualTerminal(10, 2);
        var renderer = new Renderer();

        Frame(renderer, new Placed(At(Shape.Bar)), terminal);
        Frame(renderer, new Placed(At(Shape.Block)), terminal);
        Frame(renderer, new Placed(At(Shape.Block, blink: true)), terminal);

        Assert.Equal([(Shape.Bar, false), (Shape.Block, false), (Shape.Block, true)], terminal.CursorShapeCalls);
    }

    [Fact]
    public void Blink_means_nothing_with_the_default_shape()
    {
        var terminal = new VirtualTerminal(10, 2);
        var renderer = new Renderer();

        Frame(renderer, new Placed(At(Shape.Default, blink: true)), terminal);
        Frame(renderer, new Placed(At(Shape.Default, blink: false)), terminal);

        Assert.Empty(terminal.CursorShapeCalls);
    }

    [Fact]
    public void An_app_that_never_sets_a_shape_sends_none()
    {
        var terminal = new VirtualTerminal(10, 2);
        var renderer = new Renderer();

        Frame(renderer, new Placed(At(Shape.Default)), terminal);
        Frame(renderer, new TextBlock("no cursor"), terminal);
        renderer.ResetCursorShape(terminal);

        Assert.Empty(terminal.CursorShapeCalls);
    }

    [Fact]
    public void A_hidden_cursor_changes_nothing()
    {
        var terminal = new VirtualTerminal(10, 2);
        var renderer = new Renderer();

        Frame(renderer, new Placed(At(Shape.Bar)), terminal);
        Frame(renderer, new Placed(At(Shape.Block, visible: false)), terminal);
        Frame(renderer, new TextBlock("no cursor"), terminal);
        Frame(renderer, new Placed(At(Shape.Bar)), terminal);

        Assert.Equal([(Shape.Bar, false)], terminal.CursorShapeCalls);
        Assert.Equal(Testing.CursorShape.Bar, terminal.Snapshot().CursorShape);
    }

    [Fact]
    public void Going_back_to_the_default_shape_restores_it()
    {
        var terminal = new VirtualTerminal(10, 2);
        var renderer = new Renderer();

        Frame(renderer, new Placed(At(Shape.Bar)), terminal);
        Frame(renderer, new Placed(At(Shape.Default)), terminal);

        Assert.Equal([(Shape.Bar, false), (Shape.Default, false)], terminal.CursorShapeCalls);
    }

    [Fact]
    public void ResetCursorShape_restores_the_default_once_and_only_if_one_was_set()
    {
        var terminal = new VirtualTerminal(10, 2);
        var renderer = new Renderer();
        Frame(renderer, new Placed(At(Shape.Underline)), terminal);

        renderer.ResetCursorShape(terminal);
        renderer.ResetCursorShape(terminal);

        Assert.Equal([(Shape.Underline, false), (Shape.Default, false)], terminal.CursorShapeCalls);
    }

    [Fact]
    public void The_shape_goes_out_inside_the_synchronized_update_and_before_the_cursor_shows()
    {
        var calls = new List<string>();
        var terminal = new Recording(calls);
        var renderer = new Renderer();
        renderer.Render(new Placed(At(Shape.Bar)), 10, 2, Theme.Dark, ColorProfile.TrueColor);

        renderer.Flush(terminal);

        int begin = calls.IndexOf("Begin"), shape = calls.IndexOf("Shape:Bar"), show = calls.LastIndexOf("Visible:True"), end = calls.IndexOf("End");
        Assert.True(begin < shape && shape < show && show < end, string.Join(", ", calls));
    }

    [Fact]
    public void Inline_the_shape_is_set_too()
    {
        var terminal = new VirtualTerminal(10, 4);
        var renderer = new Renderer();
        renderer.UseInlineViewport(sizeToContent: false);

        Frame(renderer, new Placed(At(Shape.Bar)), terminal);

        Assert.Equal([(Shape.Bar, false)], terminal.CursorShapeCalls);
    }

    // ── Sub-contexts and the widget cache ─────────────────────────────────────

    [Fact]
    public void A_shape_survives_a_sub_context()
    {
        var placed = new Placed(new CursorDescriptor(true, 4, 0) { Shape = Shape.Underline, Blink = true });
        var root = new Container(Axis.Horizontal, [new TextBlock("ab") { Width = SizeConstraint.Fixed(3) }, placed]);

        var view = new Renderer().Render(root, 10, 2, Theme.Dark, ColorProfile.TrueColor);

        Assert.Equal(1, placed.Renders);
        Assert.Equal(Shape.Underline, view.Cursor.Shape);
        Assert.True(view.Cursor.Blink);
    }

    [Fact]
    public void A_cursor_replayed_from_the_widget_cache_keeps_its_shape()
    {
        var placed = new Placed(new CursorDescriptor(true, 1, 1) { Shape = Shape.Bar, Blink = true });
        IWidget root = new Container(Axis.Vertical, [new BorderBox("box", placed)]);
        var renderer = new Renderer();

        renderer.Render(root, 10, 4, Theme.Dark, ColorProfile.TrueColor);
        var second = renderer.Render(root, 10, 4, Theme.Dark, ColorProfile.TrueColor);

        Assert.Equal(1, placed.Renders); // the second frame came from the cache
        Assert.Equal(Shape.Bar, second.Cursor.Shape);
        Assert.True(second.Cursor.Blink);
    }

    // ── Giving the terminal back ──────────────────────────────────────────────

    private sealed record Model(Shape Shape, bool Throw = false, string Label = "app") : IModel
    {
        public ICmd? Init() => null;

        public (IModel Model, ICmd? Cmd) Update(IMsg msg) => msg switch
        {
            KeyMsg { Key: ConsoleKey.Q } => (this, Cmd.Quit()),
            KeyMsg { Key: ConsoleKey.X } when Throw => throw new InvalidOperationException("boom"),
            KeyMsg { Key: ConsoleKey.E } => (this, Cmd.Exec(new ProcessStartInfo("editor"), _ => new RedrawMsg())),
            KeyMsg { Key: ConsoleKey.S } => (this, Cmd.Suspend()),
            KeyMsg { Key: ConsoleKey.B } => (this with { Shape = Shape.Block }, null),
            RedrawMsg or ResumeMsg => (this with { Label = "back" }, null),
            _ => (this, null),
        };

        public IWidget View() => new Container(Axis.Vertical,
            [new TextBlock(Label) { Height = SizeConstraint.Fixed(1) }, new Placed(new CursorDescriptor(true, 0, 1) { Shape = Shape })]);
    }

    private static async Task Within(Task task) =>
        await task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

    [Fact]
    public async Task Normal_exit_restores_the_default()
    {
        var terminal = new VirtualTerminal(20, 4);
        var run = App.Run(new Model(Shape.Bar), terminal);
        await terminal.WaitForFrames(1);

        terminal.EnqueueKey(new KeyMsg(ConsoleKey.Q, 'q'));
        await Within(run);

        Assert.Equal([(Shape.Bar, false), (Shape.Default, false)], terminal.CursorShapeCalls);
    }

    [Fact]
    public async Task An_app_that_never_sets_a_shape_sends_none_even_on_exit()
    {
        var terminal = new VirtualTerminal(20, 4);
        var run = App.Run(new Model(Shape.Default), terminal);
        await terminal.WaitForFrames(1);

        terminal.EnqueueKey(new KeyMsg(ConsoleKey.Q, 'q'));
        await Within(run);

        Assert.Empty(terminal.CursorShapeCalls);
    }

    [Fact]
    public async Task Exit_after_an_exception_restores_the_default()
    {
        var terminal = new VirtualTerminal(20, 4);
        var run = App.Run(new Model(Shape.Bar, Throw: true), terminal);
        await terminal.WaitForFrames(1);

        terminal.EnqueueKey(new KeyMsg(ConsoleKey.X, 'x'));
        await Assert.ThrowsAsync<InvalidOperationException>(() => run.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));

        Assert.Equal((Shape.Default, false), terminal.CursorShapeCalls[^1]);
    }

    [Fact]
    public async Task Exec_restores_the_default_for_the_child_and_sends_the_shape_again_after()
    {
        var terminal = new VirtualTerminal(20, 4);
        Testing.CursorShape? during = null;
        var run = App.RunWithJobControl(new Model(Shape.Bar), terminal, runProcess: _ =>
        {
            during = terminal.Snapshot().CursorShape;
            return new ExecResult(0, null);
        });
        await terminal.WaitForFrames(1);

        var redrawn = terminal.WaitForWrite(w => w.Contains("back", StringComparison.Ordinal));
        terminal.EnqueueKey(new KeyMsg(ConsoleKey.E, 'e'));
        await Within(redrawn);

        terminal.EnqueueKey(new KeyMsg(ConsoleKey.Q, 'q'));
        await Within(run); // the redraw's shape is sent after its first write, so look once it is over

        Assert.Equal(Testing.CursorShape.Block, during); // the virtual screen's default
        Assert.Equal([(Shape.Bar, false), (Shape.Default, false), (Shape.Bar, false), (Shape.Default, false)], terminal.CursorShapeCalls);
    }

    [Fact]
    public async Task Suspend_restores_the_default_while_stopped_and_sends_the_shape_again_after()
    {
        var terminal = new VirtualTerminal(20, 4);
        int calls = -1;
        var run = App.RunWithJobControl(new Model(Shape.Underline), terminal, stopProcess: () =>
        {
            calls = terminal.CursorShapeCalls.Count;
            return true;
        });
        await terminal.WaitForFrames(1);

        var redrawn = terminal.WaitForWrite(w => w.Contains("back", StringComparison.Ordinal));
        terminal.EnqueueKey(new KeyMsg(ConsoleKey.S, 's'));
        await Within(redrawn);

        terminal.EnqueueKey(new KeyMsg(ConsoleKey.Q, 'q'));
        await Within(run); // the redraw's shape is sent after its first write, so look once it is over

        Assert.Equal(2, calls); // Underline, then the default, before the process stopped
        Assert.Equal(
            [(Shape.Underline, false), (Shape.Default, false), (Shape.Underline, false), (Shape.Default, false)],
            terminal.CursorShapeCalls);
    }

    // ── Recording terminal for ordering ───────────────────────────────────────

    private sealed class Recording(List<string> calls) : ITerminal
    {
        public int Width => 10;
        public int Height => 2;
        public void Write(string ansiText) => calls.Add("Write");
        public void Clear() { }
        public void Flush() { }
        public void SetCursorVisible(bool visible) => calls.Add($"Visible:{visible}");
        public void SetCursorPosition(int col, int row) { }
        public void SetCursorShape(Shape shape, bool blink) => calls.Add($"Shape:{shape}");
        public void SetTitle(string title) { }
        public void EnterAlternateScreen() { }
        public void ExitAlternateScreen() { }
        public void EnterRawMode() { }
        public void ExitRawMode() { }
        public void EnableMouse(MouseMode mode = MouseMode.ButtonEvents) { }
        public void DisableMouse() { }
        public void BeginSynchronizedUpdate() => calls.Add("Begin");
        public void EndSynchronizedUpdate() => calls.Add("End");
        public IObservable<InputEvent> Input => System.Reactive.Linq.Observable.Never<InputEvent>();
#pragma warning disable CS0067
        public event EventHandler<TerminalResizedEventArgs>? Resized;
#pragma warning restore CS0067
        public void Dispose() { }
    }
}
