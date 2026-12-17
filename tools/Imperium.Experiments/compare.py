#!/usr/bin/env python3
"""Compare experiment variants: prints a Markdown table of 'median [p10 .. p90]' for chosen metrics.

usage: compare.py DIR variant1 variant2 ... [-m metric1,metric2,...]
Reads DIR/<variant>.summary.csv written by Imperium.Experiments ('@' and '+' in names are written as '_').
"""
import csv
import sys
from pathlib import Path

DEFAULT = ("pop_ratio_end,employment_y11_20,needs_y11_20,price_floor_share,treasury_per_capita_late,money_share_households,"
           "income_gini_cohorts,income_over_basket,jobs_capacity_over_workforce,target_jobs_over_workforce,input_limited_jobs_over_workforce").split(",")


def main(argv):
    metrics = DEFAULT
    if "-m" in argv:
        i = argv.index("-m")
        metrics = argv[i + 1].split(",")
        argv = argv[:i] + argv[i + 2:]
    directory, variants = Path(argv[0]), argv[1:]
    tables = {}
    for v in variants:
        with open(directory / (v.replace("@", "_").replace("+", "_") + ".summary.csv"), newline="") as f:
            tables[v] = {r["metric"]: r for r in csv.DictReader(f)}
    print("| metric | " + " | ".join(variants) + " |")
    print("|---|" + "---|" * len(variants))
    for m in metrics:
        cells = []
        for v in variants:
            r = tables[v].get(m)
            cells.append("n/a" if r is None else f"{float(r['median']):.3g} [{float(r['p10']):.3g} .. {float(r['p90']):.3g}] min {float(r['min']):.3g} max {float(r['max']):.3g}")
        print(f"| {m} | " + " | ".join(cells) + " |")


if __name__ == "__main__":
    main(sys.argv[1:])
