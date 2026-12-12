#!/usr/bin/env python3
"""CI test gate: fails when TRX results show too few, skipped or failing tests."""
import argparse
import json
import re
import sys
import xml.etree.ElementTree as ET
from pathlib import Path


def counters(trx: Path) -> dict:
    root = ET.parse(trx).getroot()
    element = next((e for e in root.iter() if e.tag.endswith("Counters")), None)
    if element is None:
        raise ValueError(f"{trx}: no Counters element")
    return {k: int(element.get(k, "0")) for k in ("total", "executed", "passed", "failed")}


def class_counts(trx: Path) -> dict:
    """Executed test cases per test class, from the UnitTestResult entries (theory rows are separate cases)."""
    counts: dict = {}
    for e in ET.parse(trx).getroot().iter():
        if e.tag.endswith("UnitTestResult") and e.get("outcome") == "Passed":
            owner = re.sub(r"\(.*", "", e.get("testName", "")).rsplit(".", 1)[0]
            counts[owner] = counts.get(owner, 0) + 1
    return counts


def main(argv: list[str]) -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("results_dir", type=Path)
    parser.add_argument("--min-tests", type=int, required=True, help="minimum total executed tests across all TRX files")
    parser.add_argument("--min-projects", type=int, default=1, help="minimum number of TRX files (test assemblies)")
    parser.add_argument("--manifest", type=Path, help="JSON {class: minimum passed cases}; every listed class must be present")
    args = parser.parse_args(argv)

    files = sorted(args.results_dir.rglob("*.trx")) if args.results_dir.is_dir() else []
    errors: list[str] = []
    total = executed = passed = failed = 0

    if len(files) < args.min_projects:
        errors.append(f"found {len(files)} TRX file(s) in '{args.results_dir}', expected at least {args.min_projects}")

    for trx in files:
        try:
            c = counters(trx)
        except (ET.ParseError, ValueError) as ex:
            errors.append(f"{trx}: unreadable ({ex})")
            continue
        print(f"{trx.name}: total={c['total']} executed={c['executed']} passed={c['passed']} failed={c['failed']}")
        if c["executed"] == 0:
            errors.append(f"{trx.name}: zero tests executed")
        if c["executed"] != c["total"]:
            errors.append(f"{trx.name}: {c['total'] - c['executed']} test(s) were not executed (skipped or disabled)")
        total += c["total"]
        executed += c["executed"]
        passed += c["passed"]
        failed += c["failed"]

    if args.manifest is not None:
        expected = json.loads(args.manifest.read_text(encoding="utf-8"))
        actual: dict = {}
        for trx in files:
            for owner, n in class_counts(trx).items():
                actual[owner] = actual.get(owner, 0) + n
        for owner, minimum in sorted(expected.items()):
            if actual.get(owner, 0) < minimum:
                errors.append(f"test class {owner}: {actual.get(owner, 0)} passed, manifest requires at least {minimum}")
        for owner in sorted(set(actual) - set(expected)):
            print(f"NOTE: test class {owner} is not in the manifest", file=sys.stderr)

    if failed:
        errors.append(f"{failed} test(s) failed")
    if executed < args.min_tests:
        errors.append(f"executed {executed} tests, minimum is {args.min_tests}")

    print(f"TOTAL: total={total} executed={executed} passed={passed} failed={failed} (minimum {args.min_tests})")
    for e in errors:
        print(f"GATE FAILURE: {e}", file=sys.stderr)
    return 1 if errors else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
