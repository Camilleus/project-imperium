#!/usr/bin/env python3
"""Negative verification of the JIT/GC matrix runner, with fake probes whose output depends on the environment."""
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

SCRIPT = Path(__file__).with_name("run_probe_matrix.py")

STABLE = "import sys; open(sys.argv[sys.argv.index('--out')+1],'w').write('same\\n')"
DEPENDS_ON_JIT = (
    "import sys, os; out = sys.argv[sys.argv.index('--out')+1];"
    "open(out,'w').write('different\\n' if os.environ.get('DOTNET_TieredPGO') == '0' else 'same\\n')"
)
CRASHES_ON_GC = (
    "import sys, os; out = sys.argv[sys.argv.index('--out')+1];"
    "sys.exit(3) if os.environ.get('DOTNET_gcServer') else open(out,'w').write('same\\n')"
)
WRITES_NOTHING = "pass"


def run(code, baseline_text="same\n", with_baseline=True):
    with tempfile.TemporaryDirectory() as tmp:
        base = Path(tmp) / "base.txt"
        if with_baseline:
            base.write_text(baseline_text)
        return subprocess.run(
            [sys.executable, str(SCRIPT), "--baseline", str(base), "--workdir", str(Path(tmp) / "w"), "--", sys.executable, "-c", code],
            capture_output=True, text=True)


class MatrixTests(unittest.TestCase):
    def test_stable_probe_passes(self):
        self.assertEqual(run(STABLE).returncode, 0)

    def test_environment_dependent_output_fails_and_names_the_variant(self):
        r = run(DEPENDS_ON_JIT)
        self.assertEqual(r.returncode, 1)
        self.assertIn("tiered-pgo-off: output differs", r.stderr)

    def test_crashing_variant_fails(self):
        r = run(CRASHES_ON_GC)
        self.assertEqual(r.returncode, 1)
        self.assertIn("gc-server", r.stderr)

    def test_missing_output_fails(self):
        self.assertEqual(run(WRITES_NOTHING).returncode, 1)

    def test_baseline_mismatch_fails(self):
        self.assertEqual(run(STABLE, baseline_text="other\n").returncode, 1)

    def test_missing_baseline_is_an_error(self):
        self.assertEqual(run(STABLE, with_baseline=False).returncode, 2)


if __name__ == "__main__":
    unittest.main()
