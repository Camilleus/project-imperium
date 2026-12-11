#!/usr/bin/env python3
"""Negative verification of the cross-platform probe comparison."""
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

SCRIPT = Path(__file__).with_name("compare_probe_outputs.py")

GOOD = """# imperium-determinism-probe format=1 ticks=2 seeds=1
seed=1 ticks=2
seed=1 tick=0 hash=00000000000000aa
seed=1 tick=1 hash=00000000000000bb
seed=1 final=00000000000000cc
seed=1 stats settlements=1
seed=1 invariants=ok
seed=1 repeatable=yes
"""


def run(files, expect):
    return subprocess.run([sys.executable, str(SCRIPT), *map(str, files), "--expect", str(expect)], capture_output=True, text=True)


class CompareTests(unittest.TestCase):
    def setUp(self):
        self._tmp = tempfile.TemporaryDirectory()
        self.dir = Path(self._tmp.name)

    def tearDown(self):
        self._tmp.cleanup()

    def write(self, name, text):
        p = self.dir / name
        p.write_bytes(text.encode("utf-8"))
        return p

    def test_identical_outputs_pass(self):
        self.assertEqual(run([self.write("a", GOOD), self.write("b", GOOD), self.write("c", GOOD)], 3).returncode, 0)

    def test_crlf_line_endings_do_not_cause_false_mismatch(self):
        self.assertEqual(run([self.write("a", GOOD), self.write("b", GOOD.replace("\n", "\r\n"))], 2).returncode, 0)

    def test_diverging_tick_hash_fails_and_names_the_tick(self):
        r = run([self.write("a", GOOD), self.write("b", GOOD.replace("bb", "bd"))], 2)
        self.assertNotEqual(r.returncode, 0)
        self.assertIn("first divergence at tick 1", r.stderr)

    def test_missing_platform_output_fails(self):
        self.assertNotEqual(run([self.write("a", GOOD)], 3).returncode, 0)

    def test_nonexistent_file_fails(self):
        self.assertNotEqual(run([self.write("a", GOOD), self.dir / "absent"], 2).returncode, 0)

    def test_output_without_tick_hashes_fails(self):
        self.assertNotEqual(run([self.write("a", "# header\n"), self.write("b", "# header\n")], 2).returncode, 0)

    def test_failed_invariant_fails_even_when_outputs_match(self):
        bad = GOOD.replace("invariants=ok", "invariants=tick 3: money not conserved")
        self.assertNotEqual(run([self.write("a", bad), self.write("b", bad)], 2).returncode, 0)

    def test_non_repeatable_run_fails(self):
        bad = GOOD.replace("repeatable=yes", "repeatable=NO")
        self.assertNotEqual(run([self.write("a", bad), self.write("b", bad)], 2).returncode, 0)


if __name__ == "__main__":
    unittest.main()
