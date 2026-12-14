#!/usr/bin/env python3
"""Checks that the Windows scheduler writes the same transition reasons as the Mac's.

The transition log is how sleep and idle bugs are read after the fact, and the two apps' logs are
meant to be compared line by line, so every reason string must be byte-identical. This script
extracts the string literals on every line that names a reason (or the `verb` folded into one) from
the Swift scheduler (`Sources/movez/Scheduler/Scheduler*.swift` and `TransitionLog.swift`) and from
its C# port (`windows/src/Movez.Core/Scheduler/Scheduler*.cs` and `TransitionLog.cs`), writes each
interpolation as `{}`, and compares the two as multisets.

It prints every reason with `=` when both sides have it as often, or `-`/`+` for one only in Swift
or only in C#, then `reasons: <n> swift, <m> c#, <k> mismatched`, and exits non-zero on any
mismatch.

Usage: python3 -I windows/scripts/check-reason-strings.py [--root <repo>]
"""
import argparse
import collections
import glob
import os
import re
import sys

REASON_LINE = re.compile(r"reason|verb", re.IGNORECASE)


def swift_literals(line):
    """String literals on a Swift line, each `\\(...)` interpolation written as `{}`."""
    found = []
    i = 0
    while i < len(line):
        if line[i] == '"':
            i, text = swift_string(line, i + 1)
            found.append(text)
        else:
            i += 1
    return found


def swift_string(line, i):
    text = []
    while i < len(line):
        char = line[i]
        if char == "\\" and i + 1 < len(line) and line[i + 1] == "(":
            depth, i = 1, i + 2
            while i < len(line) and depth:
                if line[i] == '"':
                    i, _ = swift_string(line, i + 1)
                    continue
                depth += {"(": 1, ")": -1}.get(line[i], 0)
                i += 1
            text.append("{}")
        elif char == "\\":
            text.append(line[i:i + 2])
            i += 2
        elif char == '"':
            return i + 1, "".join(text)
        else:
            text.append(char)
            i += 1
    return i, "".join(text)


def csharp_literals(line):
    """String literals on a C# line, each `{...}` hole of an interpolated string written as `{}`."""
    found = []
    i = 0
    while i < len(line):
        if line.startswith('$"', i):
            i, text = csharp_string(line, i + 2, interpolated=True)
            found.append(text)
        elif line[i] == '"':
            i, text = csharp_string(line, i + 1, interpolated=False)
            found.append(text)
        else:
            i += 1
    return found


def csharp_string(line, i, interpolated):
    text = []
    while i < len(line):
        char = line[i]
        if interpolated and line.startswith("{{", i):
            text.append("{")
            i += 2
        elif interpolated and char == "{":
            depth, i = 1, i + 1
            while i < len(line) and depth:
                if line[i] == '"':
                    i, _ = csharp_string(line, i + 1, interpolated=False)
                    continue
                depth += {"{": 1, "}": -1}.get(line[i], 0)
                i += 1
            text.append("{}")
        elif char == "\\":
            text.append(line[i:i + 2])
            i += 2
        elif char == '"':
            return i + 1, "".join(text)
        else:
            text.append(char)
            i += 1
    return i, "".join(text)


def collect(paths, extract):
    reasons = collections.Counter()
    for path in paths:
        with open(path, encoding="utf-8") as handle:
            for line in handle:
                code = line.strip()
                if code.startswith("//") or not REASON_LINE.search(code):
                    continue
                reasons.update(extract(code))
    return reasons


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--root", default=os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
    root = os.path.abspath(parser.parse_args().root)

    swift_dir = os.path.join(root, "Sources", "movez", "Scheduler")
    csharp_dir = os.path.join(root, "windows", "src", "Movez.Core", "Scheduler")
    swift = collect(sorted(glob.glob(os.path.join(swift_dir, "Scheduler*.swift")))
                    + [os.path.join(swift_dir, "TransitionLog.swift")], swift_literals)
    csharp = collect(sorted(glob.glob(os.path.join(csharp_dir, "Scheduler*.cs")))
                     + [os.path.join(csharp_dir, "TransitionLog.cs")], csharp_literals)

    mismatched = 0
    for reason in sorted(set(swift) | set(csharp)):
        if swift[reason] == csharp[reason]:
            mark = "="
        else:
            mismatched += 1
            mark = "-" if swift[reason] > csharp[reason] else "+"
        print(f"{mark} {swift[reason]}x swift {csharp[reason]}x c#  {reason!r}")
    print(f"reasons: {sum(swift.values())} swift, {sum(csharp.values())} c#, {mismatched} mismatched")
    return 1 if mismatched or not swift else 0


if __name__ == "__main__":
    sys.exit(main())
