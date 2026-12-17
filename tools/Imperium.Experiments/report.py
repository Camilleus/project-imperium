#!/usr/bin/env python3
"""Summarise a directory of experiment runs into one markdown report (TEON-0158).

usage: report.py RUNS_DIR BASELINE_NAME OUT.md

For every <name>.seeds.csv: median [p10-p90] and standard deviation across seeds of the headline metrics, the paired median difference against the baseline
(same seeds, 2000-resample bootstrap, same verdict rule as paired.py), and the number of countries ending below 50% / 10% of their starting population.
For the baseline and every variant also a per-country table (countries 1..4 analysed separately) from <name>.countries.csv.
"""
import csv
import statistics
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).parent))
from paired import bootstrap_median, load  # noqa: E402

HEAD = [
    ("pop_ratio_end", "population end/start"),
    ("employment_y11_20", "employed / workforce"),
    ("active_work_y11_20", "active / workforce"),
    ("needs_y11_20", "needs satisfaction (unweighted mean)"),
    ("capacity_utilization_y11_20", "capacity utilisation (all capacity)"),
    ("income_over_basket", "household income / basket cost"),
]


def q(values, p):
    s = sorted(values)
    pos = p * (len(s) - 1)
    lo, hi = int(pos), min(int(pos) + 1, len(s) - 1)
    return s[lo] + (s[hi] - s[lo]) * (pos - lo)


def rows(path):
    with open(path, newline="") as f:
        return list(csv.DictReader(f))


def main(runs, base, out):
    runs = Path(runs)
    names = sorted(p.name[: -len(".seeds.csv")] for p in runs.glob("*.seeds.csv"))
    names = [base] + [n for n in names if n != base]
    ref = load(runs / f"{base}.seeds.csv")
    md = ["# Experiment results (TEON-0158)\n", f"Reference: `{base}`. Seeds are matched pairwise; differences are variant minus reference. Verdict rule as in `paired.py`.\n"]
    md.append("## Headline metrics, median [p10 - p90] (sd) over seeds\n")
    md.append("| variant | seeds | " + " | ".join(label for _, label in HEAD) + " | countries <50% / <10% (of 4 x seeds) | ledger violations |")
    md.append("|---|---|" + "---|" * len(HEAD) + "---|---|")
    for n in names:
        r = load(runs / f"{n}.seeds.csv")
        cells = []
        for key, _ in HEAD:
            v = [float(x[key]) for x in r.values()]
            cells.append(f"{q(v, .5):.3f} [{q(v, .1):.3f} - {q(v, .9):.3f}] ({statistics.pstdev(v):.3f})")
        c = rows(runs / f"{n}.countries.csv")
        below50 = sum(1 for x in c if float(x["pop_ratio_end"]) < 0.5)
        below10 = sum(1 for x in c if float(x["pop_ratio_end"]) < 0.1)
        viol = sum(float(x["ledger_violations"]) for x in r.values())
        md.append(f"| {n} | {len(r)} | " + " | ".join(cells) + f" | {below50} / {below10} | {viol:.0f} |")
    md.append("\n## Paired differences against the reference (median of per-seed differences, 95% bootstrap CI, up/down seeds)\n")
    md.append("| variant | metric | median diff | 95% CI | up/down | verdict |")
    md.append("|---|---|---|---|---|---|")
    for n in names[1:]:
        r = load(runs / f"{n}.seeds.csv")
        common = sorted(set(ref) & set(r))
        for key, label in HEAD[:4]:
            diffs = [float(r[s][key]) - float(ref[s][key]) for s in common]
            lo, hi = bootstrap_median(diffs)
            up = sum(d > 1e-9 for d in diffs)
            down = sum(d < -1e-9 for d in diffs)
            same = max(up, down) / (up + down) if up + down else 0
            clear = (lo > 0 or hi < 0) and same >= 0.7
            verdict = ("clear " + ("rise" if statistics.median(diffs) > 0 else "fall")) if clear else "not distinguishable"
            md.append(f"| {n} | {label} | {statistics.median(diffs):+.4f} | [{lo:+.4f}, {hi:+.4f}] | {up}/{down} | {verdict} |")
    md.append("\n## Per country (countries analysed separately), median over seeds of pop end/start, needs, employment; countries below 50% of start\n")
    md.append("| variant | country 1 | country 2 | country 3 | country 4 |")
    md.append("|---|---|---|---|---|")
    for n in names:
        c = rows(runs / f"{n}.countries.csv")
        cells = []
        for k in "1234":
            sub = [x for x in c if x["country"].split(".")[0] == k]
            pop = statistics.median(float(x["pop_ratio_end"]) for x in sub)
            nd = statistics.median(float(x["needs_y11_20"]) for x in sub)
            em = statistics.median(float(x["employment_y11_20"]) for x in sub)
            col = sum(float(x["pop_ratio_end"]) < 0.5 for x in sub)
            cells.append(f"{pop:.2f} / {nd:.2f} / {em:.2f} ({col})")
        md.append(f"| {n} | " + " | ".join(cells) + " |")
    Path(out).write_text("\n".join(md) + "\n")


if __name__ == "__main__":
    main(*sys.argv[1:4])
