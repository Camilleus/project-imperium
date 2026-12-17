#!/usr/bin/env python3
"""Productivity experiment summary (TEON-0158 section 5). usage: prod_summary.py DIR REFERENCE_K OUT.md
DIR holds k<permille>/baseline.seeds.csv for each productivity setting. Paired differences are against REFERENCE_K on the same seeds."""
import csv, statistics, sys
from pathlib import Path
sys.path.insert(0, str(Path(__file__).parent))
from paired import bootstrap_median  # noqa: E402

METRICS = [
    ("pop_ratio_end", "population end/start"),
    ("employment_y11_20", "employed / workforce"),
    ("needs_y11_20", "needs satisfaction"),
    ("consumed_units_per_person_per_need_good_day", "units consumed / person / need good / day"),
    ("income_over_basket", "income / basket cost"),
    ("income_per_capita_day", "income per head per day"),
    ("basket_cost_per_capita_day", "basket cost per head per day"),
    ("capacity_utilization_y11_20", "capacity utilisation"),
    ("price_ceiling_share", "price at ceiling share"),
    ("price_floor_share", "price at floor share"),
    ("floor_good_supply_over_demand", "supply / demand of goods at the price floor"),
    ("structural_labour_demand_full_needs_over_workforce", "labour for full needs / workforce"),
    ("countries_collapsed_below_50pct", "countries below 50% of start (of 4)"),
]

def q(v, p):
    s = sorted(v); pos = p * (len(s) - 1); lo = int(pos); hi = min(lo + 1, len(s) - 1)
    return s[lo] + (s[hi] - s[lo]) * (pos - lo)

def load(path):
    with open(path, newline="") as f:
        return {r["seed"]: r for r in csv.DictReader(f)}

def main(d, ref, out):
    d = Path(d)
    ks = sorted((int(p.name[1:]) for p in d.glob("k*") if p.is_dir()))
    data = {k: load(d / f"k{k}" / "baseline.seeds.csv") for k in ks}
    md = [f"# Productivity experiment (TEON-0158 section 5)\n", f"Productivity k = output per worker-day relative to the model's fixed 1 unit (k=1000 permille is the current model). Reference k={ref}. {len(data[int(ref)])} seeds x 4 countries.\n",
          "| metric | " + " | ".join(f"k={k/1000:g}" for k in ks) + " |", "|---|" + "---|" * len(ks)]
    for key, label in METRICS:
        cells = []
        for k in ks:
            v = [float(r[key]) for r in data[k].values()]
            cells.append(f"{q(v,.5):.3f} [{q(v,.1):.3f}-{q(v,.9):.3f}]")
        md.append(f"| {label} | " + " | ".join(cells) + " |")
    md += ["", f"## Paired median difference vs k={int(ref)/1000:g} (95% bootstrap CI, up/down seeds)\n", "| metric | " + " | ".join(f"k={k/1000:g}" for k in ks if k != int(ref)) + " |", "|---|" + "---|" * (len(ks) - 1)]
    for key, label in METRICS[:5]:
        cells = []
        for k in ks:
            if k == int(ref): continue
            common = sorted(set(data[k]) & set(data[int(ref)]))
            diffs = [float(data[k][s][key]) - float(data[int(ref)][s][key]) for s in common]
            lo, hi = bootstrap_median(diffs)
            up = sum(x > 1e-9 for x in diffs); dn = sum(x < -1e-9 for x in diffs)
            cells.append(f"{statistics.median(diffs):+.3f} [{lo:+.3f},{hi:+.3f}] {up}/{dn}")
        md.append(f"| {label} | " + " | ".join(cells) + " |")
    Path(out).write_text("\n".join(md) + "\n")

if __name__ == "__main__":
    main(*sys.argv[1:4])
