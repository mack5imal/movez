#!/usr/bin/env python3
"""Checks that the Windows port's hand-over documents say what the owner needs to test it.

- windows/TEST-CHECKLIST.md opens with `## Known defects` as its first `##` heading;
- its `## Checks` section has 20 to 30 numbered items;
- exactly four of them carry the `[must-pass]` marker, and between them they name a real call, two
  monitors, display scaling and SmartScreen;
- docs/DECISIONS.md has at least six entries whose bold title contains "(Windows only)";
- windows/CLAUDE.md has a `## Commands` section.

It prints one line per check, `ok` or `FAIL`, and exits 1 if any failed.

Usage: python3 -I windows/scripts/check-handover.py [--root <repo>]
"""
import argparse
import os
import re
import sys

CHECKS_MIN = 20
CHECKS_MAX = 30
MUST_PASS_COUNT = 4
WINDOWS_ONLY_MIN = 6
MUST_PASS_MARKER = "[must-pass]"
# What each of the four must-pass items is about, by words its text must contain.
MUST_PASS_TOPICS = {
    "a real Teams or Zoom call": re.compile(r"\b(Teams|Zoom)\b"),
    "two monitors": re.compile(r"\btwo monitors\b", re.IGNORECASE),
    "125% and 150% scaling": re.compile(r"125%.*150%", re.DOTALL),
    "SmartScreen": re.compile(r"\bSmartScreen\b"),
}
NUMBERED_ITEM = re.compile(r"^(\d+)\.\s")
DECISION_START = re.compile(r"^\d+\.\s+\*\*")


def read(path):
    with open(path, encoding="utf-8") as handle:
        return handle.read()


def section(lines, heading):
    """Returns the lines under `heading` up to the next heading of the same or a higher level."""
    level = len(heading) - len(heading.lstrip("#"))
    inside = False
    found = []
    for line in lines:
        match = re.match(r"^(#+)\s", line)
        if inside and match and len(match.group(1)) <= level:
            break
        if inside:
            found.append(line)
        if line.strip() == heading:
            inside = True
    return found if inside else None


def checklist_items(lines):
    """Returns the text of each numbered item in the Checks section, continuation lines included."""
    body = section(lines, "## Checks")
    if body is None:
        return None
    items = []
    for line in body:
        if NUMBERED_ITEM.match(line):
            items.append(line)
        elif items and line.startswith("    "):
            items[-1] += " " + line.strip()
    return items


def windows_only_titles(text):
    """Returns the bold lead sentence of every numbered DECISIONS entry that says "(Windows only)"."""
    titles = []
    lines = text.splitlines()
    for index, line in enumerate(lines):
        if not DECISION_START.match(line):
            continue
        # The title runs from the opening ** to the closing one, which may be on a later line.
        joined = line
        following = index + 1
        while joined.count("**") < 2 and following < len(lines):
            joined += " " + lines[following].strip()
            following += 1
        title = joined.split("**")[1] if joined.count("**") >= 2 else ""
        if "(Windows only)" in title:
            titles.append(title)
    return titles


def run(root):
    results = []

    checklist_path = os.path.join(root, "windows", "TEST-CHECKLIST.md")
    if not os.path.exists(checklist_path):
        return [(False, "windows/TEST-CHECKLIST.md is missing")]
    lines = read(checklist_path).splitlines()

    headings = [line.strip() for line in lines if re.match(r"^##\s", line)]
    first = headings[0] if headings else "(none)"
    results.append((first == "## Known defects", f"first ## heading is {first!r}"))

    items = checklist_items(lines)
    if items is None:
        results.append((False, "no '## Checks' section"))
        items = []
    else:
        results.append((CHECKS_MIN <= len(items) <= CHECKS_MAX,
                        f"{len(items)} checklist items (want {CHECKS_MIN}-{CHECKS_MAX})"))

    must_pass = [item for item in items if MUST_PASS_MARKER in item]
    results.append((len(must_pass) == MUST_PASS_COUNT, f"{len(must_pass)} {MUST_PASS_MARKER} items (want {MUST_PASS_COUNT})"))
    for topic, pattern in MUST_PASS_TOPICS.items():
        hits = [NUMBERED_ITEM.match(item).group(1) for item in must_pass if pattern.search(item)]
        results.append((len(hits) > 0, f"must-pass {topic}: item {', '.join(hits) or 'missing'}"))

    decisions_path = os.path.join(root, "docs", "DECISIONS.md")
    titles = windows_only_titles(read(decisions_path)) if os.path.exists(decisions_path) else []
    results.append((len(titles) >= WINDOWS_ONLY_MIN,
                    f"{len(titles)} DECISIONS entries titled (Windows only) (want at least {WINDOWS_ONLY_MIN})"))

    guide_path = os.path.join(root, "windows", "CLAUDE.md")
    has_commands = os.path.exists(guide_path) and any(
        line.strip() == "## Commands" for line in read(guide_path).splitlines())
    results.append((has_commands, "windows/CLAUDE.md has a '## Commands' section"))
    return results


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    default_root = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
    parser.add_argument("--root", default=default_root)
    arguments = parser.parse_args(argv)
    results = run(arguments.root)
    for passed, line in results:
        print(("ok    " if passed else "FAIL  ") + line)
    failed = sum(1 for passed, _ in results if not passed)
    print("handover: " + ("ok" if failed == 0 else f"{failed} failed"))
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
