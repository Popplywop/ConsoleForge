# ConsoleForge.SocketServer

Serves the [Gallery](../ConsoleForge.Gallery/) over TCP. Each connection gets its own
`AnsiTerminal` on the socket and its own `App.Run`, drawn in the colours the client's
terminal says it can show, not the server's.

```bash
dotnet run --project samples/ConsoleForge.SocketServer          # port 7777
dotnet run --project samples/ConsoleForge.SocketServer -- 9000  # or another

# in another terminal (needs socat):
samples/ConsoleForge.SocketServer/connect.sh          # port 7777
samples/ConsoleForge.SocketServer/connect.sh 9000
```

Press `q` in the Gallery to end the session. Closing the client instead ends the app on
the server too: the terminal sees its input end, and `App.Run` returns after the model
has had `InputClosedMsg`.

**Loopback only.** The server listens on `127.0.0.1` and nothing else: there is no
authentication and no encryption, and anyone who can connect gets an app. Serving real
users wants SSH, where the transport already brings both.

## The handshake

The client's first line, before any keys:

```
TERM COLORTERM COLS ROWS
```

separated by spaces, with `-` for a variable the client does not have — for example
`xterm-256color truecolor 120 40` or `xterm - 80 24`. The server turns `TERM` and
`COLORTERM` into a profile with `ColorProfiles.FromEnvironment` and passes it as
`AnsiTerminalOptions.ColorProfile`; everything after the line is the terminal's input.
A line it cannot parse gets a one-line error and a closed connection.

`connect.sh` sends that line from its own environment and `tput cols`/`tput lines`, then
runs `socat -,raw,echo=0` on the same socket.

## Known limit: resizing

`socat` carries bytes, not window sizes, so the app keeps the size the handshake gave it
when the client's window changes. Restart the client after resizing.

A possible follow-up: the server sends `CSI 18 t` and the client's terminal answers with
`CSI 8 ; rows ; cols t`, which would also let it drop the size from the handshake. SSH
avoids the problem altogether, since a window-change request is part of the protocol; a
host calls `AnsiTerminal.NotifyResize` when one arrives.
