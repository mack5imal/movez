"""Tests check-handover.py against a tiny fake repository, so its rules hold without the real documents.

Run: python3 -I -m unittest discover -s windows/scripts/tests
"""
import contextlib
import importlib.util
import io
import os
import shutil
import tempfile
import unittest

HERE = os.path.dirname(os.path.abspath(__file__))
SPEC = importlib.util.spec_from_file_location("check_handover", os.path.join(HERE, "..", "check-handover.py"))
check_handover = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(check_handover)

MUST_PASS = [
    "**[must-pass] A real Teams call defers a break.**",
    "**[must-pass] Two monitors are each covered.**",
    "**[must-pass] Text is crisp at 125% and 150% scaling.**",
    "**[must-pass] SmartScreen steps work.**",
]


def checklist(count=22, first="## Known defects", must_pass=None):
    must_pass = MUST_PASS if must_pass is None else must_pass
    lines = [first, "", "None.", "", "# Title", "", "## Running the exe", "", "1. Copy it.", "", "## Checks", ""]
    for number in range(1, count + 1):
        text = must_pass[number - 1] if number <= len(must_pass) else f"**Check {number}.**"
        lines.append(f"{number}. {text}")
        lines.append("    What you should see.")
    return "\n".join(lines) + "\n"


def decisions(windows_only=6):
    entries = []
    for number in range(1, windows_only + 1):
        # The title of every other entry wraps, as real ones do.
        if number % 2:
            entries.append(f"{number}. **Entry {number} (Windows only).** Why.")
        else:
            entries.append(f"{number}. **Entry {number} that wraps (Windows\n    only).** Why.")
    entries.append(f"{windows_only + 1}. **A shared entry.** It says (Windows only) in its body only.")
    return "\n\n".join(entries) + "\n"


class CheckHandoverTests(unittest.TestCase):
    def make(self, checklist_text=None, decisions_text=None, guide="# Guide\n\n## Commands\n"):
        root = tempfile.mkdtemp()
        self.addCleanup(shutil.rmtree, root)
        os.makedirs(os.path.join(root, "windows"))
        os.makedirs(os.path.join(root, "docs"))
        for path, text in [("windows/TEST-CHECKLIST.md", checklist_text or checklist()),
                           ("docs/DECISIONS.md", decisions_text or decisions()),
                           ("windows/CLAUDE.md", guide)]:
            with open(os.path.join(root, path), "w", encoding="utf-8") as handle:
                handle.write(text)
        return root

    def run_check(self, root):
        with contextlib.redirect_stdout(io.StringIO()) as output:
            code = check_handover.main(["--root", root])
        return code, output.getvalue()

    def test_a_complete_handover_passes(self):
        code, output = self.run_check(self.make())
        self.assertEqual(code, 0, output)
        self.assertIn("22 checklist items", output)
        self.assertIn("6 DECISIONS entries", output)

    def test_too_few_or_too_many_checks_fail(self):
        self.assertEqual(self.run_check(self.make(checklist(count=19)))[0], 1)
        self.assertEqual(self.run_check(self.make(checklist(count=31)))[0], 1)
        self.assertEqual(self.run_check(self.make(checklist(count=30)))[0], 0)

    def test_known_defects_must_come_first(self):
        code, output = self.run_check(self.make(checklist(first="## Notes")))
        self.assertEqual(code, 1)
        self.assertIn("FAIL  first ## heading", output)

    def test_each_must_pass_topic_is_required(self):
        code, output = self.run_check(self.make(checklist(must_pass=MUST_PASS[:3])))
        self.assertEqual(code, 1)
        self.assertIn("must-pass SmartScreen: item missing", output)

    def test_a_windows_only_mention_outside_the_title_does_not_count(self):
        code, output = self.run_check(self.make(decisions_text=decisions(windows_only=5)))
        self.assertEqual(code, 1)
        self.assertIn("5 DECISIONS entries", output)

    def test_the_guide_needs_a_commands_section(self):
        self.assertEqual(self.run_check(self.make(guide="# Guide\n"))[0], 1)


if __name__ == "__main__":
    unittest.main()
