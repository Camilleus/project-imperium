#!/usr/bin/env python3
"""Negative verification of the CI test gate: it must fail when tests are missing."""
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

GATE = Path(__file__).with_name("check_test_count.py")

TRX = """<?xml version="1.0" encoding="utf-8"?>
<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
  <ResultSummary outcome="Completed">
    <Counters total="{total}" executed="{executed}" passed="{passed}" failed="{failed}" />
  </ResultSummary>
</TestRun>
"""


def run_gate(directory: Path, minimum: int, min_projects: int = 1) -> subprocess.CompletedProcess:
    return subprocess.run(
        [sys.executable, str(GATE), str(directory), "--min-tests", str(minimum), "--min-projects", str(min_projects)],
        capture_output=True,
        text=True,
    )


class GateTests(unittest.TestCase):
    def setUp(self) -> None:
        self._tmp = tempfile.TemporaryDirectory()
        self.dir = Path(self._tmp.name)

    def tearDown(self) -> None:
        self._tmp.cleanup()

    def write(self, name: str, total: int, executed: int, passed: int, failed: int = 0) -> None:
        (self.dir / name).write_text(TRX.format(total=total, executed=executed, passed=passed, failed=failed))

    def test_passes_when_enough_tests_ran(self) -> None:
        self.write("a.trx", 10, 10, 10)
        self.assertEqual(run_gate(self.dir, 10).returncode, 0)

    def test_fails_when_results_directory_is_missing(self) -> None:
        self.assertNotEqual(run_gate(self.dir / "absent", 1).returncode, 0)

    def test_fails_when_no_trx_files_exist(self) -> None:
        self.assertNotEqual(run_gate(self.dir, 1).returncode, 0)

    def test_fails_when_zero_tests_executed(self) -> None:
        self.write("a.trx", 0, 0, 0)
        result = run_gate(self.dir, 0)
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("zero tests executed", result.stderr)

    def test_fails_below_minimum(self) -> None:
        self.write("a.trx", 9, 9, 9)
        self.assertNotEqual(run_gate(self.dir, 10).returncode, 0)

    def test_fails_when_one_assembly_has_zero_tests(self) -> None:
        self.write("a.trx", 50, 50, 50)
        self.write("b.trx", 0, 0, 0)
        self.assertNotEqual(run_gate(self.dir, 10).returncode, 0)

    def test_fails_when_tests_are_skipped(self) -> None:
        self.write("a.trx", 12, 10, 10)
        self.assertNotEqual(run_gate(self.dir, 10).returncode, 0)

    def test_fails_when_a_test_failed(self) -> None:
        self.write("a.trx", 12, 12, 11, 1)
        self.assertNotEqual(run_gate(self.dir, 10).returncode, 0)

    def test_fails_when_expected_project_count_is_not_met(self) -> None:
        self.write("a.trx", 50, 50, 50)
        self.assertNotEqual(run_gate(self.dir, 10, min_projects=2).returncode, 0)

    def test_fails_on_corrupt_trx(self) -> None:
        (self.dir / "a.trx").write_text("<not xml")
        self.assertNotEqual(run_gate(self.dir, 1).returncode, 0)


if __name__ == "__main__":
    unittest.main()
