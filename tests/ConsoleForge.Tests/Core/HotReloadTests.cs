using System.Collections.Concurrent;
using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Testing;
using ConsoleForge.Widgets;
using Microsoft.Extensions.Time.Testing;

namespace ConsoleForge.Tests.Core;

/// <summary>
/// The <c>MetadataUpdateHandler</c> behind <c>dotnet watch</c>: after an edit is applied, every
/// running app redraws with the model it has. The tests call the handler's method the way the
/// runtime does after a delta.
/// <para>
/// The handler redraws every running app in the process, not just a test's own, so these run
/// apart from every other test: a forced full frame in another test's app breaks what that
/// test counts, such as image uploads.
/// </para>
/// </summary>
[Collection(HotReloadCollection.Name)]
public class HotReloadTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private sealed record Model(ConcurrentQueue<IMsg> Seen) : IModel
    {
        public ICmd? Init() => null;

        public Step Update(IMsg msg)
        {
            Seen.Enqueue(msg);
            return msg is KeyMsg { Key: ConsoleKey.Q } ? (this, Cmd.Quit()) : (this, null);
        }

        public IWidget View() => new TextBlock("hello reload");
    }

    private static int WritesContaining(VirtualTerminal t, string text) =>
        t.WriteHistory.Count(w => w.Contains(text));

    [Fact]
    public async Task UpdateApplication_DrawsAFullFrame_WithTheSameModel()
    {
        var seen = new ConcurrentQueue<IMsg>();
        var terminal = new VirtualTerminal(30, 4);
        var run = App.Run(new Model(seen), terminal, Theme.Dark);
        await terminal.WaitForFrames(1);
        var frames = terminal.FramesFlushed;
        var drawn = WritesContaining(terminal, "hello reload");

        HotReload.UpdateApplication(null);
        await terminal.WaitForFrames(frames + 1);

        // A diff against an unchanged frame would write nothing; the text again means a full redraw.
        Assert.True(WritesContaining(terminal, "hello reload") > drawn, "the frame was not redrawn in full");
        Assert.Contains("hello reload", terminal.ScreenContent);

        terminal.EnqueueKey(new KeyMsg(ConsoleKey.Q, 'q'));
        await run.WaitAsync(Patience, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task UpdateApplication_RedrawsAgain_AfterDotnetWatchHasPrintedItsLine()
    {
        // dotnet watch writes "changes applied" to the terminal just after the delta, which
        // scrolls the frame drawn for it; the second redraw puts the frame back.
        var time = new FakeTimeProvider();
        var terminal = new VirtualTerminal(30, 4);
        var run = App.Run(new Model(new ConcurrentQueue<IMsg>()), terminal, Theme.Dark, timeProvider: time);
        await terminal.WaitForFrames(1);

        HotReload.UpdateApplication(null);
        var frames = terminal.FramesFlushed;
        await terminal.WaitForFrames(frames);
        var drawn = WritesContaining(terminal, "hello reload");

        time.Advance(App.HotReloadSettle);
        await terminal.WaitForFrames(terminal.FramesFlushed + 1);
        Assert.True(WritesContaining(terminal, "hello reload") > drawn, "no second full redraw after the settle time");

        terminal.EnqueueKey(new KeyMsg(ConsoleKey.Q, 'q'));
        await run.WaitAsync(Patience, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task UpdateApplication_NeverReachesTheModelsUpdate()
    {
        var seen = new ConcurrentQueue<IMsg>();
        var terminal = new VirtualTerminal(30, 4);
        var run = App.Run(new Model(seen), terminal, Theme.Dark);
        await terminal.WaitForFrames(1);
        var frames = terminal.FramesFlushed;

        HotReload.ClearCache(null);
        HotReload.UpdateApplication(null);
        await terminal.WaitForFrames(frames + 1);

        terminal.EnqueueKey(new KeyMsg(ConsoleKey.Q, 'q'));
        await run.WaitAsync(Patience, TestContext.Current.CancellationToken);

        // Only the framework's start-up resize and our key: nothing from the reload.
        Assert.All(seen, m => Assert.True(m is KeyMsg or WindowResizeMsg, $"model saw {m.GetType().Name}"));
    }

    [Fact]
    public void UpdateApplication_WithNoAppRunning_DoesNothing() =>
        HotReload.UpdateApplication([typeof(HotReloadTests)]);

    [Fact]
    public async Task UpdateApplication_AfterTheAppExited_DrawsNothing()
    {
        var terminal = new VirtualTerminal(30, 4);
        var run = App.Run(new Model(new ConcurrentQueue<IMsg>()), terminal, Theme.Dark);
        await terminal.WaitForFrames(1);
        terminal.EnqueueKey(new KeyMsg(ConsoleKey.Q, 'q'));
        await run.WaitAsync(Patience, TestContext.Current.CancellationToken);
        var writes = terminal.WriteHistory.Count;

        HotReload.UpdateApplication(null);
        // A frame the call could have caused would need the loop; give the thread pool a turn.
        await Task.Yield();

        Assert.Equal(writes, terminal.WriteHistory.Count);
    }
}

/// <summary>Defines the collection xUnit runs by itself, apart from every other test.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class HotReloadCollection
{
    /// <summary>The collection's name.</summary>
    public const string Name = "Hot reload";
}
