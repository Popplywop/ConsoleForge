using System.IO.Pipes;
using System.Text;
using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Terminal;
using ConsoleForge.Testing;
using ConsoleForge.Widgets;

namespace ConsoleForge.Tests.Core;

/// <summary>
/// Which colour profile <see cref="App"/> draws with. The local environment describes the
/// machine the process runs on, which for a terminal on host streams (SSH, a socket) is
/// not the terminal being drawn on.
/// </summary>
public class AppColorProfileTests
{
    private static Func<string, string?> Env(string? term, string? colorTerm) => name => name switch
    {
        "TERM" => term,
        "COLORTERM" => colorTerm,
        _ => null,
    };

    private static AnsiTerminal OnHostStreams(ColorProfile? profile = null) => new(new AnsiTerminalOptions
    {
        Output = Stream.Null,
        Input = Stream.Null,
        GetSize = () => new Size(20, 3),
        ColorProfile = profile,
    });

    [Fact]
    public void HostStreams_WithoutAProfile_AreAnsi16_WhateverTheLocalEnvironmentSays()
    {
        using var terminal = OnHostStreams();

        Assert.Equal(ColorProfile.Ansi, terminal.ColorProfile);
        Assert.Equal(ColorProfile.Ansi, App.ResolveColorProfile(terminal, Env("xterm-256color", "truecolor")));
    }

    [Theory]
    [InlineData(ColorProfile.TrueColor)]
    [InlineData(ColorProfile.Ansi256)]
    [InlineData(ColorProfile.NoColor)]
    public void HostStreams_HonourTheHostsProfile(ColorProfile profile)
    {
        using var terminal = OnHostStreams(profile);

        Assert.Equal(profile, App.ResolveColorProfile(terminal, Env("dumb", null)));
    }

    [Fact]
    public void TheConsole_LeavesTheProfileToLocalDetection()
    {
        // Not disposed: its teardown would write to the test runner's stdout.
        var console = new AnsiTerminal();
        Assert.Null(console.ColorProfile);
        Assert.Equal(ColorProfile.Ansi256, App.ResolveColorProfile(console, Env("xterm-256color", null)));

        var unstated = new VirtualTerminal(20, 3) { ColorProfile = null };
        Assert.Equal(ColorProfile.Ansi256, App.ResolveColorProfile(unstated, Env("xterm-256color", null)));
        Assert.Equal(ColorProfile.TrueColor, App.ResolveColorProfile(unstated, Env("xterm", "truecolor")));
    }

    [Fact]
    public void VirtualTerminal_StatesTrueColor_SoTestsDoNotDependOnTheDevelopersTerminal()
    {
        Assert.Equal(ColorProfile.TrueColor, new VirtualTerminal(20, 3).ColorProfile);
    }

    private sealed record Red : IModel
    {
        public ICmd? Init() => null;
        public (IModel Model, ICmd? Cmd) Update(IMsg msg) =>
            msg is KeyMsg { Key: ConsoleKey.Q } ? (this, Cmd.Quit()) : (this, null);
        public IWidget View() => new TextBlock("red", Style.Default.Foreground(Color.FromHex("#ff0000")));
    }

    [Fact]
    public async Task AnAppOnHostStreams_DrawsWithTheHostsProfile_NotTheLocalOne()
    {
        // End to end through App.Run: no profile from the host draws 16 colours, even in a
        // process whose own terminal (a developer's, CI's) may say truecolor.
        string drawn = await RunToFirstFrame(profile: null);
        Assert.DoesNotContain("38;2;", drawn);
        Assert.DoesNotContain("38;5;", drawn);
        Assert.Contains("\x1b[91", drawn); // #ff0000 as the 16-colour bright red

        string truecolor = await RunToFirstFrame(ColorProfile.TrueColor);
        Assert.Contains("38;2;255;0;0", truecolor);
    }

    private static async Task<string> RunToFirstFrame(ColorProfile? profile)
    {
        using var input = new AnonymousPipeServerStream(PipeDirection.Out);
        using var reader = new AnonymousPipeClientStream(PipeDirection.In, input.ClientSafePipeHandle);
        var output = new SignallingStream();
        using var terminal = new AnsiTerminal(new AnsiTerminalOptions
        {
            Output = output,
            Input = reader,
            GetSize = () => new Size(20, 3),
            ColorProfile = profile,
        });

        var run = App.Run(new Red(), terminal);
        await output.Seen.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        input.Write("q"u8);
        input.Flush();
        await run.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        return output.Text;
    }

    /// <summary>
    /// Collects what is written and signals once the frame is in: the "d" of "red" is in
    /// no escape sequence the terminal sends, and a frame is written in one flush.
    /// </summary>
    private sealed class SignallingStream : Stream
    {
        private readonly List<byte> _bytes = [];
        private readonly TaskCompletionSource _seen = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task Seen => _seen.Task;
        public string Text { get { lock (_bytes) return Encoding.UTF8.GetString([.. _bytes]); } }

        public override void Write(byte[] buffer, int offset, int count)
        {
            var written = buffer.AsSpan(offset, count);
            lock (_bytes) _bytes.AddRange(written);
            if (written.Contains((byte)'d')) _seen.TrySetResult();
        }

        public override void Flush() { }
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }
}
