using System.Collections.Concurrent;
using ConsoleForge.Core;
using ConsoleForge.Gallery;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Terminal;
using ConsoleForge.Widgets;

namespace ConsoleForge.Testing.Ghostty;

/// <summary>
/// Synchronized output (mode 2026) against libghostty-vt: its real answer to the DECRQM
/// query turns wrapping on, a wrapped frame is held until its end, and no frame leaves the
/// mode set.
/// </summary>
public sealed class SynchronizedOutputTests
{
    private const int Mode = 2026;
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Enters raw mode, hands ghostty's answers to the terminal's input, and waits until
    /// they have been read: a key sent after them comes out only once they have.
    /// </summary>
    private static string Answered(GhosttyTerminal terminal)
    {
        var events = new BlockingCollection<InputEvent>();
        using var _ = terminal.Input.Subscribe(events.Add);
        terminal.EnterRawMode();
        string replies = terminal.DeliverReplies();
        terminal.SendInput("q");

        Assert.True(events.TryTake(out var ev, (int)Patience.TotalMilliseconds, TestContext.Current.CancellationToken), "no input event arrived");
        Assert.Equal(new KeyMsg(ConsoleKey.Q, 'q'), Assert.IsType<KeyInputEvent>(ev).Key);
        return replies;
    }

    [GhosttyFact]
    public void Ghostty_answers_the_query_and_holds_a_wrapped_frame_until_its_end()
    {
        using var terminal = new GhosttyTerminal(40, 6);

        // Reset: ghostty knows the mode and has not been asked to hold anything.
        Assert.Equal("\x1b[?2026;2$y", Answered(terminal));

        terminal.BeginSynchronizedUpdate();
        terminal.Write("held");
        terminal.Flush();
        Assert.True(terminal.Screen.GetMode(Mode), "a begun frame should hold the screen");

        terminal.EndSynchronizedUpdate();
        terminal.Flush();
        Assert.False(terminal.Screen.GetMode(Mode));
        Assert.StartsWith("held", terminal.Lines[0]);
    }

    [GhosttyFact]
    public void A_wrapped_frame_draws_what_VirtualTerminal_expects()
    {
        using var actual = new GhosttyTerminal(100, 30, graphemeClustering: true);
        Answered(actual);
        var expected = new VirtualTerminal(100, 30);

        foreach (ITerminal terminal in new ITerminal[] { expected, actual })
        {
            var renderer = new Renderer();
            renderer.Render(GalleryModel.Initial().View(), 100, 30, Theme.Dark, ColorProfile.TrueColor);
            renderer.Flush(terminal);
        }

        Assert.False(actual.Screen.GetMode(Mode));
        Assert.Equal(1, expected.SynchronizedUpdatesBegun);
        Assert.Equal(1, expected.SynchronizedUpdatesEnded);
        var diffs = expected.Snapshot().WithLinksAsPresence().Diff(actual.Snapshot());
        Assert.True(diffs.Count == 0, string.Join("\n", diffs));
    }

    private sealed record Counter(int Count) : IModel
    {
        public ICmd? Init() => null;

        public Step Update(IMsg msg) => msg switch
        {
            KeyMsg { Key: ConsoleKey.Q } => (this, Cmd.Quit()),
            KeyMsg { Key: ConsoleKey.N } => (this with { Count = Count + 1 }, null),
            _ => (this, null),
        };

        public IWidget View() => new BorderBox("App", new TextBlock($"count {Count}"));
    }

    [GhosttyFact]
    public async Task An_app_run_never_leaves_the_mode_set()
    {
        var terminal = new GhosttyTerminal(40, 8) { AutoDeliverReplies = true };

        var run = App.Run(new Counter(0), terminal, Theme.Dark);
        await terminal.WaitForFrames(1).WaitAsync(Patience, TestContext.Current.CancellationToken);

        // Typed after the query's answer, so these frames are drawn wrapped.
        for (int i = 1; i <= 3; i++)
        {
            int frames = terminal.FramesFlushed;
            terminal.SendInput("n");
            await terminal.WaitForFrames(frames + 1).WaitAsync(Patience, TestContext.Current.CancellationToken);
            Assert.True(terminal.Inner.SynchronizedOutputSupported, "ghostty's answer did not turn wrapping on");
            Assert.False(terminal.Screen.GetMode(Mode), $"mode 2026 still set after frame {frames + 1}");
            Assert.Contains($"count {i}", terminal.ScreenContent);
        }

        terminal.SendInput("q");
        await run.WaitAsync(Patience, TestContext.Current.CancellationToken);
        terminal.Dispose();
        Assert.False(terminal.Screen.GetMode(Mode));
    }
}
