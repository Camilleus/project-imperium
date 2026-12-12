#!/usr/bin/env python3
"""Compares determinism probe outputs produced on different platforms; reports the first diverging tick per seed."""
import argparse
import re
import sys
from pathlib import Path

TICK = re.compile(r"^seed=(\d+) tick=(\d+) hash=([0-9a-f]{16})$")


def load(path: Path) -> list[str]:
    return path.read_text(encoding="utf-8").replace("\r\n", "\n").split("\n")


def first_divergences(reference: list[str], other: list[str]) -> list[str]:
    ref_ticks = {(m[1], m[2]): m[3] for m in map(TICK.match, reference) if m}
    other_ticks = {(m[1], m[2]): m[3] for m in map(TICK.match, other) if m}
    findings, seen_seeds = [], set()
    for key in sorted(set(ref_ticks) | set(other_ticks), key=lambda k: (int(k[0]), int(k[1]))):
        if ref_ticks.get(key) != other_ticks.get(key) and key[0] not in seen_seeds:
            seen_seeds.add(key[0])
            findings.append(f"seed {key[0]}: first divergence at tick {key[1]} ({ref_ticks.get(key)} vs {other_ticks.get(key)})")
    return findings


def main(argv: list[str]) -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("files", nargs="+", type=Path)
    parser.add_argument("--expect", type=int, required=True, help="exact number of platform outputs required")
    args = parser.parse_args(argv)

    errors = []
    if len(args.files) != args.expect:
        errors.append(f"expected {args.expect} probe outputs, got {len(args.files)}")
    contents = {}
    for f in args.files:
        if not f.is_file():
            errors.append(f"{f}: missing")
            continue
        lines = load(f)
        if sum(1 for l in lines if TICK.match(l)) == 0:
            errors.append(f"{f}: contains no tick hashes")
        if any(l.endswith("repeatable=NO") or (l.startswith("seed=") and "invariants=" in l and not l.endswith("invariants=ok")) for l in lines):
            errors.append(f"{f}: probe reported a failed invariant or non-repeatable run")
        contents[f] = lines

    if contents:
        reference_path = next(iter(contents))
        for path, lines in contents.items():
            if lines != contents[reference_path]:
                errors.append(f"{path} differs from {reference_path}")
                errors.extend(f"  {d}" for d in first_divergences(contents[reference_path], lines))
                if not first_divergences(contents[reference_path], lines):
                    errors.append("  tick hashes are identical; differing lines are in header/stats")

    for e in errors:
        print(f"PROBE MISMATCH: {e}", file=sys.stderr)
    if not errors:
        print(f"OK: {len(contents)} platform outputs are byte-identical ({sum(1 for l in next(iter(contents.values())) if TICK.match(l))} tick hashes)")
    return 1 if errors else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
