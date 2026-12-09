using System.Net;
using System.Net.Sockets;
using System.Text;
using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.SocketServer;
using ConsoleForge.Styling;
using ConsoleForge.Widgets;

namespace ConsoleForge.Tests.Samples;

/// <summary>
/// The socket sample end to end, without its shell script: a real TCP connection sends the
/// handshake, and the frames that come back are drawn with the client's colour profile.
/// </summary>
public class SocketServerTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    [Theory]
    [InlineData("xterm-256color truecolor 80 24", "xterm-256color", "truecolor", 80, 24)]
    [InlineData("xterm - 120 40", "xterm", null, 120, 40)]
    [InlineData("- - 20 3", null, null, 20, 3)]
    [InlineData("  screen   -  20 3 ", "screen", null, 20, 3)]
    public void Handshake_parses(string line, string? term, string? colorTerm, int columns, int rows)
    {
        Assert.True(Handshake.TryParse(line, out var hello));
        Assert.Equal(new Handshake(term, colorTerm, columns, rows), hello);
    }

    [Theory]
    [InlineData("")]
    [InlineData("xterm truecolor 80")]
    [InlineData("xterm truecolor 80 24 extra")]
    [InlineData("xterm truecolor wide 24")]
    [InlineData("xterm truecolor 0 24")]
    public void Handshake_rejects(string line) => Assert.False(Handshake.TryParse(line, out _));

    [Fact]
    public async Task ReadLine_leaves_what_follows_the_line_in_the_stream()
    {
        using var stream = new MemoryStream("xterm - 20 3\r\nq"u8.ToArray());

        Assert.Equal("xterm - 20 3", await Handshake.ReadLineAsync(stream, TestContext.Current.CancellationToken));
        Assert.Equal('q', stream.ReadByte());
    }

    private sealed record Red : IModel
    {
        public ICmd? Init() => null;
        public (IModel Model, ICmd? Cmd) Update(IMsg msg) => (this, null);
        public IWidget View() => new TextBlock("red", Style.Default.Foreground(Color.FromHex("#ff0000")));
    }

    [Theory]
    [InlineData("xterm-256color truecolor 20 3", "38;2;255;0;0")]
    [InlineData("xterm-256color - 20 3", "38;5;196")]
    [InlineData("xterm - 20 3", "\x1b[91")]
    public async Task A_client_gets_frames_in_its_own_colours_and_leaving_ends_its_app(string handshake, string expectedSgr)
    {
        var ct = TestContext.Current.CancellationToken;
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            using var client = new TcpClient();
            await client.ConnectAsync(IPAddress.Loopback, port, ct);
            var served = SocketHost.ServeClientAsync(await listener.AcceptTcpClientAsync(ct), () => new Red(), null, ct);

            var stream = client.GetStream();
            await stream.WriteAsync(Encoding.ASCII.GetBytes(handshake + "\n"), ct);

            // Each character carries its own colour, so "red" never arrives in one piece;
            // its last letter is in no escape sequence the terminal sends.
            string received = await ReadUntil(stream, "d", ct);
            Assert.Contains(expectedSgr, received);

            // The client hangs up without quitting: the server's app must end with it.
            client.Close();
            await served.WaitAsync(Patience, ct);
        }
        finally
        {
            listener.Stop();
        }
    }

    [Fact]
    public async Task A_bad_handshake_is_answered_and_closed()
    {
        var ct = TestContext.Current.CancellationToken;
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            using var client = new TcpClient();
            await client.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port, ct);
            var served = SocketHost.ServeClientAsync(await listener.AcceptTcpClientAsync(ct), () => new Red(), null, ct);

            await client.GetStream().WriteAsync("hello\n"u8.ToArray(), ct);
            await served.WaitAsync(Patience, ct);
            Assert.StartsWith("expected:", await ReadUntil(client.GetStream(), "\n", ct));
        }
        finally
        {
            listener.Stop();
        }
    }

    /// <summary>Reads until <paramref name="marker"/> has arrived; frames come in pieces.</summary>
    private static async Task<string> ReadUntil(NetworkStream stream, string marker, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(Patience);
        var received = new StringBuilder();
        var buffer = new byte[4096];
        while (!received.ToString().Contains(marker))
        {
            int n = await stream.ReadAsync(buffer, timeout.Token);
            if (n == 0) break;
            received.Append(Encoding.UTF8.GetString(buffer, 0, n));
        }
        return received.ToString();
    }
}
