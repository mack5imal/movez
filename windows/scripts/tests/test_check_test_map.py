"""Tests check-test-map.py against a tiny fake repository, so its rules hold without the real tree.

Run: python3 -I -m unittest discover -s windows/scripts/tests
"""
import importlib.util
import json
import os
import tempfile
import unittest

HERE = os.path.dirname(os.path.abspath(__file__))
SPEC = importlib.util.spec_from_file_location("check_test_map", os.path.join(HERE, "..", "check-test-map.py"))
check_test_map = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(check_test_map)

SWIFT_A = """import XCTest

final class AlphaTests: XCTestCase {
    func testOne() {}
    @MainActor func testTwo() throws {}

    private final class Observer: NSObject {
        func testBundleDidFinish(_ bundle: Bundle) {}
    }
}

extension AlphaTests {
    func testThree() {}
}

struct Helper {
    func testNotATest() {}
}
"""

SWIFT_B = """import XCTest

final class BetaTests: XCTestCase {
    func testOnly() {}
}
"""

CSHARP = """namespace Movez.Core.Tests;

public class AlphaTests
{
    [Fact]
    public void testOne() {}

    [Theory]
    [InlineData(1)]
    public async Task testTwo(int value) {}

    public void testThree() {}
}
"""

CSHARP_APP = """namespace Movez.App.Tests.App;

public class BetaTests
{
    [Fact]
    public void testOnly() {}
}
"""


class CheckTestMapTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.root = self.temp.name
        swift = os.path.join(self.root, "Tests", "movezTests")
        tests = os.path.join(self.root, "windows", "tests", "Movez.Core.Tests")
        os.makedirs(swift)
        os.makedirs(tests)
        os.makedirs(os.path.join(self.root, "windows", "parity"))
        self.write(os.path.join(swift, "AlphaTests.swift"), SWIFT_A)
        self.write(os.path.join(swift, "BetaTests.swift"), SWIFT_B)
        self.write(os.path.join(tests, "AlphaTests.cs"), CSHARP)
        self.map_path = os.path.join(self.root, "windows", "parity", "swift-test-map.json")

    def tearDown(self):
        self.temp.cleanup()

    @staticmethod
    def write(path, text):
        with open(path, "w", encoding="utf-8") as handle:
            handle.write(text)

    def run_check(self, mapping, only=None):
        self.write(self.map_path, json.dumps(mapping))
        return check_test_map.check(self.root, self.map_path, only)

    def test_finds_direct_and_extension_members_only(self):
        found = check_test_map.swift_tests(os.path.join(self.root, "Tests", "movezTests"))
        self.assertEqual(found["AlphaTests.swift"], [("AlphaTests", "testOne"), ("AlphaTests", "testTwo"), ("AlphaTests", "testThree")])
        self.assertEqual(found["BetaTests.swift"], [("BetaTests", "testOnly")])

    def test_finds_facts_and_theories_but_not_plain_methods(self):
        found = check_test_map.csharp_tests(os.path.join(self.root, "windows", "tests"))
        self.assertEqual({method for _, _, method in found}, {"testOne", "testTwo"})

    def test_a_fully_mapped_file_passes_with_only(self):
        failures, summary = self.run_check({
            "AlphaTests/testOne": "Movez.Core.Tests.AlphaTests.testOne",
            "AlphaTests/testThree": "n/a: macOS-only",
            "AlphaTests/testTwo": "Movez.Core.Tests.AlphaTests.testTwo",
        }, only=["AlphaTests.swift"])
        self.assertEqual(failures, [])
        self.assertEqual(summary, "mapped 2/3, n/a 1 (33.3%)")

    def test_unmapped_tests_fail(self):
        failures, summary = self.run_check({}, only=["BetaTests.swift"])
        self.assertEqual(failures, ["BetaTests/testOnly: unmapped"])
        self.assertEqual(summary, "mapped 0/1, n/a 0 (0.0%)")

    def test_unknown_swift_key_fails(self):
        failures, _ = self.run_check({"AlphaTests/testMissing": "n/a: gone"}, only=[])
        self.assertIn("AlphaTests/testMissing: no such Swift test", failures)

    def test_missing_csharp_method_fails(self):
        failures, _ = self.run_check({"BetaTests/testOnly": "Movez.Core.Tests.BetaTests.testOnly"}, only=["BetaTests.swift"])
        self.assertEqual(failures, ["BetaTests/testOnly: no [Fact]/[Theory] BetaTests.testOnly in Movez.Core.Tests"])

    def test_a_test_in_the_other_project_fails(self):
        app_tests = os.path.join(self.root, "windows", "tests", "Movez.App.Tests", "App")
        os.makedirs(app_tests)
        self.write(os.path.join(app_tests, "BetaTests.cs"), CSHARP_APP)
        failures, _ = self.run_check({"BetaTests/testOnly": "Movez.Core.Tests.BetaTests.testOnly"}, only=["BetaTests.swift"])
        self.assertEqual(failures, ["BetaTests/testOnly: no [Fact]/[Theory] BetaTests.testOnly in Movez.Core.Tests"])
        failures, _ = self.run_check({"BetaTests/testOnly": "Movez.App.Tests.BetaTests.testOnly"}, only=["BetaTests.swift"])
        self.assertEqual(failures, [])

    def test_plain_method_without_fact_fails(self):
        failures, _ = self.run_check({"AlphaTests/testThree": "Movez.Core.Tests.AlphaTests.testThree"}, only=[])
        self.assertTrue(any("no [Fact]/[Theory]" in failure for failure in failures))

    def test_empty_na_reason_fails(self):
        failures, _ = self.run_check({"BetaTests/testOnly": "n/a:  "}, only=["BetaTests.swift"])
        self.assertEqual(failures, ["BetaTests/testOnly: n/a needs a reason"])

    def test_unsorted_keys_fail(self):
        self.write(self.map_path, '{"BetaTests/testOnly": "n/a: x", "AlphaTests/testOne": "n/a: y"}')
        failures, _ = check_test_map.check(self.root, self.map_path, ["BetaTests.swift"])
        self.assertIn("map keys are not sorted", failures)

    def test_without_only_every_file_and_the_na_limit_apply(self):
        failures, summary = self.run_check({
            "AlphaTests/testOne": "Movez.Core.Tests.AlphaTests.testOne",
            "AlphaTests/testThree": "n/a: macOS-only",
            "AlphaTests/testTwo": "Movez.Core.Tests.AlphaTests.testTwo",
            "BetaTests/testOnly": "n/a: macOS-only",
        })
        self.assertEqual(failures, ["n/a covers more than 15% of the Swift tests"])
        self.assertEqual(summary, "mapped 2/4, n/a 2 (50.0%)")


if __name__ == "__main__":
    unittest.main()
