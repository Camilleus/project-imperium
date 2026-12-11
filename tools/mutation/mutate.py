#!/usr/bin/env python3
"""Manual mutation testing. Never touches the working tree: each worker runs in its own copy under a temp directory.
usage: mutate.py [--workers N] [--filter PREFIX ...] [--out results.json]"""
import argparse, concurrent.futures as cf, json, os, re, shutil, subprocess, sys, tempfile
from pathlib import Path

sys.path.insert(0, str(Path(__file__).parent))
from mutants import MUTANTS, EQUIVALENT, BY_DESIGN

ROOT = Path(__file__).resolve().parents[2]
ENV = dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_NOLOGO="1")
ENV["PATH"] = str(Path.home() / ".dotnet") + os.pathsep + ENV["PATH"]


def copy_repo(dest: Path) -> None:
    shutil.copytree(ROOT, dest, ignore=shutil.ignore_patterns("bin", "obj", ".git", "TestResults", "__pycache__"))


def sh(cwd, *cmd, timeout=900):
    return subprocess.run(cmd, cwd=cwd, env=ENV, capture_output=True, text=True, timeout=timeout)


def run_tests(cwd):
    r = sh(cwd, "dotnet", "test", "Imperium.sln", "--nologo")
    out = r.stdout + r.stderr
    failed = sorted(set(re.findall(r"^\s+Failed (\S+)", out, re.M)))
    crashed = "Test host process crashed" in out or "test run was aborted" in out
    if re.search(r": error (CS|RS|CA|xUnit)", out) and not failed and not crashed and r.returncode != 0:
        return "INVALID", ["build error"]
    if failed or crashed or r.returncode != 0:
        return "KILLED", failed[:3] + (["host crash"] if crashed else [])
    return "SURVIVED", []


def probe(cwd, seeds="1,2,3,42", ticks="3600"):
    dll = cwd / "src/Imperium.DeterminismProbe/bin/Debug/net10.0/Imperium.DeterminismProbe.dll"
    r = sh(cwd, "dotnet", str(dll), "--seeds", seeds, "--ticks", ticks, timeout=600)
    return [l for l in r.stdout.splitlines() if " final=" in l or "invariants=" in l]


def worker(args):
    idx, batch = args
    work = Path(tempfile.mkdtemp(prefix=f"imperium-mut{idx}-"))
    try:
        copy_repo(work / "r")
        cwd = work / "r"
        sh(cwd, "dotnet", "build", "Imperium.sln", "--nologo", "-v", "q")
        base = probe(cwd)
        results = []
        for name, f, old, new in batch:
            path = cwd / f
            src = path.read_text()
            key = name.split()[0]
            if src.count(old) != 1:
                results.append({"m": name, "verdict": "INVALID", "detail": f"pattern occurs {src.count(old)}x"})
                continue
            path.write_text(src.replace(old, new))
            try:
                st, det = run_tests(cwd)
                changed = None if st == "INVALID" else probe(cwd) != base
            finally:
                path.write_text(src)
            verdict = st
            if key.startswith("V") and st == "INVALID":
                verdict = "KILLED (build error)"
            if st == "SURVIVED":
                verdict = ("EQUIVALENT: " + EQUIVALENT[key]) if key in EQUIVALENT else ("BY-DESIGN: " + BY_DESIGN[key]) if key in BY_DESIGN else "SURVIVED (real gap)"
            results.append({"m": name, "verdict": verdict, "failing": det, "probe_changed": changed})
        return results
    finally:
        shutil.rmtree(work, ignore_errors=True)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--workers", type=int, default=4)
    ap.add_argument("--filter", nargs="*", default=[])
    ap.add_argument("--out")
    a = ap.parse_args()
    sel = [m for m in MUTANTS if not a.filter or any(m[0].split()[0] == p for p in a.filter)]
    batches = [(i, sel[i::a.workers]) for i in range(a.workers) if sel[i::a.workers]]
    results = []
    with cf.ThreadPoolExecutor(len(batches)) as ex:
        for r in ex.map(worker, batches):
            results.extend(r)
    results.sort(key=lambda r: r["m"])
    for r in results:
        print(f"{r['verdict'][:40]:40} {r['m']}")
    gaps = [r for r in results if r["verdict"].startswith(("SURVIVED", "INVALID"))]
    killed = sum(r["verdict"] == "KILLED" for r in results)
    print(f"killed={killed} total={len(results)} real-gaps-or-invalid={len(gaps)}")
    if a.out:
        Path(a.out).write_text(json.dumps(results, indent=1))
    return 1 if gaps else 0


if __name__ == "__main__":
    sys.exit(main())
