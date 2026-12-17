# TEON-0157 economy experiments

Produced by `tools/Imperium.Experiments` on this branch (4 countries per world, seeds from 1). Directories:

- `before/`: PR #21 head `887beb1`, 100 seeds x 20 years, no staple guarantee, no purchases. Columns for active work and purchases did not exist yet.
- `after/`: this branch, 100 seeds x 20 years. `baseline` = no purchases; `gp-low|mid|high` = 10/30/80 percent of the treasury per month on grain, fish and bread; `gp-mid-all` = 30 percent on every good a household needs; `gp-mid-sub` = 30 percent purchases and public spending cut to 70 percent. `summary_tables.txt` and `paired_vs_baseline.md` are derived.
- `horizon40/`: 12 seeds x 40 years for baseline, gp-mid, gp-high, gp-mid-sub.
- `consumption/`: `cons-x0.5` against its own baseline, with absolute consumption.
- `reserve/`: diagnostic `reserve-0` and `reserve-0+gp-high` (the wage reserve removed; not adopted).

`*.seeds.csv` has one row per seed, `*.countries.csv` one row per seed and country, `*.summary.csv` the distribution over seeds. Metric names are defined in `Runner.cs`. Purchase variants are commands issued on tick 1 (`Variants.PurchasePolicyOf`), not ruleset changes. Re-run: `dotnet run --project tools/Imperium.Experiments -c Release -- --variants baseline,gp-mid --seeds 100 --years 20 --out out`.
