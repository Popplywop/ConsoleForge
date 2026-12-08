#!/usr/bin/env bash
# Installs exactly Zig 0.17.0 from the official tarball, checksum-verified.
#
# libghostty-vt 1.0.2 builds only with Zig 0.17, so the version is pinned here
# rather than taken from a package manager. CI and local machines run this same
# script.
#
# Usage: tools/ghostty/install-zig.sh [prefix]
#   prefix defaults to $HOME/.local. Zig lands in <prefix>/zig-0.17.0 and
#   <prefix>/bin/zig is a symlink to it. Re-running is a no-op once installed.
set -euo pipefail

ZIG_VERSION=0.17.0
PREFIX="${1:-$HOME/.local}"

# Hashes from https://ziglang.org/download/index.json for 0.17.0.
case "$(uname -s)-$(uname -m)" in
  Linux-x86_64)               ZIG_TARGET=x86_64-linux;  ZIG_SHA256=1cbe9df9f27e6b78d14ccbca43b6703a404ef79ef1c463de901d7f088d4e2026 ;;
  Linux-aarch64|Linux-arm64)  ZIG_TARGET=aarch64-linux; ZIG_SHA256=9e8d11661d4ae3bd57702a3832781e23ad151dde5798e16a5ccd503f65234ff8 ;;
  Darwin-x86_64)              ZIG_TARGET=x86_64-macos;  ZIG_SHA256=4f9a1c5269aa17ebda5e6d3c2b89d6cbf36f7d2b22a0306e9ab98f25f95529c6 ;;
  Darwin-arm64)               ZIG_TARGET=aarch64-macos; ZIG_SHA256=b607e9b9234790a008116ae5bdb71c6243b84b9fb42a53a9e70fde41c06c536a ;;
  *) echo "install-zig: unsupported platform $(uname -s)-$(uname -m)" >&2; exit 1 ;;
esac

INSTALL_DIR="$PREFIX/zig-$ZIG_VERSION"
BIN_DIR="$PREFIX/bin"

sha256() {
  if command -v sha256sum >/dev/null 2>&1; then sha256sum "$1" | cut -d' ' -f1
  else shasum -a 256 "$1" | cut -d' ' -f1
  fi
}

if [[ -x "$INSTALL_DIR/zig" && "$("$INSTALL_DIR/zig" version)" == "$ZIG_VERSION" ]]; then
  echo "install-zig: Zig $ZIG_VERSION already in $INSTALL_DIR"
else
  WORK="$(mktemp -d)"
  trap 'rm -rf "$WORK"' EXIT
  TARBALL="$WORK/zig.tar.xz"
  curl -sSfL --retry 3 -o "$TARBALL" \
    "https://ziglang.org/download/$ZIG_VERSION/zig-$ZIG_TARGET-$ZIG_VERSION.tar.xz"

  actual="$(sha256 "$TARBALL")"
  if [[ "$actual" != "$ZIG_SHA256" ]]; then
    echo "install-zig: checksum mismatch: expected $ZIG_SHA256, got $actual" >&2
    exit 1
  fi

  mkdir "$WORK/x"
  tar -xJf "$TARBALL" -C "$WORK/x" --strip-components=1
  rm -rf "$INSTALL_DIR"
  mkdir -p "$PREFIX"
  mv "$WORK/x" "$INSTALL_DIR"
  echo "install-zig: installed Zig $ZIG_VERSION to $INSTALL_DIR"
fi

mkdir -p "$BIN_DIR"
ln -sfn "$INSTALL_DIR/zig" "$BIN_DIR/zig"

installed="$("$BIN_DIR/zig" version)"
if [[ "$installed" != "$ZIG_VERSION" ]]; then
  echo "install-zig: $BIN_DIR/zig reports $installed, expected $ZIG_VERSION" >&2
  exit 1
fi
echo "install-zig: $BIN_DIR/zig -> Zig $installed"
