#!/usr/bin/env python3
"""Print TextUtils.EmojiVariationBases from Unicode's emoji-variation-sequences.txt.

Usage: tools/unicode/emoji-vs-bases.py path/to/emoji-variation-sequences.txt

The file must be the version libghostty-vt was built with (its uucode dependency's
ucd/emoji/emoji-variation-sequences.txt), so VS15/VS16 widths agree with the
differential tests. Output: C# [start, end] pairs of consecutive base code points.
"""
import sys

bases = set()
version = "?"
with open(sys.argv[1], encoding="utf-8") as f:
    for line in f:
        if line.startswith("# Version:"):
            version = line.split(":", 1)[1].strip()
        line = line.split("#", 1)[0].strip()
        if not line:
            continue
        seq = line.split(";", 1)[0].split()
        if len(seq) == 2 and seq[1] in ("FE0E", "FE0F"):
            bases.add(int(seq[0], 16))

ranges = []
for cp in sorted(bases):
    if ranges and ranges[-1][1] == cp - 1:
        ranges[-1][1] = cp
    else:
        ranges.append([cp, cp])

print(f"    // emoji-variation-sequences.txt, Unicode {version}: {len(bases)} bases, {len(ranges)} ranges.")
items = [f"0x{a:05X}, 0x{b:05X}," for a, b in ranges]
for i in range(0, len(items), 6):
    print("        " + " ".join(items[i:i + 6]))
