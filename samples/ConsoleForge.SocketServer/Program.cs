using System.Net;
using System.Net.Sockets;
using ConsoleForge.Gallery;
using ConsoleForge.SocketServer;
using ConsoleForge.Styling;

// Serves the Gallery to anyone who connects with connect.sh. Loopback only: there is no
// authentication or encryption here, so never bind it to a public address.
int port = args.Length > 0 && int.TryParse(args[0], out int p) ? p : 7777;

var listener = new TcpListener(IPAddress.Loopback, port);
listener.Start();
Console.WriteLine($"Serving the Gallery on 127.0.0.1:{port}. Connect with: ./connect.sh {port}");
Console.WriteLine("Ctrl+C stops the server.");

using var shutdown = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; shutdown.Cancel(); };

await SocketHost.ServeAsync(listener, GalleryModel.Initial, Theme.Dark, shutdown.Token);
listener.Stop();
