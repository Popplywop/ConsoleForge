using System.Collections.Concurrent;
using System.Text;
using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Terminal;
using ConsoleForge.Testing;
using ConsoleForge.Widgets;

namespace ConsoleForge.Tests.Core;

/// <summary><see cref="Cmd.SetClipboard"/>: an OSC 52 write the loop consumes.</summary>
public class SetClipboardTests
{
    private const string Mixed = "héllo wörld ✓ 😀";

    /// <summary>
    /// C, U and E set the clipboard to "plain", <see cref="Mixed"/> and "". B batches two,
    /// S sequences two, X copies then quits, N changes the model, Q quits. Every message Update sees is logged.
    /// </summary>
    private sealed record Model(ConcurrentQueue<IMsg> Seen, int N = 0) : IModel
    {
        public ICmd? Init() => null;

        public (IModel Model, ICmd? Cmd) Update(IMsg msg)
        {
            Seen.Enqueue(msg);
            return msg switch
            {
                KeyMsg { Key: ConsoleKey.Q } => (this, Cmd.Quit()),
                KeyMsg { Key: ConsoleKey.C } => (this, Cmd.SetClipboard("plain")),
                KeyMsg { Key: ConsoleKey.U } => (this, Cmd.SetClipboard(Mixed)),
                KeyMsg { Key: ConsoleKey.E } => (this, Cmd.SetClipboard("")),
                KeyMsg { Key: ConsoleKey.B } => (this, Cmd.Batch(Cmd.SetClipboard("b1"), Cmd.SetClipboard("b2"))),
                KeyMsg { Key: ConsoleKey.S } => (this, Cmd.Sequence(Cmd.SetClipboard("s1"), Cmd.SetClipboard("s2"), Cmd.SetClipboard("s3"))),
                KeyMsg { Key: ConsoleKey.X } => (this, Cmd.Sequence(Cmd.SetClipboard("x"), Cmd.Quit())),
                InputClosedMsg => (this, Cmd.SetClipboard("late")),
                KeyMsg { Key: ConsoleKey.N } => (this with { N = N + 1 }, null),
                _ => (this, null),
            };
        }

        public IWidget View() => new TextBlock($"n={N}") { Height = SizeConstraint.Fixed(1) };
    }

    private static async Task Press(VirtualTerminal terminal, ConsoleKey key)
    {
        int frames = terminal.FramesFlushed;
        terminal.EnqueueKey(new KeyMsg(key, char.ToLowerInvariant((char)key)));
        await terminal.WaitForFrames(frames + 1);
    }

    // Updates that change nothing draw no frame, so a following N, which does, shows the
    // key before it has been handled.
    private static async Task Send(VirtualTerminal terminal, ConsoleKey key)
    {
        terminal.EnqueueKey(new KeyMsg(key, char.ToLowerInvariant((char)key)));
        await Press(terminal, ConsoleKey.N);
    }

    private static async Task<(VirtualTerminal Terminal, Model Model)> Run(
        Func<VirtualTerminal, Task> whileRunning, Viewport? viewport = null)
    {
        var model = new Model(new ConcurrentQueue<IMsg>());
        var terminal = new VirtualTerminal(20, 4);
        var run = viewport is null ? App.Run(model, terminal, Theme.Dark) : App.Run(model, terminal, Theme.Dark, viewport: viewport);
        await terminal.WaitForFrames(1);
        await whileRunning(terminal);
        terminal.EnqueueKey(new KeyMsg(ConsoleKey.Q, 'q'));
        await run;
        return (terminal, model);
    }

    [Fact]
    public async Task The_text_reaches_the_terminal_without_the_model_or_a_frame()
    {
        int baseline = 0, after = 0;
        var (terminal, model) = await Run(async t =>
        {
            baseline = t.FramesFlushed;
            t.EnqueueKey(new KeyMsg(ConsoleKey.C, 'c'));
            await Press(t, ConsoleKey.N);
            after = t.FramesFlushed;
        });

        Assert.Equal(["plain"], terminal.ClipboardWrites);
        Assert.Equal(baseline + 1, after); // only N's frame
        Assert.DoesNotContain(model.Seen, m => m is not (KeyMsg or WindowResizeMsg));
    }

    [Fact]
    public async Task Several_commands_arrive_in_the_order_given()
    {
        var (terminal, _) = await Run(async t =>
        {
            await Send(t, ConsoleKey.C);
            await Send(t, ConsoleKey.U);
            await Send(t, ConsoleKey.E);
        });

        Assert.Equal(["plain", Mixed, ""], terminal.ClipboardWrites);
    }

    [Fact]
    public async Task Inside_a_sequence_they_arrive_in_order()
    {
        var (terminal, _) = await Run(t => Send(t, ConsoleKey.S));

        Assert.Equal(["s1", "s2", "s3"], terminal.ClipboardWrites);
    }

    [Fact]
    public async Task Inside_a_batch_each_arrives()
    {
        var (terminal, _) = await Run(t => Send(t, ConsoleKey.B));

        Assert.Equal(["b1", "b2"], terminal.ClipboardWrites.Order());
    }

    [Fact]
    public async Task It_works_on_an_inline_viewport()
    {
        var (terminal, model) = await Run(t => Send(t, ConsoleKey.U), Viewport.Inline(2));

        Assert.Equal([Mixed], terminal.ClipboardWrites);
        Assert.DoesNotContain(model.Seen, m => m is not (KeyMsg or WindowResizeMsg));
    }

    [Fact]
    public async Task Nothing_is_sent_once_the_input_has_closed()
    {
        var model = new Model(new ConcurrentQueue<IMsg>());
        var terminal = new VirtualTerminal(20, 4);
        var run = App.Run(model, terminal, Theme.Dark);
        await terminal.WaitForFrames(1);
        terminal.CloseInput();
        await run;

        // The model did answer the closed input with a copy; the loop must drop it.
        Assert.Single(model.Seen.OfType<InputClosedMsg>());
        Assert.Empty(terminal.ClipboardWrites);
    }

    [Fact]
    public async Task Copying_then_quitting_still_writes_the_text()
    {
        var model = new Model(new ConcurrentQueue<IMsg>());
        var terminal = new VirtualTerminal(20, 4);
        var run = App.Run(model, terminal, Theme.Dark);
        await terminal.WaitForFrames(1);

        terminal.EnqueueKey(new KeyMsg(ConsoleKey.X, 'x'));
        await run;

        Assert.Equal(["x"], terminal.ClipboardWrites);
    }

    [Fact]
    public void Null_throws_and_empty_is_allowed()
    {
        Assert.Throws<ArgumentNullException>(() => Cmd.SetClipboard(null!));
        Assert.NotNull(Cmd.SetClipboard(""));
    }

    private static (AnsiTerminal Terminal, MemoryStream Output) Ansi()
    {
        var output = new MemoryStream();
        var terminal = new AnsiTerminal(new AnsiTerminalOptions
        {
            Output = output, Input = Stream.Null, GetSize = () => new Size(20, 4),
        });
        return (terminal, output);
    }

    [Theory]
    [InlineData("hello", "aGVsbG8=")]
    [InlineData("", "")]
    [InlineData("héllo", "aMOpbGxv")]
    [InlineData("✓", "4pyT")]
    [InlineData("😀", "8J+YgA==")]
    public void AnsiTerminal_writes_OSC_52_with_the_UTF8_text_in_base64(string text, string base64)
    {
        var (terminal, output) = Ansi();
        using var _ = terminal;

        terminal.SetClipboard(text);

        Assert.Equal($"\x1b]52;c;{base64}\a", Encoding.UTF8.GetString(output.ToArray()));
    }

    [Fact]
    public void AnsiTerminal_sends_each_call_whole_and_in_order()
    {
        var (terminal, output) = Ansi();
        using var _ = terminal;

        terminal.SetClipboard("a");
        terminal.SetClipboard("b");

        Assert.Equal("\x1b]52;c;YQ==\a\x1b]52;c;Yg==\a", Encoding.UTF8.GetString(output.ToArray()));
    }
}
