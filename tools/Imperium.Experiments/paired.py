#!/usr/bin/env python3
"""Paired comparison of experiment variants against a reference, on identical seeds.

usage: paired.py REF_SEEDS.csv VARIANT_SEEDS.csv [VARIANT_SEEDS.csv ...] [-m metric1,metric2,...]

Each CSV is a <name>.seeds.csv written by Imperium.Experiments. Rows are matched on the `seed` column and only seeds present in both files are used.
For every metric it prints the median per-seed difference (variant minus reference), a 95% bootstrap interval of that median
(2000 resamples, fixed generator, so the output is reproducible), and how many seeds moved up and down. A difference is called
"clear" only when the interval excludes zero AND at least 70% of the non-tied seeds move the same way.
"""
import csv
import random
import statistics
import sys
from pathlib import Path

DEFAULT = ["pop_ratio_end", "employment_y11_20", "needs_y11_20", "money_share_households", "money_share_companies", "money_share_treasury", "treasury_per_capita_late"]


def load(path):
    with open(path, newline="") as f:
        return {int(float(r["seed"])): r for r in csv.DictReader(f)}


def bootstrap_median(diffs, resamples=2000):
    rng = random.Random(20261217)
    n = len(diffs)
    meds = sorted(statistics.median([diffs[rng.randrange(n)] for _ in range(n)]) for _ in range(resamples))
    return meds[int(0.025 * resamples)], meds[int(0.975 * resamples) - 1]


def main(argv):
    metrics = DEFAULT
    if "-m" in argv:
        i = argv.index("-m")
        metrics = argv[i + 1].split(",")
        argv = argv[:i] + argv[i + 2:]
    ref = load(argv[0])
    print("| variant | seeds | metric | reference median | variant median | median diff | 95% CI of median diff | up/down | verdict |")
    print("|---|---|---|---|---|---|---|---|---|")
    for path in argv[1:]:
        var = load(path)
        name = Path(path).name.replace(".seeds.csv", "")
        common = sorted(set(ref) & set(var))
        for m in metrics:
            a = [float(ref[s][m]) for s in common]
            b = [float(var[s][m]) for s in common]
            diffs = [y - x for x, y in zip(a, b)]
            lo, hi = bootstrap_median(diffs)
            up = sum(1 for d in diffs if d > 1e-9)
            down = sum(1 for d in diffs if d < -1e-9)
            moved = up + down
            same_way = max(up, down) / moved if moved else 0
            clear = (lo > 0 or hi < 0) and same_way >= 0.7
            verdict = ("clear " + ("rise" if statistics.median(diffs) > 0 else "fall")) if clear else "not distinguishable"
            print(f"| {name} | {len(common)} | {m} | {statistics.median(a):.3g} | {statistics.median(b):.3g} | {statistics.median(diffs):+.3g} | [{lo:+.3g}, {hi:+.3g}] | {up}/{down} | {verdict} |")


if __name__ == "__main__":
    main(sys.argv[1:])
