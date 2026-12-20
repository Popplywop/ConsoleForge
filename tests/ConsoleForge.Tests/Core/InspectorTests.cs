using System.Collections.Concurrent;
using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Testing;
using ConsoleForge.Widgets;

namespace ConsoleForge.Tests.Core;

/// <summary>
/// The inspector overlay: on only when <c>CONSOLEFORGE_INSPECT=1</c> at <c>App.Run</c>, toggled
/// by F12, and read-only — it draws and logs, and the app never hears of it.
/// </summary>
public class InspectorTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private sealed record ThingHappenedMsg : IMsg;

    private sealed record Model(ConcurrentQueue<IMsg> Seen, int Count = 0, string Name = "") : IModel
    {
        public ICmd? Init() => null;

        public Step Update(IMsg msg)
        {
            Seen.Enqueue(msg);
            return msg switch
            {
                KeyMsg { Character: 'q' } => (this, Cmd.Quit()),
                KeyMsg { Character: 'p' } => (this with { Count = Count + 1 }, null),
                ThingHappenedMsg => (this with { Name = Name + "x", Count = Count + 1 }, null),
                _ => (this, null),
            };
        }

        public IWidget View() => new Container(Axis.Vertical,
        [
            new TextBlock($"count {Count}"),
            new Checkbox { FocusKey = "agree" },
        ]);
    }

    private static KeyMsg F12 => new(ConsoleKey.F12, null);
    private static KeyMsg Key(char c) => new(ConsoleKey.A, c);

    private static Func<string, string?> Env(string? inspect)
        => name => name == "CONSOLEFORGE_INSPECT" ? inspect : null;

    /// <summary>Inject <paramref name="key"/> and wait for the frame it causes.</summary>
    private static async Task Press(VirtualTerminal terminal, KeyMsg key)
    {
        var next = terminal.FramesFlushed + 1;
        terminal.EnqueueKey(key);
        await terminal.WaitForFrames(next).WaitAsync(Patience, TestContext.Current.CancellationToken);
    }

    private static async Task Finish(VirtualTerminal terminal, Task run)
    {
        terminal.EnqueueKey(Key('q'));
        await run.WaitAsync(Patience, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task EnvUnset_F12ReachesUpdate_AndNoOverlayIsDrawn()
    {
        var seen = new ConcurrentQueue<IMsg>();
        var terminal = new VirtualTerminal(80, 24);
        var run = App.RunWithEnvironment(new Model(seen), terminal, Env(null));
        await terminal.WaitForFrames(1);

        await Press(terminal, Key('p')); // a frame to wait on after F12
        terminal.EnqueueKey(F12);
        await Press(terminal, Key('p'));
        await Finish(terminal, run);

        Assert.Contains(seen.OfType<KeyMsg>(), k => k.Key == ConsoleKey.F12);
        Assert.DoesNotContain("inspector", terminal.ScreenContent);
        Assert.DoesNotContain("Checkbox", terminal.ScreenContent);
    }

    [Fact]
    public async Task EnvNotOne_LeavesTheInspectorOff()
    {
        var seen = new ConcurrentQueue<IMsg>();
        var terminal = new VirtualTerminal(80, 24);
        var run = App.RunWithEnvironment(new Model(seen), terminal, Env("0"));
        await terminal.WaitForFrames(1);

        terminal.EnqueueKey(F12);
        await Press(terminal, Key('p'));
        await Finish(terminal, run);

        Assert.Contains(seen.OfType<KeyMsg>(), k => k.Key == ConsoleKey.F12);
    }

    [Fact]
    public async Task Enabled_F12TogglesTheOverlay_ShowingWidgetTypesSizesAndFocusKeys()
    {
        var terminal = new VirtualTerminal(80, 24);
        var run = App.RunWithEnvironment(new Model([]), terminal, Env("1"));
        await terminal.WaitForFrames(1);
        Assert.DoesNotContain("inspector", terminal.ScreenContent); // off until asked for

        await Press(terminal, F12);
        var on = terminal.ScreenContent;
        Assert.Contains("Checkbox", on);
        Assert.Contains("#agree", on);
        Assert.Contains("TextBlock", on);
        Assert.Contains("80x", on);
        Assert.Contains("inspector", on);

        await Press(terminal, F12);
        var off = terminal.ScreenContent;
        Assert.DoesNotContain("Checkbox", off);
        Assert.DoesNotContain("inspector", off);
        Assert.Contains("count 0", off); // the app's own frame is back untouched

        await Finish(terminal, run);
    }

    [Fact]
    public async Task Enabled_TheLogShowsMessageTypesAndTheChangedProperties()
    {
        var terminal = new VirtualTerminal(100, 24);
        var run = App.RunWithEnvironment(new Model([]), terminal, Env("1"));
        await terminal.WaitForFrames(1);
        await Press(terminal, F12);

        await Press(terminal, Key('p'));
        Assert.Contains("KeyMsg: Count", terminal.ScreenContent);
        Assert.DoesNotContain("Count, Name", terminal.ScreenContent);

        await Press(terminal, Key('z')); // changes nothing
        Assert.Contains("KeyMsg: (no change)", terminal.ScreenContent);

        await Finish(terminal, run);
    }

    [Fact]
    public void ALogEntry_NamesEveryPropertyAMessageChanged()
    {
        var inspector = new Inspector();
        var seen = new ConcurrentQueue<IMsg>();
        var before = new Model(seen);
        var after = before with { Name = "x", Count = 1 };

        inspector.Record(new ThingHappenedMsg(), before, after);

        var entry = Assert.Single(inspector.Entries());
        Assert.Equal("ThingHappenedMsg", entry.Message);
        Assert.Equal(["Count", "Name"], entry.Changed.Order());
    }

    [Fact]
    public void TheLog_KeepsOnlyTheLastTen()
    {
        var inspector = new Inspector();
        var m = new Model([]);
        for (int i = 0; i < 25; i++) inspector.Record(new ThingHappenedMsg(), m, m);

        var entries = inspector.Entries();
        Assert.Equal(Inspector.LogSize, entries.Length);
        Assert.Equal(25, entries[^1].Number);
        Assert.Equal(16, entries[0].Number);
    }

    [Fact]
    public async Task Enabled_UpdateNeverSeesF12()
    {
        var seen = new ConcurrentQueue<IMsg>();
        var terminal = new VirtualTerminal(80, 24);
        var run = App.RunWithEnvironment(new Model(seen), terminal, Env("1"));
        await terminal.WaitForFrames(1);

        await Press(terminal, F12);
        await Press(terminal, F12);
        await Press(terminal, Key('p'));
        await Finish(terminal, run);

        Assert.DoesNotContain(seen.OfType<KeyMsg>(), k => k.Key == ConsoleKey.F12);
        Assert.Contains(seen.OfType<KeyMsg>(), k => k.Character == 'p');
    }

    [Fact]
    public async Task Enabled_ModifiedF12StillReachesTheApp()
    {
        var seen = new ConcurrentQueue<IMsg>();
        var terminal = new VirtualTerminal(80, 24);
        var run = App.RunWithEnvironment(new Model(seen), terminal, Env("1"));
        await terminal.WaitForFrames(1);

        terminal.EnqueueKey(new KeyMsg(ConsoleKey.F12, null, Ctrl: true));
        await Press(terminal, Key('p'));
        await Finish(terminal, run);

        Assert.Contains(seen.OfType<KeyMsg>(), k => k.Key == ConsoleKey.F12 && k.Ctrl);
    }

    [Fact]
    public async Task WidgetsSharingACorner_GetOneLabel_NamingTheInnermost()
    {
        // The Container and its first TextBlock both start at (0,0); two labels written there
        // left the longer one's tail showing after the shorter one.
        var terminal = new VirtualTerminal(80, 24);
        var run = App.RunWithEnvironment(new Model([]), terminal, Env("1"));
        await terminal.WaitForFrames(1);

        await Press(terminal, F12);
        var top = terminal.ScreenContent.Split('\n')[0];
        await Finish(terminal, run);

        Assert.StartsWith("┌TextBlock 80x1 (+1)", top);
        Assert.DoesNotContain("Container", top);
    }
}
