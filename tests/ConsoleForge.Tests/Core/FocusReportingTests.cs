using System.Collections.Concurrent;
using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Terminal;
using ConsoleForge.Testing;
using ConsoleForge.Widgets;

namespace ConsoleForge.Tests.Core;

public class FocusReportingTests
{
    private sealed record FocusModel(ConcurrentQueue<bool> Changes) : IModel
    {
        public ICmd? Init() => null;

        public (IModel Model, ICmd? Cmd) Update(IMsg msg)
        {
            switch (msg)
            {
                case TerminalFocusChangedMsg f:
                    Changes.Enqueue(f.Focused);
                    return (this with { }, null);
                case KeyMsg { Key: ConsoleKey.Q }:
                    return (this, Cmd.Quit());
                default:
                    return (this, null);
            }
        }

        public IWidget View() => new TextBlock("focus");
    }

    private static readonly KeyMsg Q = new(ConsoleKey.Q, 'q');

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Reporting_IsOn_OnlyWhenAsked_AndOffAfterExit(bool inline)
    {
        var terminal = new VirtualTerminal(20, 4);
        var viewport = inline ? Viewport.Inline(2) : null;
        var run = App.Run(new FocusModel(new()), terminal, Theme.Dark, enableFocusReporting: true, viewport: viewport);

        await terminal.WaitForFrames(1);
        Assert.True(terminal.Snapshot().Modes[1004]);

        terminal.EnqueueKey(Q);
        await run;
        Assert.False(terminal.Snapshot().Modes[1004]);
    }

    [Fact]
    public async Task Reporting_IsOffByDefault()
    {
        var terminal = new VirtualTerminal(20, 4);
        var run = App.Run(new FocusModel(new()), terminal, Theme.Dark);

        await terminal.WaitForFrames(1);
        Assert.False(terminal.Snapshot().Modes[1004]);

        terminal.EnqueueKey(Q);
        await run;
    }

    [Fact]
    public async Task Focus_ReachesUpdate()
    {
        var changes = new ConcurrentQueue<bool>();
        var terminal = new VirtualTerminal(20, 4);
        var run = App.Run(new FocusModel(changes), terminal, Theme.Dark, enableFocusReporting: true);
        await terminal.WaitForFrames(1);

        terminal.EnqueueInput(new FocusInputEvent(new TerminalFocusChangedMsg(false)));
        terminal.EnqueueInput(new FocusInputEvent(new TerminalFocusChangedMsg(true)));
        terminal.EnqueueKey(Q);
        await run;

        Assert.Equal<bool>([false, true], [.. changes]);
    }

    [Fact]
    public async Task AReportNobodyAskedFor_IsDropped()
    {
        // A program that ran before this one may have left the mode on.
        var changes = new ConcurrentQueue<bool>();
        var terminal = new VirtualTerminal(20, 4);
        var run = App.Run(new FocusModel(changes), terminal, Theme.Dark);
        await terminal.WaitForFrames(1);

        terminal.EnqueueInput(new FocusInputEvent(new TerminalFocusChangedMsg(false)));
        terminal.EnqueueKey(Q);
        await run;

        Assert.Empty(changes);
    }

    [Fact]
    public async Task Focus_GoesThroughTheFilter()
    {
        var seen = new ConcurrentQueue<IMsg>();
        var terminal = new VirtualTerminal(20, 4);
        var run = App.Run(new FocusModel(new()), terminal, Theme.Dark, enableFocusReporting: true,
            filter: (_, m) => { seen.Enqueue(m); return m; });
        await terminal.WaitForFrames(1);

        terminal.EnqueueInput(new FocusInputEvent(new TerminalFocusChangedMsg(false)));
        terminal.EnqueueKey(Q);
        await run;

        Assert.Contains(new TerminalFocusChangedMsg(false), seen);
    }

    [Fact]
    public async Task Reporting_IsOffAfterAnUnhandledException()
    {
        var terminal = new VirtualTerminal(20, 4);
        var run = App.Run(new Throwing(), terminal, Theme.Dark, enableFocusReporting: true);
        await terminal.WaitForFrames(1);

        terminal.EnqueueKey(Q);
        await Assert.ThrowsAnyAsync<Exception>(() => run);

        Assert.False(terminal.Snapshot().Modes[1004]);
    }

    private sealed record Throwing : IModel
    {
        public ICmd? Init() => null;
        public (IModel Model, ICmd? Cmd) Update(IMsg msg) =>
            msg is KeyMsg ? throw new InvalidOperationException("boom") : (this, null);
        public IWidget View() => new TextBlock("x");
    }
}
