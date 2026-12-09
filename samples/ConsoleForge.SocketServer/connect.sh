#!/usr/bin/env bash
# Connects this terminal to a ConsoleForge.SocketServer on this machine.
#
# Sends the handshake line the server reads first (TERM COLORTERM COLS ROWS, "-" for an
# unset variable), then hands the terminal to socat in raw mode until the app quits.
set -euo pipefail

port="${1:-7777}"
command -v socat >/dev/null || { echo "connect.sh needs socat (apt install socat / brew install socat)" >&2; exit 1; }

# bash's /dev/tcp opens the connection, so the handshake goes out before socat starts
# copying keys, and socat then shares the same socket on fd 3.
exec 3<>"/dev/tcp/127.0.0.1/$port"
printf '%s %s %s %s\n' "${TERM:--}" "${COLORTERM:--}" "$(tput cols)" "$(tput lines)" >&3

socat -,raw,echo=0 FD:3
