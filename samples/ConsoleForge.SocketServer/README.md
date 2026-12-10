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

## Resizing

`socat` carries bytes, not window sizes, so the server asks the client's terminal instead:
`AnsiTerminalOptions.SizeQueryInterval` sends `CSI 18 t` every half second, and sets mode
2048, under which a terminal that supports it (Ghostty, kitty, foot) reports each resize
by itself. Either answer that differs from the current size redraws the app at the new
one. The handshake's size is what the app starts at, before the first answer.

A terminal that answers neither (some turn window reports off) keeps the handshake's size;
restart the client after resizing there. SSH avoids the question altogether, since a
window-change request is part of the protocol; a host calls `AnsiTerminal.NotifyResize`
when one arrives.
