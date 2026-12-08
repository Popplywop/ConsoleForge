using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Text;
using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Terminal;

namespace ConsoleForge.Tests;

public class TerminalCapabilitiesTests
{
    // KittyProbeResult is internal, and a public test method cannot take it as a parameter.
    [Theory]
    [InlineData(false, (int)KittyProbeResult.Supported, true)]     // a terminal no variable names
    [InlineData(true, (int)KittyProbeResult.Unsupported, false)]   // KITTY_WINDOW_ID inherited over SSH
    [InlineData(true, (int)KittyProbeResult.Unknown, true)]        // no answer: keep the guess
    [InlineData(false, (int)KittyProbeResult.Unknown, false)]
    public void TerminalAnswer_OverridesEnvironment(bool env, int probe, bool expected)
    {
        Assert.Equal(expected, TerminalCapabilities.ResolveKittyGraphics(env, (KittyProbeResult)probe));
    }

    [Fact]
    public void ZeroTimeout_DoesNotAsk()
    {
        // Under the test runner stdin is not a terminal either way; this pins that a zero
        // timeout is the environment-only path, which tests and scripted callers rely on.
        var detected = TerminalCapabilities.Detect(TimeSpan.Zero);
        var env      = TerminalCapabilities.FromEnvironment();
        Assert.Equal(env.SupportsKittyGraphics, detected.SupportsKittyGraphics);
        Assert.Equal(env.InsideTmux, detected.InsideTmux);
    }

    // ── Detect(AnsiTerminal): a terminal on host streams ──────────────────────

    private const string GraphicsOk = "\x1b_Gi=31;OK\x1b\\";
    private const string Attributes = "\x1b[?62;22c";

    // A peer that has answered already: its replies wait in the pipe before Detect reads.
    private sealed class Peer : IDisposable
    {
        private readonly AnonymousPipeServerStream _writer = new(PipeDirection.Out);
        private readonly AnonymousPipeClientStream _reader;

        public MemoryStream Output { get; } = new();
        public AnsiTerminal Terminal { get; }

        public Peer()
        {
            _reader = new AnonymousPipeClientStream(PipeDirection.In, _writer.ClientSafePipeHandle);
            Terminal = new AnsiTerminal(new AnsiTerminalOptions
            {
                Output  = Output,
                Input   = _reader,
                GetSize = () => new Size(80, 24),
            });
        }

        public string Written => Encoding.UTF8.GetString(Output.ToArray());

        public void Send(string text)
        {
            _writer.Write(Encoding.UTF8.GetBytes(text));
            _writer.Flush();
        }

        public void Hangup() => _writer.Dispose();

        public void Dispose()
        {
            Terminal.Dispose();
            _writer.Dispose();
            _reader.Dispose();
        }
    }

    [Fact]
    public void HostStreams_GraphicsAnswer_IsSupported()
    {
        using var peer = new Peer();
        peer.Send(GraphicsOk + Attributes);

        var detected = TerminalCapabilities.Detect(peer.Terminal);

        Assert.True(detected.SupportsKittyGraphics);
        Assert.Contains("\x1b_Gi=31,", peer.Written);
        Assert.EndsWith("\x1b[c", peer.Written);
    }

    [Fact]
    public void HostStreams_AttributesAlone_OverridesTheFallback()
    {
        using var peer = new Peer();
        peer.Send(Attributes);

        Assert.False(TerminalCapabilities.Detect(peer.Terminal, TerminalCapabilities.WithKitty).SupportsKittyGraphics);
    }

    [Fact]
    public void HostStreams_NoAnswer_KeepsTheFallback()
    {
        using var peer = new Peer();
        peer.Hangup();
        var fallback = new TerminalCapabilities { SupportsKittyGraphics = true, TmuxPaneRowOffset = 2 };

        var detected = TerminalCapabilities.Detect(peer.Terminal, fallback);

        Assert.True(detected.SupportsKittyGraphics);
        Assert.Equal(2, detected.TmuxPaneRowOffset);
    }

    [Fact]
    public void HostStreams_NeverReadThisProcessEnvironment()
    {
        // No fallback is None, whatever TERM or KITTY_WINDOW_ID say here.
        using var peer = new Peer();
        peer.Hangup();

        var detected = TerminalCapabilities.Detect(peer.Terminal);

        Assert.False(detected.SupportsKittyGraphics);
        Assert.False(detected.InsideTmux);
    }

    [Fact]
    public void HostStreams_InsideTmux_AsksNothing()
    {
        using var peer = new Peer();
        var fallback = new TerminalCapabilities { InsideTmux = true, SupportsKittyGraphics = true };

        Assert.Same(fallback, TerminalCapabilities.Detect(peer.Terminal, fallback));
        Assert.Equal("", peer.Written);
    }

    [Fact]
    public void HostStreams_ZeroTimeout_AsksNothing()
    {
        using var peer = new Peer();

        Assert.Same(TerminalCapabilities.WithKitty, TerminalCapabilities.Detect(peer.Terminal, TerminalCapabilities.WithKitty, TimeSpan.Zero));
        Assert.Equal("", peer.Written);
    }

    [Fact]
    public void InRawMode_Throws()
    {
        using var peer = new Peer();
        peer.Terminal.EnterRawMode();

        Assert.Throws<InvalidOperationException>(() => TerminalCapabilities.Detect(peer.Terminal));
        // Only raw mode's own keyboard push and synchronized-output query.
        Assert.Equal("", peer.Written.Replace("\x1b[>5u", "").Replace(AnsiTerminal.SynchronizedOutputQuery, ""));
    }

    [Fact]
    public void Disposed_Throws()
    {
        var peer = new Peer();
        peer.Dispose();

        Assert.Throws<ObjectDisposedException>(() => TerminalCapabilities.Detect(peer.Terminal));
    }

    [Fact]
    public void HostStreams_AnswerAfterTheTimeout_IsNotReadAsKeys()
    {
        using var peer = new Peer();
        var events = new BlockingCollection<InputEvent>();
        peer.Terminal.Input.Subscribe(events.Add);

        // A clock already past the timeout: the probe gives up after one read that finds
        // nothing, leaving that read pending in the terminal's reader.
        var timeout  = TimeSpan.FromSeconds(1);
        var detected = TerminalCapabilities.Detect(peer.Terminal, TerminalCapabilities.WithKitty, timeout, elapsed: () => timeout);
        Assert.True(detected.SupportsKittyGraphics); // no answer: the fallback stands

        // The answer arrives late, followed by a real key, and the app starts reading.
        peer.Send(GraphicsOk + Attributes + "q");
        peer.Terminal.EnterRawMode();

        InputEvent ev;
        do Assert.True(events.TryTake(out ev!, 10_000, TestContext.Current.CancellationToken), "no input event arrived");
        while (ev is not KeyInputEvent);
        Assert.Equal(new KeyMsg(ConsoleKey.Q, 'q'), ((KeyInputEvent)ev).Key);
    }
}
