#!/usr/bin/env python3
"""Checks windows/parity/swift-test-map.json, which ties every Swift test to its C# port.

Each Swift test method is ported as a C# test with the same class and method name, so the map is
mechanical, and this script keeps it honest:

- every key, "<SwiftClass>/<swiftMethod>", names a real test method in Tests/movezTests;
- every C# value names a [Fact] or [Theory] method that exists under windows/tests (the last two
  segments of the name are its class and method; the first must be Movez.Core.Tests or
  Movez.App.Tests);
- every "n/a: <reason>" value gives a reason;
- the keys are sorted, so the file diffs cleanly;
- every Swift test in scope is mapped. `--only A.swift,B.swift` limits that to those files, for the
  phases that port a few files at a time. With no `--only` every file is in scope and at most 15%
  of the tests may be n/a.

It prints any failures, then `mapped <m>/<t>, n/a <k> (<pct>%)` for the tests in scope, and exits
non-zero on any failure.

Usage: python3 -I windows/scripts/check-test-map.py [--only A.swift,B.swift] [--root <repo>]
"""
import argparse
import json
import os
import re
import sys

SWIFT_TOP_LEVEL = re.compile(r"^(?:(?:public|internal|private|fileprivate|final|open)\s+)*"
                             r"(class|struct|enum|extension|actor|protocol)\s+(\w+)(?:\s*:\s*([^{]*))?")
SWIFT_TEST = re.compile(r"^    (?:@\w+\s+)*(?:override\s+)?func (test\w+)\(")
CS_NAMESPACE = re.compile(r"^\s*namespace\s+([\w.]+)")
CS_CLASS = re.compile(r"\bclass\s+(\w+)")
CS_TEST_ATTRIBUTE = re.compile(r"\[\s*(?:Xunit\.)?(Fact|Theory)\b")
CS_METHOD = re.compile(r"\b(?:void|Task|ValueTask)\s+(\w+)\s*\(")
CS_PREFIXES = ("Movez.Core.Tests.", "Movez.App.Tests.")
NA_PREFIX = "n/a:"
NA_LIMIT_PERCENT = 15


def swift_tests(swift_dir):
    """Returns {file name: [(class, method)]} for every XCTestCase test method.

    A method belongs to the type declared most recently at the top level of its file, and counts
    when that type is an XCTestCase subclass or an extension of one. Only direct members (four
    spaces in) count, so a helper type's `testBundleDidFinish` nested deeper is left out.
    """
    sources = {}
    for name in sorted(os.listdir(swift_dir)):
        if name.endswith(".swift"):
            with open(os.path.join(swift_dir, name), encoding="utf-8") as handle:
                sources[name] = handle.read().splitlines()

    test_classes = set()
    for lines in sources.values():
        for line in lines:
            match = SWIFT_TOP_LEVEL.match(line)
            if match and match.group(1) == "class" and "XCTestCase" in (match.group(3) or ""):
                test_classes.add(match.group(2))

    found = {}
    for name, lines in sources.items():
        current = None
        for line in lines:
            match = SWIFT_TOP_LEVEL.match(line)
            if match:
                kind, type_name = match.group(1), match.group(2)
                current = type_name if kind in ("class", "extension") and type_name in test_classes else None
                continue
            test = SWIFT_TEST.match(line)
            if test and current:
                found.setdefault(name, []).append((current, test.group(1)))
    return found


def csharp_tests(cs_dir):
    """Returns the set of (namespace, class, method) for every [Fact]/[Theory] under cs_dir."""
    found = set()
    for folder, dirs, files in os.walk(cs_dir):
        dirs[:] = [d for d in dirs if d not in ("bin", "obj")]
        for name in files:
            if not name.endswith(".cs"):
                continue
            namespace, current_class, pending = "", None, False
            with open(os.path.join(folder, name), encoding="utf-8") as handle:
                for line in handle:
                    match = CS_NAMESPACE.match(line)
                    if match:
                        namespace = match.group(1)
                    match = CS_CLASS.search(line)
                    if match and not line.lstrip().startswith("//"):
                        current_class = match.group(1)
                    if CS_TEST_ATTRIBUTE.search(line):
                        pending = True
                    if pending:
                        match = CS_METHOD.search(line)
                        if match and current_class:
                            found.add((namespace, current_class, match.group(1)))
                            pending = False
    return found


def check(root, map_path, only):
    failures = []
    swift = swift_tests(os.path.join(root, "Tests", "movezTests"))
    all_swift = {f"{cls}/{method}" for tests in swift.values() for cls, method in tests}
    csharp = csharp_tests(os.path.join(root, "windows", "tests"))
    # A test is found only together with its namespace, because the map uses the project prefix to
    # tell Mac-runnable core tests from Windows-only app tests, so a value naming the wrong project
    # must fail even when a test of that class and method exists in the other one.
    csharp_namespaces = {}
    for namespace, cls, method in csharp:
        csharp_namespaces.setdefault((cls, method), set()).add(namespace)

    if os.path.exists(map_path):
        with open(map_path, encoding="utf-8") as handle:
            raw = handle.read()
        try:
            mapping = json.loads(raw)
        except json.JSONDecodeError as error:
            return [f"map is not valid JSON: {error}"], "mapped 0/0, n/a 0 (0%)"
        if not isinstance(mapping, dict):
            return ["map must be a JSON object"], "mapped 0/0, n/a 0 (0%)"
        keys = list(mapping)
        if keys != sorted(keys):
            failures.append("map keys are not sorted")
    else:
        mapping = {}

    for key, value in mapping.items():
        if key not in all_swift:
            failures.append(f"{key}: no such Swift test")
        if not isinstance(value, str):
            failures.append(f"{key}: value must be a string")
            continue
        if value.startswith(NA_PREFIX):
            if not value[len(NA_PREFIX):].strip():
                failures.append(f"{key}: n/a needs a reason")
            continue
        parts = value.split(".")
        if not value.startswith(CS_PREFIXES) or len(parts) < 4:
            failures.append(f"{key}: '{value}' is not a Movez.Core.Tests or Movez.App.Tests test name")
        else:
            project = ".".join(parts[:3])
            namespaces = csharp_namespaces.get((parts[-2], parts[-1]), set())
            if not any(ns == project or ns.startswith(project + ".") for ns in namespaces):
                failures.append(f"{key}: no [Fact]/[Theory] {parts[-2]}.{parts[-1]} in {project}")

    if only:
        missing_files = [name for name in only if name not in swift]
        failures.extend(f"{name}: no Swift tests found in Tests/movezTests" for name in missing_files)
        in_scope = [test for name in only for test in swift.get(name, [])]
    else:
        in_scope = [test for tests in swift.values() for test in tests]

    total = len(in_scope)
    mapped = not_applicable = 0
    for cls, method in in_scope:
        key = f"{cls}/{method}"
        value = mapping.get(key)
        if value is None:
            failures.append(f"{key}: unmapped")
        elif isinstance(value, str) and value.startswith(NA_PREFIX):
            not_applicable += 1
        else:
            mapped += 1

    if not only and not_applicable * 100 > NA_LIMIT_PERCENT * total:
        failures.append(f"n/a covers more than {NA_LIMIT_PERCENT}% of the Swift tests")

    percent = 0.0 if total == 0 else round(not_applicable * 100 / total, 1)
    return failures, f"mapped {mapped}/{total}, n/a {not_applicable} ({percent}%)"


def main(argv):
    parser = argparse.ArgumentParser(description="Check the Swift-to-C# test map.")
    parser.add_argument("--only", help="comma-separated Swift test files that must be fully mapped")
    parser.add_argument("--root", help="repository root (defaults to this script's repository)")
    parser.add_argument("--map", help="map file (defaults to windows/parity/swift-test-map.json)")
    args = parser.parse_args(argv)

    root = args.root or os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
    map_path = args.map or os.path.join(root, "windows", "parity", "swift-test-map.json")
    only = [name.strip() for name in args.only.split(",") if name.strip()] if args.only else None

    failures, summary = check(root, map_path, only)
    for failure in failures:
        sys.stdout.write(f"check-test-map: {failure}\n")
    sys.stdout.write(summary + "\n")
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
