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

        // Closing the socket ends the terminal's input, which ends the app.
        using var stop = cancellationToken.Register(client.Close);
        using var terminal = new AnsiTerminal(new AnsiTerminalOptions
        {
            Output = network,
            Input = network,
            GetSize = () => new Size(hello.Columns, hello.Rows),
            // The client's TERM and COLORTERM, never this server's.
            ColorProfile = ColorProfiles.FromEnvironment(hello.Term, hello.ColorTerm),
            // socat carries bytes, not window sizes: ask the client's terminal instead.
            SizeQueryInterval = TimeSpan.FromMilliseconds(500),
        });

        // No need to watch for the client leaving: the terminal sees its input end, or a
        // write fail, and the app gets InputClosedMsg and ends.
        await App.Run(newModel(), terminal, theme, enableMouse: true);
    }
}
