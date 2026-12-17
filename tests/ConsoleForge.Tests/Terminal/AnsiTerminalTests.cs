using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Text;
using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Terminal;
using Microsoft.Extensions.Time.Testing;
using Shape = ConsoleForge.Layout.CursorShape;

// note: not ConsoleForge.Tests.Terminal — that would shadow the
// ConsoleForge.Terminal namespace for sibling tests using Terminal.* refs
namespace ConsoleForge.Tests;

/// <summary>Regression tests for terminal teardown — the quit path must
/// restore the hardware cursor (issue: cursor stayed hidden after quit).</summary>
public class AnsiTerminalTests
{
    [Theory]
    [InlineData("é")]   // 2 bytes in UTF-8, 1 in Latin-1
    [InlineData("─")]   // box drawing: no Latin-1 / code page 1252 equivalent
    [InlineData("😀")]  // outside the BMP: a surrogate pair in UTF-16
    public void Flush_WritesUtf8_WhateverTheConsoleEncoding(string text)
    {
        // Regression: output followed Console.OutputEncoding, so under a non-UTF-8 locale
        // or Windows code page a wide glyph became '?', one column where the frame diff
        // assumed two, and the rest of the row drifted.
        var output = new MemoryStream();
        using var terminal = Over(output);

        terminal.Write(text);
        terminal.Flush();

        Assert.Equal(new UTF8Encoding(false).GetBytes(text), output.ToArray());
    }

    // Output is captured from the stream AnsiTerminal writes to: it encodes UTF-8 itself
    // and writes bytes, so Console.SetOut no longer sees it.
    private static string Text(MemoryStream output) => Encoding.UTF8.GetString(output.ToArray());

    private static AnsiTerminal Over(Stream output, Stream? input = null) => new(new AnsiTerminalOptions
    {
        Output  = output,
        Input   = input ?? Stream.Null,
        GetSize = () => new Size(80, 24),
    });

    [Fact]
    public void SetCursorVisible_WritesImmediately_NotBuffered()
    {
        var output = new MemoryStream();
        using var terminal = Over(output);

        terminal.SetCursorVisible(true);

        // Regression: this used to land in the render buffer, which the
        // quit path never flushes — the cursor stayed hidden after exit.
        // It is buffered again now, but flushed on the spot.
        Assert.Contains("\x1b[?25h", Text(output));
    }

    [Fact]
    public void Dispose_ShowsCursor_AfterLeavingAlternateScreen()
    {
        var output = new MemoryStream();
        var terminal = Over(output);
        terminal.EnterAlternateScreen();

        terminal.Dispose();

        string text = Text(output);
        int altScreenExit = text.IndexOf("\x1b[?1049l", StringComparison.Ordinal);
        int cursorShow = text.LastIndexOf("\x1b[?25h", StringComparison.Ordinal);
        Assert.True(altScreenExit >= 0, "Dispose must exit the alternate screen");
        // Order matters: ?1049l restores saved cursor state on VTE/tmux,
        // re-hiding a cursor that was shown while still on the alt screen.
        Assert.True(cursorShow > altScreenExit,
            "Dispose must show the cursor after exiting the alternate screen");
    }

    [Theory]
    [InlineData(Shape.Default, false, "\x1b[0 q")]
    [InlineData(Shape.Default, true, "\x1b[0 q")]
    [InlineData(Shape.Block, true, "\x1b[1 q")]
    [InlineData(Shape.Block, false, "\x1b[2 q")]
    [InlineData(Shape.Underline, true, "\x1b[3 q")]
    [InlineData(Shape.Underline, false, "\x1b[4 q")]
    [InlineData(Shape.Bar, true, "\x1b[5 q")]
    [InlineData(Shape.Bar, false, "\x1b[6 q")]
    public void SetCursorShape_BuffersDecscusr(Shape shape, bool blink, string expected)
    {
        var output = new MemoryStream();
        using var terminal = Over(output);

        terminal.SetCursorShape(shape, blink);
        Assert.Empty(output.ToArray()); // buffered with the frame, not written on the spot
        terminal.Flush();

        Assert.Equal(expected, Text(output));
    }

    [Fact]
    public void Dispose_RestoresTheDefaultShape_WhenOneWasSet()
    {
        var output = new MemoryStream();
        var terminal = Over(output);
        terminal.SetCursorShape(Shape.Bar, blink: false);
        terminal.Flush();

        terminal.Dispose();

        Assert.EndsWith("\x1b[0 q\x1b[?25h", Text(output));
    }

    [Fact]
    public void Dispose_SendsNoShape_WhenNoneWasSet()
    {
        var output = new MemoryStream();
        var terminal = Over(output);
        terminal.EnterAlternateScreen();

        terminal.Dispose();

        Assert.DoesNotContain(" q", Text(output));
    }

    [Fact]
    public void Dispose_SendsTheDefaultOnce_WhenItWasAlreadyRestored()
    {
        var output = new MemoryStream();
        var terminal = Over(output);
        terminal.SetCursorShape(Shape.Bar, blink: false);
        terminal.SetCursorShape(Shape.Default, blink: false);
        terminal.Flush();

        terminal.Dispose();

        Assert.Single(System.Text.RegularExpressions.Regex.Matches(Text(output), "\x1b\\[0 q"));
    }

    [Fact]
    public void Dispose_LeavesNoAlternateScreenItNeverEntered()
    {
        // An inline app never enters it, and ?1049l on the main screen restores the saved
        // cursor — the top-left, when none was saved — moving the cursor off the line
        // under the app's last frame.
        var output = new MemoryStream();
        var terminal = Over(output);

        terminal.Dispose();

        Assert.DoesNotContain("\x1b[?1049l", Text(output));
    }

    [Fact]
    public void Dispose_IsIdempotent()
    {
        var output = new MemoryStream();
        var terminal = Over(output);

        terminal.Dispose();
        long lengthAfterFirst = output.Length;
        terminal.Dispose();

        Assert.True(lengthAfterFirst > 0, "the first Dispose must write its teardown");
        Assert.Equal(lengthAfterFirst, output.Length);
    }

    // ── Host streams (AnsiTerminalOptions) ────────────────────────────────────

    // Long enough for a loaded CI machine; a passing run never waits for it.
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    /// <summary>
    /// A terminal reading a real OS pipe — a read blocks until bytes arrive, as an SSH
    /// channel or a pty does — with its events collected for the test to take.
    /// </summary>
    private sealed class PipeHost : IDisposable
    {
        private readonly AnonymousPipeServerStream _writer = new(PipeDirection.Out);
        private readonly AnonymousPipeClientStream _reader;
        private readonly BlockingCollection<InputEvent> _events = new();

        public MemoryStream Output { get; } = new();
        public Size Size { get; set; } = new(80, 24);
        public AnsiTerminal Terminal { get; }

        public PipeHost(TimeSpan? sizeQueryInterval = null, TimeProvider? time = null)
        {
            _reader = new AnonymousPipeClientStream(PipeDirection.In, _writer.ClientSafePipeHandle);
            Terminal = new AnsiTerminal(new AnsiTerminalOptions
            {
                Output  = Output,
                Input   = _reader,
                GetSize = () => Size,
                SizeQueryInterval = sizeQueryInterval,
                TimeProvider = time,
            });
            Terminal.Input.Subscribe(_events.Add);
            Terminal.EnterRawMode();
        }

        public void Send(string text) => Send(Encoding.UTF8.GetBytes(text));

        public void Send(byte[] bytes)
        {
            _writer.Write(bytes);
            _writer.Flush();
        }

        public InputEvent Next()
        {
            Assert.True(_events.TryTake(out var ev, (int)Patience.TotalMilliseconds, TestContext.Current.CancellationToken), "no input event arrived");
            return ev!;
        }

        public void Dispose()
        {
            Terminal.Dispose();
            _writer.Dispose();
            _reader.Dispose();
        }
    }

    [Fact]
    public void HostInput_DecodesKeys()
    {
        using var host = new PipeHost();

        host.Send("a");

        Assert.Equal(new KeyMsg(ConsoleKey.A, 'a'), Assert.IsType<KeyInputEvent>(host.Next()).Key);
    }

    [Fact]
    public void HostInput_DecodesUtf8_SplitAcrossReads()
    {
        using var host = new PipeHost();
        byte[] e = Encoding.UTF8.GetBytes("é");

        // Two writes, so the two bytes of one character arrive in two reads.
        host.Send(e[..1]);
        host.Send(e[1..]);

        Assert.Equal('é', Assert.IsType<KeyInputEvent>(host.Next()).Key.Character);
    }

    [Fact]
    public void HostInput_LoneEscape_IsEscapeAfterTheTimeout()
    {
        using var host = new PipeHost();

        // Nothing follows: only the reader timing out on a quiet stream decides it.
        host.Send("\x1b");

        Assert.Equal(ConsoleKey.Escape, Assert.IsType<KeyInputEvent>(host.Next()).Key.Key);
    }

    [Fact]
    public void HostInput_DecodesBracketedPaste()
    {
        using var host = new PipeHost();

        host.Send("\x1b[200~héllo ─ 😀\x1b[201~");

        Assert.Equal("héllo ─ 😀", Assert.IsType<PasteInputEvent>(host.Next()).Text);
    }

    [Fact]
    public void HostInput_DecodesClipboardReplies_SplitAcrossReads()
    {
        using var host = new PipeHost();

        // Written in pieces, so the reply may reach the reader in several reads.
        host.Send("\x1b]52;c;");
        host.Send("aMOpbGxv");
        host.Send("\x1b\\");
        host.Send("q");

        Assert.Equal("héllo", Assert.IsType<ClipboardInputEvent>(host.Next()).Clipboard.Text);
        Assert.Equal(ConsoleKey.Q, Assert.IsType<KeyInputEvent>(host.Next()).Key.Key);
    }

    [Fact]
    public void HostInput_DecodesFocusReports()
    {
        using var host = new PipeHost();

        host.Send("\x1b[O\x1b[I");

        Assert.False(Assert.IsType<FocusInputEvent>(host.Next()).Focus.Focused);
        Assert.True(Assert.IsType<FocusInputEvent>(host.Next()).Focus.Focused);
    }

    [Fact]
    public void FocusReporting_WritesModeOnAndOff_OnceEach()
    {
        var output = new MemoryStream();
        using var terminal = Over(output);

        terminal.EnableFocusReporting();
        terminal.EnableFocusReporting();
        Assert.Equal("\x1b[?1004h", Text(output));

        terminal.DisableFocusReporting();
        terminal.DisableFocusReporting();
        Assert.Equal("\x1b[?1004h\x1b[?1004l", Text(output));
    }

    [Fact]
    public void DisableFocusReporting_WritesNothing_WhenNeverEnabled()
    {
        var output = new MemoryStream();
        using var terminal = Over(output);

        terminal.DisableFocusReporting();

        Assert.Empty(output.ToArray());
    }

    [Fact]
    public void Dispose_TurnsFocusReportingOff_WhenItWasOn()
    {
        var output = new MemoryStream();
        var terminal = Over(output);
        terminal.EnableFocusReporting();

        terminal.Dispose();

        Assert.Contains("\x1b[?1004l", Text(output));
    }

    [Fact]
    public void HostInput_DecodesSgrMouse()
    {
        using var host = new PipeHost();

        host.Send("\x1b[<0;10;5M");

        Assert.Equal(new MouseMsg(MouseButton.Left, MouseAction.Press, 9, 4),
            Assert.IsType<MouseInputEvent>(host.Next()).Mouse);
    }

    [Fact]
    public void HostInput_KeepsTerminalRepliesFromTheModel()
    {
        using var host = new PipeHost();

        // A Kitty graphics OK and a device attributes reply, then a key: only the key
        // may come out, as on the console.
        host.Send("\x1b_Gi=31;OK\x1b\\\x1b[?62;4;22cq");

        Assert.Equal(new KeyMsg(ConsoleKey.Q, 'q'), Assert.IsType<KeyInputEvent>(host.Next()).Key);
    }

    [Fact]
    public void NotifyResize_RaisesResizedAndPostsInput()
    {
        using var host = new PipeHost();
        TerminalResizedEventArgs? raised = null;
        host.Terminal.Resized += (_, e) => raised = e;

        host.Size = new Size(132, 50);
        host.Terminal.NotifyResize(132, 50);

        Assert.Equal(new ResizeInputEvent(132, 50), host.Next());
        Assert.NotNull(raised);
        Assert.Equal((132, 50), (raised.Width, raised.Height));
        Assert.Equal((132, 50), (host.Terminal.Width, host.Terminal.Height));
    }

    [Fact]
    public void HostOutput_ReceivesTheFrameAsUtf8()
    {
        using var host = new PipeHost();
        host.Output.SetLength(0); // drop what entering raw mode wrote

        host.Terminal.SetCursorPosition(0, 0);
        host.Terminal.Write("┌─ é 😀");
        host.Terminal.Flush();

        Assert.Equal(new UTF8Encoding(false).GetBytes("\x1b[1;1H┌─ é 😀"), host.Output.ToArray());
    }

    // ── Size queries (item 20) ────────────────────────────────────────────────

    private static int Count(string haystack, string needle)
    {
        int n = 0;
        for (int i = haystack.IndexOf(needle, StringComparison.Ordinal); i >= 0;
             i = haystack.IndexOf(needle, i + needle.Length, StringComparison.Ordinal))
            n++;
        return n;
    }

    private static string Sent(PipeHost host) => Encoding.UTF8.GetString(host.Output.ToArray());

    [Fact]
    public void SizeQueries_AreOffByDefault()
    {
        using var host = new PipeHost();
        Assert.DoesNotContain(AnsiTerminal.SizeQuery, Sent(host));
        Assert.DoesNotContain(AnsiTerminal.ResizeReportsOn, Sent(host));
    }

    [Fact]
    public void SizeQueries_AskAtOnce_ThenEveryInterval_UntilRawModeEnds()
    {
        var time = new FakeTimeProvider();
        using var host = new PipeHost(TimeSpan.FromMilliseconds(500), time);
        Assert.Contains(AnsiTerminal.ResizeReportsOn, Sent(host));
        Assert.Equal(1, Count(Sent(host), AnsiTerminal.SizeQuery));

        time.Advance(TimeSpan.FromMilliseconds(500));
        time.Advance(TimeSpan.FromMilliseconds(500));
        Assert.Equal(3, Count(Sent(host), AnsiTerminal.SizeQuery));

        host.Terminal.ExitRawMode();
        Assert.Contains(AnsiTerminal.ResizeReportsOff, Sent(host));
        time.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal(3, Count(Sent(host), AnsiTerminal.SizeQuery));
    }

    [Fact]
    public void SizeReport_ThatDiffers_IsAResize_AndBecomesTheSize()
    {
        using var host = new PipeHost(TimeSpan.FromMilliseconds(500), new FakeTimeProvider());
        TerminalResizedEventArgs? raised = null;
        using var resized = new ManualResetEventSlim();
        host.Terminal.Resized += (_, e) => { raised = e; resized.Set(); };

        host.Send("\x1b[8;50;132t");

        Assert.Equal(new ResizeInputEvent(132, 50), host.Next());
        // Raised on the input thread just after the event is posted.
        Assert.True(resized.Wait(Patience, TestContext.Current.CancellationToken), "Resized was not raised");
        Assert.NotNull(raised);
        Assert.Equal((132, 50), (raised.Width, raised.Height));
        // The host's GetSize still says 80x24: the terminal's own answer wins.
        Assert.Equal((132, 50), (host.Terminal.Width, host.Terminal.Height));
    }

    [Fact]
    public void SizeReport_ThatMatches_ChangesNothing()
    {
        using var host = new PipeHost(TimeSpan.FromMilliseconds(500), new FakeTimeProvider());

        // The same size as GetSize, then the same again under mode 2048, then a key: only the key comes out.
        host.Send("\x1b[8;24;80t\x1b[48;24;80;480;640tq");

        Assert.Equal(new KeyMsg(ConsoleKey.Q, 'q'), Assert.IsType<KeyInputEvent>(host.Next()).Key);
    }

    [Fact]
    public void SizeQueryInterval_MustBePositive()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new AnsiTerminal(new AnsiTerminalOptions
        {
            Output = new MemoryStream(), Input = new MemoryStream(), GetSize = () => new Size(80, 24),
            SizeQueryInterval = TimeSpan.Zero,
        }));
    }

    // ── Closing (item 34) ─────────────────────────────────────────────────────

    /// <summary>An output stream that can be made to fail, as a socket does once its client has gone.</summary>
    private sealed class FailingOutput : Stream
    {
        public volatile bool Broken;
        public int Writes;

        public override void Write(byte[] buffer, int offset, int count)
        {
            Writes++;
            if (Broken) throw new IOException("Broken pipe");
        }

        public override void Flush() { if (Broken) throw new IOException("Broken pipe"); }
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }

    private static Task Completion(IObservable<InputEvent> input)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        input.Subscribe(_ => { }, _ => done.TrySetResult(), () => done.TrySetResult());
        return done.Task;
    }

    [Fact]
    public async Task HostInput_EndOfStream_CompletesInput()
    {
        using var writer = new AnonymousPipeServerStream(PipeDirection.Out);
        using var reader = new AnonymousPipeClientStream(PipeDirection.In, writer.ClientSafePipeHandle);
        using var terminal = new AnsiTerminal(new AnsiTerminalOptions
        {
            Output = new MemoryStream(), Input = reader, GetSize = () => new Size(80, 24),
        });
        var closed = Completion(terminal.Input);
        terminal.EnterRawMode();

        writer.Dispose(); // the client hangs up

        await closed.WaitAsync(Patience, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task HostOutput_AFailedWrite_CompletesInput_AndLaterWritesAreDropped()
    {
        using var writer = new AnonymousPipeServerStream(PipeDirection.Out);
        using var reader = new AnonymousPipeClientStream(PipeDirection.In, writer.ClientSafePipeHandle);
        var output = new FailingOutput();
        using var terminal = new AnsiTerminal(new AnsiTerminalOptions
        {
            Output = output, Input = reader, GetSize = () => new Size(80, 24),
        });
        var closed = Completion(terminal.Input);
        terminal.EnterRawMode();

        output.Broken = true;
        terminal.Write("frame");
        terminal.Flush(); // must not throw: the client has gone, not the app

        await closed.WaitAsync(Patience, TestContext.Current.CancellationToken);

        int writes = output.Writes;
        terminal.Write("another frame");
        terminal.Flush();
        terminal.Dispose();
        Assert.Equal(writes, output.Writes);
    }

    [Fact]
    public void Dispose_DoesNotReportTheInputAsClosedTwice()
    {
        using var host = new PipeHost();
        int completions = 0;
        host.Terminal.Input.Subscribe(_ => { }, () => Interlocked.Increment(ref completions));

        host.Terminal.Dispose();

        Assert.Equal(1, completions);
    }

    // ── Synchronized output (mode 2026) ───────────────────────────────────────

    private const string SyncQuery = "\x1b[?2026$p";
    private const string SyncBegin = "\x1b[?2026h";
    private const string SyncEnd   = "\x1b[?2026l";

    /// <summary>Sends a DECRPM for 2026, and waits for it to be read: the key after it comes out only once it has.</summary>
    private static void Answer(PipeHost host, int value)
    {
        host.Send($"\x1b[?2026;{value}$yq");
        Assert.Equal(new KeyMsg(ConsoleKey.Q, 'q'), Assert.IsType<KeyInputEvent>(host.Next()).Key);
    }

    private static string Frame(PipeHost host)
    {
        host.Output.SetLength(0);
        host.Terminal.BeginSynchronizedUpdate();
        host.Terminal.Write("frame");
        host.Terminal.EndSynchronizedUpdate();
        host.Terminal.Flush();
        return Encoding.UTF8.GetString(host.Output.ToArray());
    }

    [Fact]
    public void EnterRawMode_AsksWhetherSynchronizedOutputIsSupported()
    {
        using var host = new PipeHost();

        string sent = Encoding.UTF8.GetString(host.Output.ToArray());
        Assert.Contains(SyncQuery, sent);
    }

    [Fact]
    public void BeforeTheReply_FramesAreNotWrapped()
    {
        using var host = new PipeHost();

        Assert.Equal("frame", Frame(host));
    }

    [Theory]
    [InlineData(1)] // set
    [InlineData(2)] // reset
    public void AfterASupportedReply_FramesAreWrapped(int value)
    {
        using var host = new PipeHost();
        Answer(host, value);

        Assert.Equal(SyncBegin + "frame" + SyncEnd, Frame(host));
    }

    [Theory]
    [InlineData(0)] // not recognised
    [InlineData(3)] // permanently set: wrapping would change nothing
    [InlineData(4)] // permanently reset
    public void AfterAnUnsupportedReply_FramesAreNotWrapped(int value)
    {
        using var host = new PipeHost();
        Answer(host, value);

        Assert.Equal("frame", Frame(host));
    }

    [Fact]
    public void AReplyForAnotherMode_ChangesNothing()
    {
        using var host = new PipeHost();
        host.Send("\x1b[?2004;2$yq");
        Assert.Equal(new KeyMsg(ConsoleKey.Q, 'q'), Assert.IsType<KeyInputEvent>(host.Next()).Key);

        Assert.Equal("frame", Frame(host));
    }

    [Fact]
    public void Dispose_WhenSupported_LeavesSynchronizedOutputOff()
    {
        var host = new PipeHost();
        Answer(host, 2);

        // A frame begun and never ended: the app died mid-render.
        host.Terminal.BeginSynchronizedUpdate();
        host.Terminal.Write("half a frame");
        host.Output.SetLength(0);
        host.Dispose();

        Assert.Contains(SyncEnd, Encoding.UTF8.GetString(host.Output.ToArray()));
    }

    [Fact]
    public void Dispose_WhenUnsupported_SendsNothingAboutIt()
    {
        var host = new PipeHost();
        host.Output.SetLength(0);
        host.Dispose();

        Assert.DoesNotContain("2026", Encoding.UTF8.GetString(host.Output.ToArray()));
    }

    /// <summary>A frame with a visible cursor, rendered and flushed as the app does.</summary>
    private static string FrameWithCursor(PipeHost host)
    {
        var renderer = new Renderer();
        renderer.Render(new ConsoleForge.Widgets.TextInput { Value = "typed", HasFocus = true },
            20, 1, ConsoleForge.Styling.Theme.Dark, ConsoleForge.Styling.ColorProfile.TrueColor);
        host.Output.SetLength(0);
        renderer.Flush(host.Terminal);
        return Encoding.UTF8.GetString(host.Output.ToArray());
    }

    [Fact]
    public void SynchronizedFrame_HoldsTheCursorWritesToo()
    {
        // The cursor used to be hidden and shown straight onto the stream while the frame
        // waited in the buffer, so both reached the terminal before ?2026h: the cursor
        // showed at its old place ahead of the frame, outside the held region.
        using var host = new PipeHost();
        Answer(host, 2);

        string sent = FrameWithCursor(host);

        Assert.StartsWith(SyncBegin, sent);
        Assert.EndsWith(SyncEnd, sent);
        int content = sent.IndexOf("typed", StringComparison.Ordinal); // the "typed" text; its run is merged with the padding after it
        int position = sent.LastIndexOf("\x1b[1;1H", StringComparison.Ordinal); // the cursor, after the frame's own 1;1H
        int show = sent.LastIndexOf("\x1b[?25h", StringComparison.Ordinal);
        Assert.True(content > 0 && position > content && show > position,
            $"expected content, then cursor position, then ?25h: {sent[^60..].Replace("\x1b", "ESC")}");
    }

    [Fact]
    public void UnsynchronizedFrame_ShowsTheCursorAfterTheContent()
    {
        using var host = new PipeHost();

        string sent = FrameWithCursor(host);

        Assert.DoesNotContain("2026", sent);
        int content = sent.IndexOf("typed", StringComparison.Ordinal); // the "typed" text; its run is merged with the padding after it
        int show = sent.LastIndexOf("\x1b[?25h", StringComparison.Ordinal);
        Assert.True(content >= 0 && show > content,
            $"expected ?25h after the content: {sent.Replace("\x1b", "ESC")}");
    }

    /// <summary>
    /// The worst a host can hand over: a read that blocks and ignores cancellation, so
    /// only the owner closing the stream would release it.
    /// </summary>
    private sealed class StuckStream : Stream
    {
        public readonly ManualResetEventSlim ReadStarted = new();
        private readonly ManualResetEventSlim _release = new();

        public override int Read(byte[] buffer, int offset, int count)
        {
            ReadStarted.Set();
            _release.Wait();
            return 0;
        }

        public void Release() => _release.Set();

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    [Fact]
    public void Dispose_EndsTheInputThread_WhileInputIsBlocked()
    {
        var input = new StuckStream();
        var terminal = new AnsiTerminal(new AnsiTerminalOptions
        {
            Output  = new MemoryStream(),
            Input   = input,
            GetSize = () => new Size(80, 24),
        });
        try
        {
            terminal.EnterRawMode();
            Assert.True(input.ReadStarted.Wait(Patience, TestContext.Current.CancellationToken), "the input thread never read");
            var thread = terminal.InputThread;
            Assert.NotNull(thread);

            terminal.Dispose();

            Assert.False(thread.IsAlive, "Dispose must end the input thread");
        }
        finally
        {
            input.Release(); // what the host closing its stream would do
        }
    }
}
