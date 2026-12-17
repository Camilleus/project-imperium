# TEON-0031-D: initial company ownership model

**Status:** evidence and proposal; **the default is an OWNER decision and is not made here.** **Branch:** `feat/economy-experiments` (based on PR #18, `feat/m1c-c5-demographics`). **Date:** 2026-12-17.

This document replaces the single measured row in `DECISION_INITIAL_COMPANY_OWNERSHIP.md` with a measured comparison of four initial ownership configurations on 100 seeds each.

## 1. Summary

- The ownership mechanism already supported mixed stakes. What was missing was a way to *seed* them. A new generic seeding mode (`InitialOwnership.Allocated`, section 3) expresses any split between the treasury and cohort accounts of any kind, from data only. No class is a universal owner.
- Four configurations were run for 20 simulated years on 100 seeds, each also with a 2-year extreme fiscal shock at year 5:
  - **S** = today's default (`StateHeld`, 100% treasury).
  - **A** = state-dominated (80% treasury, 10% artisans, 10% elite).
  - **B** = mixed (50% treasury, 15% laborers, 15% artisans, 20% elite).
  - **C** = concentrated private capital (15% treasury, 70% held by two elite cohorts per country, 15% by one artisan cohort per country).
- **Result.** The more equity leaves the treasury, the worse every aggregate gets, monotonically: S > A > B >> C. A and B stay playable (population bound satisfied in 100 of 100 seeds). **C is not playable with today's rules** (population bound violated in 36 of 100 seeds; median population 34% of the start; late employment 20%; needs met 43%).
- The cause is not a bug in conservation (0 ledger violations in 1 600 runs). It is a missing economic channel: profit paid to a private owner leaves circulation, because owners consume a fixed small quantity (satiation), companies do not invest, and **dividend income is not taxable** (tax is withheld from wages only). The treasury, in contrast, re-spends its balance to households every day, which is why `StateHeld` works.
- Levers a player has under each configuration are in section 7. Under C none of the tested levers (payout rate, reserve, wage tax 0/20/40%) restores the economy; only creating demand from the owners (a wider need basket for the owning cohort) helps materially, and not enough.
- **Recommended default (OWNER decision):** keep `StateHeld` as the M1 scenario default. If the owner wants private capital in M1, take **B (mixed)** and accept roughly -10 points of population, -5 points of employment and -8 points of needs against S (medians), or first add a profit-to-demand channel (section 9) and re-run this harness. **Do not ship C.**

## 2. Method

- Harness: `tools/Imperium.Experiments` (this branch). Each seed builds a 4-country world and runs 7 200 ticks (20 years). Seeds 1..100 for S, A, B, C and for each with the shock; 30 seeds for lever tests. The simulation itself stays single-threaded and deterministic; seeds run in parallel. Re-running a variant reproduces the CSVs byte for byte.
- Metrics are sampled monthly; "late" means years 11-20. Distributions are `median [p10-p90]` over seeds; min/max are in the CSVs (`docs/reports/economy-experiments/*.summary.csv`).
- Shock (`@shock`): at the start of year 5, every country sets tax 40% (the maximum) and public spending 0% for two years, then returns to tax 10% and spending 100%.
- "Gini" here is across cohort accounts (per capita net income of each cohort), not across individuals. Cohorts are the finest unit the simulation has.
- All counts are taken through the public `Simulation` API plus one read-only diagnostics property (section 3).

## 3. What changed in `Imperium.Sim`

| Change | Detail |
|---|---|
| `InitialOwnership.Allocated = 2` | New value. Existing values are unchanged. |
| `OwnerShareRule(CohortKind, SharePermille, Holders, Pool)` | One rule: `SharePermille` of **every** company goes, split equally, to `Holders` cohort accounts of kind `CohortKind` in the company's country. Holders are taken consecutively from the first `Pool` such cohorts by id (`0` = all), starting at `companyId mod pool size`. A small pool concentrates ownership in few accounts; a large pool spreads it. |
| `OwnershipRules.Allocation` | `ImmutableArray<OwnerShareRule>`, used only with `Allocated`. Shares must total at most 1000; the remainder stays with the country treasury (existing behaviour of `OwnersOf`). Validated at ruleset validation. |
| Seeder | `SeedAllocatedOwnership` creates `StakeRow`s deterministically (sorted by owner account). No RNG. Nothing else in seeding changes. |
| `Simulation.Diagnostics` | Read-only property computed on demand from the ledger entries of the last tick and the current state (per-cohort and per-treasury flows by purpose, and a dry-run of next-tick hiring). It is not stored and not hashed. It exists because `EconomySnapshot` does not expose dividends by recipient or hiring blockers. |

Tests: `AllocatedOwnershipTests` (10 cases): stake sums and owner country/kind, concentration by pool size, spreading, 2-year invariants, identity change, identity independence of the table for the existing modes, validation. `tools/ci/expected_tests.json` is updated (+1 class, BuildConfigurationTests 49 to 50 for the new project).

### World identity and versioning

- `OwnershipRules.AddTo` hashes `Allocation` **only when `Initial == Allocated`**. Worlds that use `StateHeld` or `CohortOfKind` keep exactly the same manifest hash as before this branch. (`StateHeldIdentityIsIndependentOfTheAllocationTable` pins this.)
- Any world that uses `Allocated`, or any change of the default ownership, has a different `ManifestHash` and therefore a different world identity and state hash. Changing the shipped default (`Ruleset.HistoricalM1`) must bump `Ruleset.Version` (1 to 2): saves record the creation options and the state hash, so a save made under the old default is refused under the new one with the existing named reason. No migration is needed before release (no shipped saves), but any dev saves and the cross-OS hash baselines must be regenerated.

## 4. The four configurations

| Config | Treasury | Allocation rules (`kind, permille, holders, pool`) | Private owner accounts per country |
|---|---|---|---|
| S (default) | 1000 | none (`StateHeld`) | 0 |
| A | 800 | artisan 100/2/all; elite 100/2/all | many (2 per company, rotating) |
| B | 500 | laborer 150/3/all; artisan 150/2/all; elite 200/2/all | many (7 per company, rotating) |
| C | 150 | elite 700/2/2; artisan 150/1/1 | exactly 3 |

Cohort kinds in the default ruleset: 0 laborer (70% of people), 1 artisan (20%), 2 elite (10%). The kinds are only labels; the same rules can name any kind.

## 5. Measured consequences (100 seeds, 20 years, no shock)

| Measure | S | A | B | C |
|---|---|---|---|---|
| Population at end, share of start | 78% [63%–88%] | 76% [63%–88%] | 69% [56%–80%] | 34% [26%–45%] |
| Seeds inside 0.3x..5x population bound | 100 | 100 | 100 | 64 |
| Employment of workforce, years 11-20 | 35% [31%–37%] | 34% [30%–37%] | 30% [26%–33%] | 20% [15%–26%] |
| Needs met, years 11-20 | 72% [64%–77%] | 70% [62%–76%] | 64% [59%–71%] | 43% [33%–54%] |
| Household purchases per day (turnover proxy) | 3 433 [2 571–3 903] | 2 803 [1 962–3 593] | 1 941 [1 137–2 902] | 554 [260–1 169] |
| Wages paid per day | 2 570 [1 890–2 941] | 2 131 [1 465–2 685] | 1 480 [879–2 212] | 428 [208–882] |
| Goods priced at the floor (share of country-good cells) | 44% [36%–48%] | 45% [38%–50%] | 50% [42%–55%] | 60% [54%–66%] |
| Goods priced at the ceiling | 6% [2%–15%] | 6% [2%–15%] | 6% [1%–16%] | 6% [0%–12%] |
| Treasury, total start | 977 [615–1 418] | same | same | same |
| Treasury, total end | 31 686 [24 360–36 694] | 22 394 [14 672–27 846] | 10 174 [6 113–16 991] | 1 756 [805–4 960] |
| Treasury per capita, late | 1.83 [1.56–2.03] | 1.30 [1.00–1.54] | 0.69 [0.42–1.01] | 0.18 [0.11–0.39] |
| Money held by households (share of all money) | 6% [3%–27%] | 28% [17%–48%] | 55% [37%–75%] | 91% [72%–96%] |
| Money held by companies | 52% [40%–54%] | 43% [32%–51%] | 30% [16%–44%] | 7% [3%–23%] |
| Money held by treasuries | 41% [32%–45%] | 29% [20%–34%] | 14% [8%–20%] | 2% [1%–5%] |
| Dividends paid per day | 860 [687–991] | 715 [478–903] | 479 [276–717] | 122 [56.5–305] |
| Dividend share to treasury / laborer / artisan / elite | 100 / 0 / 0 / 0% | 80 / 0 / 10 / 10% | 50 / 15 / 15 / 20% | 15 / 0 / 15 / 70% |
| Income per capita per day: laborer | 0.19 [0.16–0.21] | 0.16 [0.12–0.18] | 0.11 [0.07–0.16] | 0.05 [0.03–0.09] |
| Income per capita per day: artisan | 0.20 [0.17–0.22] | 0.19 [0.14–0.21] | 0.14 [0.08–0.20] | 0.06 [0.03–0.12] |
| Income per capita per day: elite | 0.19 [0.16–0.21] | 0.21 [0.16–0.24] | 0.18 [0.11–0.26] | 0.11 [0.07–0.28] |
| Income Gini across cohorts | 0.12 [0.07–0.29] | 0.23 [0.18–0.36] | 0.31 [0.24–0.41] | 0.51 [0.43–0.58] |
| Cash Gini across cohorts, end | 0.62 [0.23–0.90] | 0.93 [0.90–0.95] | 0.93 [0.90–0.95] | 0.92 [0.90–0.95] |
| Income as a share of the full need basket at current prices | 51% [38%–64%] | 48% [35%–62%] | 44% [28%–58%] | 33% [13%–49%] |
| Ledger violations (all seeds, monthly audits) | 0 | 0 | 0 | 0 |

Reading:

- Money is conserved in every run (no violation, minted amount never changes). The difference between configurations is **where money sits and whether it returns to wages**. Under S the treasury and companies hold 94% of all money but the treasury pays 100% of its balance out each month (a thirtieth a day), so it circulates. Under C households hold 91% of money, but it is highly concentrated (cash Gini across cohorts 0.92; the owners are the only cohorts that receive large dividends) and is not spent, while wages fall to 428 a day (S: 2 570).
- Income inequality grows with concentration: the income Gini across cohorts is 0.12 (S), 0.23 (A), 0.31 (B), 0.51 (C). Under C, laborers receive 0.05 a day against 0.19 under S, and the elite 0.11 against 0.19. The elite do not become better off in absolute terms under C either: the whole economy shrinks faster than their share grows.
- Treasury sustainability: under S the treasury grows steadily (about 30 times its start in 20 years). Under C it ends at about 1 756, a median of 0.18 per head, and it has almost no spending power. The treasury never goes negative in any configuration (accounts cannot), but under C it cannot fund anything.
- Population never stabilises under any configuration: the baseline median is 0.85 of the start at year 10, 0.78 at year 20 and 0.72 at year 40 (30 seeds). The decline slows but has not stopped. This is a property of the demography parameters and need satisfaction (about 70%), shared by all configurations.

## 6. Resilience: tax 40% and spending 0% for two years, from year 5 (100 seeds each)

| Measure | S | S + shock | A + shock | B + shock | C + shock |
|---|---|---|---|---|---|
| Population at end, share of start | 78% [63%–88%] | 68% [55%–77%] | 68% [56%–75%] | 63% [53%–72%] | 33% [26%–43%] |
| Seeds inside the population bound | 100 | 100 | 100 | 100 | 63 |
| Employment years 1-10 (includes the shock) | 31% [27%–35%] | 26% [22%–28%] | 26% [22%–29%] | 25% [21%–28%] | 14% [10%–18%] |
| Employment years 11-20 (after recovery) | 35% [31%–37%] | 38% [34%–40%] | 36% [33%–39%] | 33% [30%–37%] | 21% [15%–26%] |
| Needs met years 11-20 | 72% [64%–77%] | 77% [68%–82%] | 74% [65%–81%] | 70% [61%–77%] | 44% [33%–56%] |
| Ledger violations | 0 | 0 | 0 | 0 | 0 |

Reading: a two-year hoarding shock costs 6 to 10 points of final population under S, A and B and has no visible additional effect under C (C is already near its floor). It does **not** produce a lasting employment loss: employment in years 11-20 is as high or slightly higher than without the shock (a plausible but untested reason: the surviving population is smaller against the same capital, and the treasury has accumulated and re-spends). No seed collapses in S, A or B. The economy recovers; the population does not (deaths are not reversed by recovery in these horizons). The shock is therefore a real but bounded punishment for a player who hoards, in every configuration that is playable.

## 7. Levers for configuration C (30 seeds per row, except the first row: 100 seeds; only to learn whether it is playable)

| Variant | Population | Employment late | Needs late | Treasury / capita | Money share of households |
|---|---|---|---|---|---|
| C (default payout 100%) | 34% [26%–45%] | 20% [15%–26%] | 43% [33%–54%] | 0.18 | 91% |
| C, payout 50% | 36% [26%–46%] | 21% [15%–26%] | 45% [33%–55%] | 0.20 | 86% |
| C, payout 25% | 36% [28%–47%] | 21% [17%–26%] | 45% [35%–55%] | 0.23 | 73% |
| C, reserve 20 days | 35% [26%–46%] | 21% [15%–26%] | 44% [33%–55%] | 0.15 | 87% |
| C, tax 0% | 34% [25%–44%] | 21% [15%–26%] | 44% [33%–55%] | 0.05 | 92% |
| C, tax 20% | 34% [25%–46%] | 21% [15%–25%] | 44% [33%–54%] | 0.29 | 89% |
| C, tax 40% | 34% [25%–45%] | 20% [14%–25%] | 43% [31%–54%] | 0.48 | 87% |
| C, owners need 7 goods instead of 3 ("owner consumption") | 45% [34%–60%] | 30% [21%–35%] | 55% [43%–65%] | 0.42 | 70% |
| C + tools added to artisan and elite needs (`demand-all-goods`) | 38% [29%–51%] | 25% [19%–31%] | 48% [36%–59%] | 0.24 | 85% |

For comparison, on S: payout 0% collapses the economy completely (population 12% of the start, employment 0: all money ends in company accounts); payout 25% gives employment 0.29, payout 50% 0.32, payout 100% 0.35 (30 seeds).

Findings:

1. **The levers a state naturally has do nothing under C.** Tax rate 0/20/40% moves nothing, because tax is withheld from wages only and C's problem is that capital income is not recycled; a higher wage tax even lowers late employment slightly. Lower payout helps by a point or two (retained earnings in a company at least stay near workers) but does not change the picture.
2. **Owner demand is the only lever that works**, and it is partial: a wider need basket for the owning cohort lifts population from 0.34 to 0.45 and late employment from 0.20 to 0.30. That is design data, not tuning: it shows C needs a spending sink for profit.
3. C is therefore not playable as configured, and no simple parameter makes it playable. No parameter here was tuned toward a preferred outcome; each is a single change from C.

## 8. Strategic and gameplay implications

| | What the player controls | What works | What does not |
|---|---|---|---|
| **S, state-held** | Tax rate, public spending share, dividends are automatic. The treasury is the owner, funds wages when firms run short (about 100% of capital injections) and re-spends. | Almost any policy. Spending 100% keeps the loop closed. Zero tax is slightly worse than 10% (the treasury is the firms' banker). | Hoarding (spending 0) starves the economy within months (C5-C7 report 3a). No private actors exist: no class politics, no capital strikes, no redistribution decisions. |
| **A, state-dominated** | Same, plus a small private stream (20% of dividends). | Same as S with a bit of inequality (income Gini 0.23 vs 0.12). | Little extra gameplay yet: 20% private stake barely moves any aggregate. |
| **B, mixed** | Same levers; 50% of profit goes to three cohort kinds; the treasury loses half of its spending power (treasury per capita 0.69 vs 1.83). | Still stable; the state must run on wage tax and a smaller dividend base. Distribution becomes a real topic (laborers, artisans and elite receive different incomes). | Fewer recovery tools for the state; population settles about 10 points lower than S. |
| **C, concentrated** | Tax and spending are weak; the interesting levers (taxing capital income, compelling investment, owner spending, nationalisation, redistribution of stakes) **do not exist yet**. | Nothing tested. | The economy contracts whatever the player does. |

Observations that matter to design: (1) the player has no lever over ownership during play; stakes are fixed at seeding (the ledger supports transfers, but no command or market exists). (2) There is no capital income tax. (3) There is no investment, so profit has no productive use. Any private-capital scenario needs at least one of these before it can be a game.

## 9. Alternatives considered

1. **Keep `StateHeld` as default** (recommended default for M1): most stable; least character. Needs no change.
2. **A or B via `Allocated`**: ships a visible private sector at modest cost. B is the first configuration where all three cohort kinds receive different income streams.
3. **C**: rejected for M1 on evidence. Becomes viable only with one of: a capital-income tax and spending channel, an investment sink (companies spend retained profit on wages or capital goods), owner consumption that scales with wealth, or a payout rule that returns a share of owner income to the local economy.
4. **Broad household ownership** (shares by population): not run; it behaves like a large pool of small owners and would be closest to S in circulation. It is expressible with the same rule (`Holders` large, `Pool` 0 across several kinds).
5. **Per-settlement or per-company owner lists in scenario data**: more flexible than the rule form, larger content. Not needed until scenarios need named dynasties.

## 10. Extensibility

- Rules are plain data on `OwnershipRules`; a scenario file can later list `{cohortKind, share, holders, pool}`. A rule naming a kind that the ruleset does not define fails validation. No kind has special status in the code: the seeder never reads a kind's key.
- Not yet expressible: owners that are companies or other treasuries; per-settlement rules; different splits per company type (for example extractors state-owned, processors private); owners chosen by wealth. All of these fit as extra rule fields; none needs a change to the dividend mechanism. They would extend `OwnerShareRule` and hash additionally, so existing identities stay stable.
- Mid-game transfers of stakes (sales, confiscation) need a command and ledger-visible stake changes; the stake table is already part of the state hash.

## 11. Migration implications

- Existing worlds (`StateHeld`, `CohortOfKind`): unchanged manifest hash and state hash. The new `Diagnostics` property is not hashed.
- Adopting A/B/C as a scenario default: new manifest hash; bump `Ruleset.Version`; regenerate any recorded hash baselines (cross-OS probe baseline, saves). Old saves fail with the existing named reason rather than loading wrongly.
- Choosing the default is a product decision about the game's economic character and is left to the owner.

## 12. Honest limits

- Results are conditional on the current demography and demand model; all configurations lose population over 20 years, and the absolute levels would move if the economy were recalibrated (see TEON-0032-H). The ranking S > A > B >> C, and the mechanism behind it (profit that is not recycled), are the robust parts.
- Only three C allocations and one A/B allocation were run. The pool size matters (C concentrates in 3 accounts per country); a C with 12 owners per country was not run.
- "Gini" is across cohorts, not people; "production" is proxied by wages and household purchases (the diagnostics do not expose produced goods per tick).
- Shock cases hold the policy for two years only; permanent hoarding is not covered here (see the C5-C7 report, 3a).

## 13. Reproduce

```
export PATH=$HOME/.dotnet:$PATH
dotnet build tools/Imperium.Experiments -c Release
dotnet run --project tools/Imperium.Experiments -c Release --no-build -- \
  --variants baseline,own-A,own-B,own-C,baseline@shock,own-A@shock,own-B@shock,own-C@shock --seeds 100 --out docs/reports/economy-experiments
dotnet run --project tools/Imperium.Experiments -c Release --no-build -- \
  --variants own-C-payout250,own-C-payout500,own-C-elite-needs,own-C-reserve20,own-C+tax-0,own-C+tax-20,own-C+tax-40,own-C+demand-all-goods,payout-0,payout-250,payout-500 --seeds 30 --out docs/reports/economy-experiments
python3 tools/Imperium.Experiments/compare.py docs/reports/economy-experiments baseline own-A own-B own-C
```

Raw output: `docs/reports/economy-experiments/<variant>.{seeds,summary}.csv` (plus `goods` and `countries` for S, A, B, C). 100 seeds of 20 years take about 5 minutes per variant on a loaded 24-thread machine.
