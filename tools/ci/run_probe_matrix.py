#!/usr/bin/env python3
"""Runs the probe under different JIT/GC/hardware-intrinsics settings and requires byte-identical output.
usage: run_probe_matrix.py --baseline probe.txt [--workdir DIR] -- <probe command and arguments, without --out>"""
import argparse
import os
import subprocess
import sys
from pathlib import Path

# Each variant changes how the same IL is compiled or collected; none may change the output.
VARIANTS = {
    "tiered-compilation-off": {"DOTNET_TieredCompilation": "0"},
    "tiered-pgo-off": {"DOTNET_TieredPGO": "0"},
    "ready-to-run-off": {"DOTNET_ReadyToRun": "0"},
    "quick-jit-for-loops-off": {"DOTNET_TC_QuickJitForLoops": "0"},
    "osr-immediate": {"DOTNET_OSR_HitLimit": "1", "DOTNET_TC_OnStackReplacement_InitialCounter": "1"},
    "hw-intrinsics-off": {"DOTNET_EnableHWIntrinsic": "0"},
    "gc-server": {"DOTNET_gcServer": "1"},
    "gc-non-concurrent": {"DOTNET_gcConcurrent": "0"},
    "gc-small-gen0": {"DOTNET_GCgen0size": "100000"},
}


def main(argv: list[str]) -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--baseline", type=Path, required=True)
    parser.add_argument("--workdir", type=Path, default=Path("ProbeMatrix"))
    parser.add_argument("command", nargs=argparse.REMAINDER)
    args = parser.parse_args(argv)
    command = [c for c in args.command if c != "--"]
    if not command:
        print("no probe command given", file=sys.stderr)
        return 2
    if not args.baseline.is_file():
        print(f"baseline {args.baseline} is missing", file=sys.stderr)
        return 2

    baseline = args.baseline.read_bytes()
    args.workdir.mkdir(parents=True, exist_ok=True)
    failures = []
    for name, env in VARIANTS.items():
        out = args.workdir / f"{name}.txt"
        result = subprocess.run(command + ["--out", str(out)], env={**os.environ, **env}, capture_output=True, text=True)
        if result.returncode != 0:
            failures.append(f"{name}: probe exited with {result.returncode}: {result.stderr.strip()[:200]}")
        elif not out.is_file() or out.read_bytes() != baseline:
            failures.append(f"{name}: output differs from the baseline")
        else:
            print(f"OK   {name}")
    for f in failures:
        print(f"MATRIX FAILURE: {f}", file=sys.stderr)
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
