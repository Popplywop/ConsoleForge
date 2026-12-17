using System.Collections.Concurrent;
using System.IO.Pipes;
using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Terminal;
using ConsoleForge.Testing;
using ConsoleForge.Widgets;

namespace ConsoleForge.Tests.Core;

/// <summary>
/// <see cref="Cmd.Suspend"/>: the terminal is restored before the process stops, taken
/// back after it continues, and the model hears <see cref="ResumeMsg"/>.
/// </summary>
public class SuspendTests
{
    /// <summary>Ctrl+Z suspends; Q quits. Shows "back" once resumed.</summary>
    private sealed record Model(ConcurrentQueue<IMsg> Seen, int Resumes = 0, bool QuitOnZ = false) : IModel
    {
        public ICmd? Init() => null;

        public (IModel Model, ICmd? Cmd) Update(IMsg msg)
        {
            Seen.Enqueue(msg);
            return msg switch
            {
                KeyMsg { Key: ConsoleKey.Z, Ctrl: true } =>
                    (this, QuitOnZ ? Cmd.Sequence(Cmd.Suspend(), Cmd.Quit()) : Cmd.Suspend()),
                KeyMsg { Key: ConsoleKey.Q } => (this, Cmd.Quit()),
                ResumeMsg => (this with { Resumes = Resumes + 1 }, null),
                _ => (this, null),
            };
        }

        public IWidget View() => new TextBlock(Resumes == 0 ? "running" : "back") { Height = SizeConstraint.Fixed(1) };
    }

    private static readonly KeyMsg CtrlZ = new(ConsoleKey.Z, '\x1a', Ctrl: true);

    private static async Task Redrawn(Task redrawn, Task run)
    {
        await Task.WhenAny(redrawn, run).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        if (run.IsCompleted) await run; // rethrows what ended it
        await redrawn;
    }

    [Fact]
    public async Task The_terminal_is_restored_while_stopped_and_taken_back_after()
    {
        var terminal = new VirtualTerminal(20, 4);
        var seen = new ConcurrentQueue<IMsg>();
        ScreenSnapshot? stopped = null;
        bool rawWhileStopped = true;

        var run = App.RunWithJobControl(new Model(seen), terminal, stopProcess: () =>
        {
            stopped = terminal.Snapshot();
            rawWhileStopped = terminal.InRawMode;
            return true;
        }, enableBracketedPaste: true, enableFocusReporting: true);
        await terminal.WaitForFrames(1);

        var redrawn = terminal.WaitForWrite(w => w.Contains("back", StringComparison.Ordinal));
        terminal.EnqueueKey(CtrlZ);
        await Redrawn(redrawn, run);

        Assert.NotNull(stopped);
        Assert.False(rawWhileStopped);
        Assert.Equal(ScreenBuffer.Primary, stopped.ActiveScreen);
        Assert.True(stopped.Modes[25]);
        Assert.False(stopped.Modes[2004]);
        Assert.False(stopped.Modes[1004]);

        var after = terminal.Snapshot();
        Assert.True(terminal.InRawMode);
        Assert.Equal(ScreenBuffer.Alternate, after.ActiveScreen);
        Assert.False(after.Modes[25]);
        Assert.True(after.Modes[2004]);
        Assert.True(after.Modes[1004]);
        Assert.Single(seen.OfType<ResumeMsg>());

        terminal.EnqueueKey(new KeyMsg(ConsoleKey.Q, 'q'));
        await run;
    }

    [Fact]
    public async Task A_stop_that_fails_sends_no_ResumeMsg()
    {
        var terminal = new VirtualTerminal(20, 4);
        var seen = new ConcurrentQueue<IMsg>();
        int stops = 0;

        var run = App.RunWithJobControl(new Model(seen, QuitOnZ: true), terminal, stopProcess: () =>
        {
            Interlocked.Increment(ref stops);
            return false;
        });
        await terminal.WaitForFrames(1);
        terminal.EnqueueKey(CtrlZ);
        await run.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.Equal(1, stops);
        Assert.Empty(seen.OfType<ResumeMsg>());
        Assert.True(terminal.InRawMode); // taken back all the same
    }

    [Fact]
    public async Task On_host_streams_the_process_is_not_stopped()
    {
        using var input = new AnonymousPipeServerStream(PipeDirection.Out);
        using var reader = new AnonymousPipeClientStream(PipeDirection.In, input.ClientSafePipeHandle);
        using var terminal = new AnsiTerminal(new AnsiTerminalOptions
        {
            Output = Stream.Null,
            Input = reader,
            GetSize = () => new Size(20, 3),
        });
        var seen = new ConcurrentQueue<IMsg>();
        int stops = 0;

        var run = App.RunWithJobControl(new Model(seen, QuitOnZ: true), terminal, stopProcess: () =>
        {
            Interlocked.Increment(ref stops);
            return true;
        });
        input.Write([0x1a]); // Ctrl+Z
        input.Flush();
        await run.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.Equal(0, stops);
        Assert.Empty(seen.OfType<ResumeMsg>());
    }
}
