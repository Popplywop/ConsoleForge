using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Terminal;
using ConsoleForge.Testing;
using ConsoleForge.Widgets;

namespace ConsoleForge.Tests.Core;

/// <summary>
/// <see cref="Cmd.Exec"/>: the terminal goes back to how a child process expects it, the
/// child runs, and the app takes the terminal back and redraws.
/// </summary>
public class ExecTests
{
    private sealed record Exited(ExecResult Result) : IMsg;

    /// <summary>E runs "editor"; Q quits. Shows how the last process ended.</summary>
    private sealed record Model(
        ConcurrentQueue<ExecResult> Results, string FileName = "editor", bool QuitOnExit = false, string Label = "app") : IModel
    {
        public ICmd? Init() => null;

        public (IModel Model, ICmd? Cmd) Update(IMsg msg)
        {
            switch (msg)
            {
                case KeyMsg { Key: ConsoleKey.E }:
                    return (this, Cmd.Exec(new ProcessStartInfo(FileName), r => new Exited(r)));
                case KeyMsg { Key: ConsoleKey.Q }:
                    return (this, Cmd.Quit());
                case Exited e:
                    Results.Enqueue(e.Result);
                    return (this with { Label = $"exit:{e.Result.ExitCode?.ToString() ?? "none"}" },
                            QuitOnExit ? Cmd.Quit() : null);
                default:
                    return (this, null);
            }
        }

        public IWidget View() => new TextBlock(Label) { Height = SizeConstraint.Fixed(1) };
    }

    /// <summary>Wait for the redraw, but fail rather than hang when the app has failed.</summary>
    private static async Task Redrawn(Task redrawn, Task run)
    {
        await Task.WhenAny(redrawn, run).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        if (run.IsCompleted) await run; // rethrows what ended it
        await redrawn;
    }

    private static string[] Rows(VirtualTerminal terminal) => [.. terminal.Lines.Select(l => l.TrimEnd())];

    [Fact]
    public async Task The_child_gets_a_cooked_primary_screen_and_the_app_takes_it_back()
    {
        var terminal = new VirtualTerminal(20, 4);
        var results = new ConcurrentQueue<ExecResult>();
        ScreenSnapshot? during = null;
        bool rawDuring = true;

        var run = App.RunWithJobControl(new Model(results), terminal, runProcess: startInfo =>
        {
            Assert.Equal("editor", startInfo.FileName);
            during = terminal.Snapshot();
            rawDuring = terminal.InRawMode;
            return new ExecResult(3, null);
        }, enableMouse: true, enableBracketedPaste: true, enableFocusReporting: true);
        await terminal.WaitForFrames(1);

        var redrawn = terminal.WaitForWrite(w => w.Contains("exit:3", StringComparison.Ordinal));
        terminal.EnqueueKey(new KeyMsg(ConsoleKey.E, 'e'));
        await Redrawn(redrawn, run);

        Assert.NotNull(during);
        Assert.False(rawDuring);
        Assert.Equal(ScreenBuffer.Primary, during.ActiveScreen);
        Assert.True(during.Modes[25]);     // cursor shown
        Assert.False(during.Modes[1000]);  // no mouse reports
        Assert.False(during.Modes[2004]);  // no bracketed paste
        Assert.False(during.Modes[1004]);  // no focus reports

        var after = terminal.Snapshot();
        Assert.True(terminal.InRawMode);
        Assert.Equal(ScreenBuffer.Alternate, after.ActiveScreen);
        Assert.False(after.Modes[25]);
        Assert.True(after.Modes[1000]);
        Assert.True(after.Modes[2004]);
        Assert.True(after.Modes[1004]);
        Assert.Equal("exit:3", Rows(terminal)[0]);
        Assert.Equal(new ExecResult(3, null), Assert.Single(results));

        terminal.EnqueueKey(new KeyMsg(ConsoleKey.Q, 'q'));
        await run;
    }

    [Fact]
    public async Task A_process_that_cannot_start_reports_why()
    {
        var terminal = new VirtualTerminal(20, 4);
        var results = new ConcurrentQueue<ExecResult>();
        var run = App.Run(new Model(results, FileName: "consoleforge-no-such-program", QuitOnExit: true), terminal);
        await terminal.WaitForFrames(1);

        terminal.EnqueueKey(new KeyMsg(ConsoleKey.E, 'e'));
        await run;

        var result = Assert.Single(results);
        Assert.Null(result.ExitCode);
        Assert.IsType<Win32Exception>(result.Error);
        Assert.False(result.Succeeded);
        Assert.Equal(ScreenBuffer.Alternate, terminal.Snapshot().ActiveScreen); // taken back
    }

    [Fact]
    public async Task Inline_the_viewport_is_erased_and_drawn_again_under_the_childs_output()
    {
        var terminal = new VirtualTerminal(20, 6);
        terminal.Write("$ demo\r\n");
        var results = new ConcurrentQueue<ExecResult>();
        string[]? during = null;

        var run = App.RunWithJobControl(new Model(results), terminal, runProcess: _ =>
        {
            during = Rows(terminal);
            terminal.Write("child 1\r\nchild 2\r\n");
            return new ExecResult(0, null);
        }, viewport: Viewport.Inline(1));
        await terminal.WaitForFrames(1);
        Assert.Equal(["$ demo", "app"], Rows(terminal)[..2]);

        var redrawn = terminal.WaitForWrite(w => w.Contains("exit:0", StringComparison.Ordinal));
        terminal.EnqueueKey(new KeyMsg(ConsoleKey.E, 'e'));
        await Redrawn(redrawn, run);

        Assert.NotNull(during);
        Assert.Equal(["$ demo", "", "", "", "", ""], during);
        Assert.Equal(["$ demo", "child 1", "child 2", "exit:0", "", ""], Rows(terminal));
        Assert.Equal(ScreenBuffer.Primary, terminal.Snapshot().ActiveScreen);

        terminal.EnqueueKey(new KeyMsg(ConsoleKey.Q, 'q'));
        await run;
    }

    [Fact]
    public async Task On_host_streams_no_process_is_started()
    {
        using var input = new AnonymousPipeServerStream(PipeDirection.Out);
        using var reader = new AnonymousPipeClientStream(PipeDirection.In, input.ClientSafePipeHandle);
        using var terminal = new AnsiTerminal(new AnsiTerminalOptions
        {
            Output = Stream.Null,
            Input = reader,
            GetSize = () => new Size(20, 3),
        });
        var results = new ConcurrentQueue<ExecResult>();
        int started = 0;

        var run = App.RunWithJobControl(new Model(results, QuitOnExit: true), terminal, runProcess: _ =>
        {
            Interlocked.Increment(ref started);
            return new ExecResult(0, null);
        });
        input.Write("e"u8);
        input.Flush();
        await run.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.Equal(0, started);
        Assert.IsType<NotSupportedException>(Assert.Single(results).Error);
    }
}
