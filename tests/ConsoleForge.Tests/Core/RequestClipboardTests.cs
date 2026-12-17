using System.Collections.Concurrent;
using System.Text;
using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Terminal;
using ConsoleForge.Testing;
using ConsoleForge.Widgets;

namespace ConsoleForge.Tests.Core;

/// <summary><see cref="Cmd.RequestClipboard"/> and the <see cref="ClipboardMsg"/> that answers it.</summary>
public class RequestClipboardTests
{
    /// <summary>
    /// R requests the clipboard, D requests it twice in a batch, N changes the model, Q quits.
    /// A <see cref="ClipboardMsg"/> is stored, so its arrival draws a frame. Every message Update sees is logged.
    /// </summary>
    private sealed record Model(ConcurrentQueue<IMsg> Seen, string Clip = "-", int N = 0) : IModel
    {
        public ICmd? Init() => null;

        public (IModel Model, ICmd? Cmd) Update(IMsg msg)
        {
            Seen.Enqueue(msg);
            return msg switch
            {
                KeyMsg { Key: ConsoleKey.Q } => (this, Cmd.Quit()),
                KeyMsg { Key: ConsoleKey.R } => (this, Cmd.RequestClipboard()),
                KeyMsg { Key: ConsoleKey.D } => (this, Cmd.Batch(Cmd.RequestClipboard(), Cmd.RequestClipboard())),
                KeyMsg { Key: ConsoleKey.N } => (this with { N = N + 1 }, null),
                ClipboardMsg c => (this with { Clip = c.Text }, null),
                InputClosedMsg => (this, Cmd.RequestClipboard()),
                _ => (this, null),
            };
        }

        public IWidget View() => new TextBlock($"n={N} clip={Clip}") { Height = SizeConstraint.Fixed(1) };
    }

    private static Task Press(VirtualTerminal terminal, ConsoleKey key) => Do(terminal,
        () => terminal.EnqueueKey(new KeyMsg(key, char.ToLowerInvariant((char)key))));

    private static async Task Do(VirtualTerminal terminal, Action act)
    {
        int frames = terminal.FramesFlushed;
        act();
        await terminal.WaitForFrames(frames + 1);
    }

    // Updates that change nothing draw no frame, so a following N, which does, shows the
    // key before it has been handled.
    private static async Task Request(VirtualTerminal terminal, ConsoleKey key = ConsoleKey.R)
    {
        terminal.EnqueueKey(new KeyMsg(key, char.ToLowerInvariant((char)key)));
        await Press(terminal, ConsoleKey.N);
    }

    private static void Reply(VirtualTerminal terminal, string text) =>
        terminal.EnqueueInput(new ClipboardInputEvent(new ClipboardMsg(text)));

    private static async Task<(VirtualTerminal Terminal, Model Model)> Run(
        Func<VirtualTerminal, Task> whileRunning, Func<IModel, IMsg, IMsg?>? filter = null)
    {
        var model = new Model(new ConcurrentQueue<IMsg>());
        var terminal = new VirtualTerminal(30, 4);
        var run = filter is null ? App.Run(model, terminal, Theme.Dark) : App.Run(model, terminal, Theme.Dark, filter: filter);
        await terminal.WaitForFrames(1);
        await whileRunning(terminal);
        terminal.EnqueueKey(new KeyMsg(ConsoleKey.Q, 'q'));
        await run;
        return (terminal, model);
    }

    private static string[] Clipboards(Model model) => [.. model.Seen.OfType<ClipboardMsg>().Select(c => c.Text)];

    [Fact]
    public async Task The_request_reaches_the_terminal_and_not_the_model()
    {
        var (terminal, model) = await Run(t => Request(t));

        Assert.Equal(1, terminal.ClipboardRequests);
        Assert.DoesNotContain(model.Seen, m => m is not (KeyMsg or WindowResizeMsg));
    }

    [Fact]
    public async Task A_reply_to_a_request_reaches_update()
    {
        var (_, model) = await Run(async t =>
        {
            await Request(t);
            await Do(t, () => Reply(t, "from the clipboard"));
        });

        Assert.Equal(["from the clipboard"], Clipboards(model));
    }

    [Fact]
    public async Task A_reply_nobody_asked_for_is_dropped()
    {
        var (_, model) = await Run(async t =>
        {
            Reply(t, "unasked");
            await Press(t, ConsoleKey.N);
        });

        Assert.Empty(Clipboards(model));
    }

    [Fact]
    public async Task A_request_allows_one_reply()
    {
        var (_, model) = await Run(async t =>
        {
            await Request(t);
            await Do(t, () => Reply(t, "first"));
            Reply(t, "second");
            await Press(t, ConsoleKey.N);
        });

        Assert.Equal(["first"], Clipboards(model));
    }

    [Fact]
    public async Task A_new_request_allows_a_new_reply()
    {
        var (terminal, model) = await Run(async t =>
        {
            await Request(t);
            await Do(t, () => Reply(t, "first"));
            await Request(t);
            await Do(t, () => Reply(t, "second"));
        });

        Assert.Equal(["first", "second"], Clipboards(model));
        Assert.Equal(2, terminal.ClipboardRequests);
    }

    [Fact]
    public async Task Requests_made_before_a_reply_share_it()
    {
        var (terminal, model) = await Run(async t =>
        {
            await Request(t, ConsoleKey.D);
            await Do(t, () => Reply(t, "first"));
            Reply(t, "second");
            await Press(t, ConsoleKey.N);
        });

        Assert.Equal(2, terminal.ClipboardRequests);
        Assert.Equal(["first"], Clipboards(model));
    }

    [Fact]
    public async Task The_reply_goes_through_the_filter()
    {
        var (_, model) = await Run(async t =>
        {
            await Request(t);
            await Do(t, () => Reply(t, "secret"));
        }, filter: (_, msg) => msg is ClipboardMsg c ? new ClipboardMsg(c.Text.ToUpperInvariant()) : msg);

        Assert.Equal(["SECRET"], Clipboards(model));
    }

    [Fact]
    public async Task A_filter_can_drop_the_reply()
    {
        var (_, model) = await Run(async t =>
        {
            await Request(t);
            Reply(t, "secret");
            await Press(t, ConsoleKey.N);
        }, filter: (_, msg) => msg is ClipboardMsg ? null : msg);

        Assert.Empty(Clipboards(model));
    }

    [Fact]
    public async Task Nothing_is_requested_once_the_input_has_closed()
    {
        var model = new Model(new ConcurrentQueue<IMsg>());
        var terminal = new VirtualTerminal(30, 4);
        var run = App.Run(model, terminal, Theme.Dark);
        await terminal.WaitForFrames(1);
        terminal.CloseInput();
        await run;

        // The model did answer the closed input with a request; the loop must drop it.
        Assert.Single(model.Seen.OfType<InputClosedMsg>());
        Assert.Equal(0, terminal.ClipboardRequests);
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

    [Fact]
    public void AnsiTerminal_writes_OSC_52_with_a_question_mark()
    {
        var (terminal, output) = Ansi();
        using var _ = terminal;

        terminal.RequestClipboard();
        terminal.RequestClipboard();

        Assert.Equal("\x1b]52;c;?\a\x1b]52;c;?\a", Encoding.UTF8.GetString(output.ToArray()));
    }
}
