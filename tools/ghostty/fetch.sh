#!/usr/bin/env bash
# Builds libghostty-vt into artifacts/native/<rid>/ for the ghostty-backed tests.
#
# libghostty-vt is a test-only dependency: it never ships in a package and the
# build output stays out of git. Tests skip when it is missing, unless
# CONSOLEFORGE_REQUIRE_GHOSTTY=1 (set in CI), where a missing library fails them.
#
# Needs exactly Zig 0.17 on PATH (tools/ghostty/install-zig.sh installs it).
#
# Usage: tools/ghostty/fetch.sh [output-dir]
#   output-dir defaults to <repo>/artifacts/native/<rid>. Receives lib/ and
#   include/ from `zig build --prefix`. Re-running is a no-op while the version
#   stamp there matches.
set -euo pipefail

GHOSTTY_VERSION=1.0.2
ZIG_VERSION=0.17.0
BASE_URL="https://release.files.ghostty.org/libghostty-vt/$GHOSTTY_VERSION"
SRC_TARBALL="libghostty-vt-$GHOSTTY_VERSION.tar.gz"
DEPS_TARBALL="libghostty-vt-$GHOSTTY_VERSION-deps.tar.gz"
# Pinned here and cross-checked against the release's SHA256SUMS, so a changed
# SHA256SUMS on the server cannot vouch for a changed tarball on its own.
SRC_SHA256=1dcafa8a3357f3a6bbf4f2696e61de611400c5469518716793dfffd35f008b3e
DEPS_SHA256=c56156dbea82fdf71f13bf0d704cdf4393b6a04208d7f9691e0d7f60c7f9ca4d
MINISIGN_KEY=RWQlAjJC23149WL2sEpT/l0QKy7hMIFhYdQOFy0Z7z7PbneUgvlsnYcV

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/../.." && pwd)"

case "$(uname -s)" in
  Linux)  os=linux; lib_name="libghostty-vt.so.1" ;;
  Darwin) os=osx;   lib_name="libghostty-vt.1.dylib" ;;
  *) echo "fetch: unsupported OS $(uname -s)" >&2; exit 1 ;;
esac
case "$(uname -m)" in
  x86_64|amd64)  arch=x64 ;;
  aarch64|arm64) arch=arm64 ;;
  *) echo "fetch: unsupported architecture $(uname -m)" >&2; exit 1 ;;
esac
RID="$os-$arch"

OUT_DIR="${1:-$REPO_ROOT/artifacts/native/$RID}"
# -Dcpu=baseline: CI caches the build, and a cache restored onto a runner with
# an older CPU must not hit illegal instructions.
BUILD_FLAGS=(-Doptimize=ReleaseFast -Dcpu=baseline)
STAMP="libghostty-vt $GHOSTTY_VERSION zig $ZIG_VERSION ${BUILD_FLAGS[*]}"

if [[ -f "$OUT_DIR/lib/$lib_name" && -f "$OUT_DIR/.stamp" && "$(cat "$OUT_DIR/.stamp")" == "$STAMP" ]]; then
  echo "fetch: $STAMP already in $OUT_DIR"
  exit 0
fi

if ! command -v zig >/dev/null 2>&1; then
  echo "fetch: zig not on PATH; run tools/ghostty/install-zig.sh" >&2
  exit 1
fi
zig_actual="$(zig version)"
if [[ "$zig_actual" != "$ZIG_VERSION" ]]; then
  echo "fetch: need Zig $ZIG_VERSION, found $zig_actual" >&2
  exit 1
fi

sha256() {
  if command -v sha256sum >/dev/null 2>&1; then sha256sum "$1" | cut -d' ' -f1
  else shasum -a 256 "$1" | cut -d' ' -f1
  fi
}

WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT
# Downloads, sources and caches each get their own empty directory: the
# tarballs are untrusted data until verified, and nothing runs from inside them
# except the build itself, which is given explicit paths.
mkdir "$WORK/dl" "$WORK/src" "$WORK/deps" "$WORK/zig-cache" "$WORK/zig-local-cache" "$WORK/prefix"

for f in "$SRC_TARBALL" "$DEPS_TARBALL" SHA256SUMS; do
  curl -sSfL --retry 3 -o "$WORK/dl/$f" "$BASE_URL/$f"
done

verify() {
  local file="$1" expected="$2" actual listed
  actual="$(sha256 "$WORK/dl/$file")"
  if [[ "$actual" != "$expected" ]]; then
    echo "fetch: $file checksum $actual does not match pinned $expected" >&2
    exit 1
  fi
  listed="$(awk -v f="$file" '$2 == f { print $1 }' "$WORK/dl/SHA256SUMS")"
  if [[ "$listed" != "$expected" ]]; then
    echo "fetch: SHA256SUMS lists '$listed' for $file, pinned $expected" >&2
    exit 1
  fi
}
verify "$SRC_TARBALL" "$SRC_SHA256"
verify "$DEPS_TARBALL" "$DEPS_SHA256"

if command -v minisign >/dev/null 2>&1; then
  for f in "$SRC_TARBALL" "$DEPS_TARBALL" SHA256SUMS; do
    curl -sSfL --retry 3 -o "$WORK/dl/$f.minisig" "$BASE_URL/$f.minisig"
    minisign -Vq -P "$MINISIGN_KEY" -m "$WORK/dl/$f" -x "$WORK/dl/$f.minisig"
  done
  echo "fetch: minisign signatures verified"
else
  echo "fetch: minisign not installed; relying on pinned SHA256 only"
fi

tar -xzf "$WORK/dl/$SRC_TARBALL" -C "$WORK/src"
tar -xzf "$WORK/dl/$DEPS_TARBALL" -C "$WORK/deps"
SRC="$WORK/src/libghostty-vt-$GHOSTTY_VERSION"
DEPS="$WORK/deps/libghostty-vt-$GHOSTTY_VERSION-deps"

# --system makes the build offline: every Zig package comes from the verified
# deps tarball. The global cache must start empty (PACKAGING-LIBGHOSTTY.md:
# Zig 0.17 can crash on a cache that already holds a package archive).
echo "fetch: building libghostty-vt $GHOSTTY_VERSION"
# The build asks git for a version and panics when the enclosing repository's
# tag is not a Ghostty tag, so it runs from the temp dir with git kept from
# walking up into ConsoleForge's own checkout.
start=$SECONDS
(cd "$WORK" && GIT_CEILING_DIRECTORIES="$WORK" ZIG_GLOBAL_CACHE_DIR="$WORK/zig-cache" zig build \
  --build-file "$SRC/build.zig" \
  --cache-dir "$WORK/zig-local-cache" \
  --system "$DEPS" \
  --prefix "$WORK/prefix" \
  "${BUILD_FLAGS[@]}")
echo "fetch: build took $((SECONDS - start))s"

if [[ ! -f "$WORK/prefix/lib/$lib_name" ]]; then
  echo "fetch: build did not produce lib/$lib_name" >&2
  exit 1
fi

rm -rf "$OUT_DIR"
mkdir -p "$OUT_DIR"
cp -R "$WORK/prefix/lib" "$WORK/prefix/include" "$OUT_DIR/"
echo "$STAMP" > "$OUT_DIR/.stamp"
echo "fetch: installed to $OUT_DIR"
