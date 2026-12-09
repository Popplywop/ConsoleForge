using System.Net.Sockets;
using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Terminal;

namespace ConsoleForge.SocketServer;

/// <summary>Serves one app per TCP connection, each on its own <see cref="AnsiTerminal"/>.</summary>
public static class SocketHost
{
    /// <summary>Accepts connections until <paramref name="cancellationToken"/> is cancelled.</summary>
    public static async Task ServeAsync(
        TcpListener listener, Func<IModel> newModel, Theme? theme, CancellationToken cancellationToken)
    {
        var sessions = new List<Task>();
        try
        {
            while (true)
            {
                var client = await listener.AcceptTcpClientAsync(cancellationToken);
                sessions.Add(ServeClientAsync(client, newModel, theme, cancellationToken));
                sessions.RemoveAll(s => s.IsCompleted);
            }
        }
        catch (OperationCanceledException) { }
        await Task.WhenAll(sessions);
    }

    /// <summary>
    /// Runs one app for one client: reads its handshake, then hands the connection to an
    /// <see cref="AnsiTerminal"/> told the client's size and colour profile. Returns when
    /// the app quits, the client disconnects, or <paramref name="cancellationToken"/> is
    /// cancelled, and always closes the connection.
    /// </summary>
    public static async Task ServeClientAsync(
        TcpClient client, Func<IModel> newModel, Theme? theme, CancellationToken cancellationToken)
    {
        using var _ = client;
        var network = client.GetStream();

        using var handshakeTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        handshakeTimeout.CancelAfter(TimeSpan.FromSeconds(10));
        string? line;
        try { line = await Handshake.ReadLineAsync(network, handshakeTimeout.Token); }
        catch (Exception e) when (e is OperationCanceledException or IOException) { return; }
        if (line is null || !Handshake.TryParse(line, out var hello))
        {
            await network.WriteAsync("expected: TERM COLORTERM COLS ROWS\r\n"u8.ToArray(), CancellationToken.None);
            return;
        }

        var connection = new Connection(network);
        using var stop = cancellationToken.Register(connection.HangUp);
        using var terminal = new AnsiTerminal(new AnsiTerminalOptions
        {
            Output = connection,
            Input = connection,
            GetSize = () => new Size(hello.Columns, hello.Rows),
            // The client's TERM and COLORTERM, never this server's.
            ColorProfile = ColorProfiles.FromEnvironment(hello.Term, hello.ColorTerm),
        });

        await App.Run(new Session(newModel(), connection.Gone), terminal, theme, enableMouse: true);
    }

    /// <summary>
    /// Wraps the app's model to quit it when the client goes: an app on host streams
    /// otherwise keeps running after its input ends, drawing to nobody.
    /// </summary>
    private sealed record Session(IModel Inner, Task Gone) : IModel
    {
        public ICmd? Init() => Cmd.Batch(Inner.Init(), Cmd.Run(async _ =>
        {
            await Gone;
            return (IMsg)new QuitMsg();
        }));

        public (IModel Model, ICmd? Cmd) Update(IMsg msg)
        {
            var (next, cmd) = Inner.Update(msg);
            return (this with { Inner = next }, cmd);
        }

        public IWidget View() => Inner.View();
    }

    /// <summary>
    /// The socket as the terminal sees it. Notices the client leaving, whether by a read
    /// reaching the end or a write failing, and from then on drops writes, so the app's
    /// last frame and the terminal's teardown do not throw into it.
    /// </summary>
    private sealed class Connection(NetworkStream network) : Stream
    {
        private readonly TaskCompletionSource _gone = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Gone => _gone.Task;

        public void HangUp()
        {
            _gone.TrySetResult();
            network.Socket.Close();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            try
            {
                int n = network.Read(buffer, offset, count);
                if (n == 0) _gone.TrySetResult();
                return n;
            }
            catch (Exception e) when (e is IOException or ObjectDisposedException)
            {
                _gone.TrySetResult();
                return 0;
            }
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            if (_gone.Task.IsCompleted) return;
            try { network.Write(buffer, offset, count); }
            catch (Exception e) when (e is IOException or ObjectDisposedException) { _gone.TrySetResult(); }
        }

        public override void Flush() { }
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }
}
