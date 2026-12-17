# TEON-0032-H: employment balance (why about 35% of the workforce works)

**Status:** diagnosis with evidence, proposed target range and ranked recommendations. **No change to `Imperium.Sim` behaviour was made for this ticket.** **Branch:** `feat/economy-experiments` (based on PR #18). **Date:** 2026-12-17.

## 1. Verdict

Low employment is **not** caused by missing jobs, by cash-constrained hiring, by wage parameters or by the price floor. In the current model **employment is determined by final demand**, and final demand is small by construction:

> employment of workforce = `structural labour demand` x `needs satisfaction` x about 0.96

with, for the baseline (100 seeds, years 11-20, medians): structural labour demand 51% of the workforce, needs satisfaction 72%, employment 35%. The 0.96 factor (per-seed p10-p90 0.92-1.00) is what is left over.

Attribution of the **65% of the workforce that does not work** in the baseline (medians; they add up to the gap):

| Cause | Share of the gap | How it was measured |
|---|---|---|
| Structural: even with every need met, only about 51% of the workforce would be needed, because people consume 0.06 units of each need good per day and a worker makes 1 unit a day (chain labour included) | **about 76%** (49 points) | `structural_labour_demand_full_needs_over_workforce` = sum over cohorts of population x consumption x labour per unit of each need good down to the deposit, divided by workforce. Changing consumption or the workforce share moves it exactly as predicted (section 5). |
| Needs not met (about 72% satisfaction), mainly purchasing power | **about 22%** (14 points) | Employment tracks needs satisfaction (identity above). Household income covers only 51% of the full need basket at current prices. |
| Residual (production planning, idle capacity) | about 2% (1.5 points) | the 0.96 factor |

Things that are **not** the cause, with numbers:

| Hypothesis | Verdict | Evidence |
|---|---|---|
| Not enough job slots | **No, 0%** | Installed job capacity is 1.81 times the workforce (minimum 1.29 in any of 400 countries). Doubling or quadrupling processor jobs changes nothing (employment 35% and 35% vs 35%). |
| Firms do not want to hire | Not the binding story | The nominal target headcount is 0.83 of the workforce, more than the 35% employed, so firms nominally ask for more than they get; but that target is stale (finding 4 in section 6) and production follows sales. |
| Cash-constrained hiring | **No** (about 0%) in healthy countries | Companies whose wage bill cannot be funded even after owner recapitalisation: 0.02% of companies (median), at most 1.2% in any seed. Firms that retain more cash do not hire more; they hire less (`payout-250`, `payout-500`, `reserve-20`, section 5). The only place cash binds is the dead-economy trap (section 6). |
| Input-starved processors | A symptom, not a cause | 62% of processors hold fewer inputs than their target would need, but they produce what they sell (bread: stock about 9 days of sales, sold = produced). Their targets stay at maximum because output stock stays between 5 and 20 days of sales (the hiring rule only shrinks above 20 days). Employment does not rise when firms retain more cash (`payout-250`/`500`, `reserve-20`: all lower) and is unchanged when they retain less (`reserve-0`: 36%). |
| Price floor saturation | No (wrong direction) | 50% of raw-good cells sit at the floor, with supply about 17.2 times demand. They are the goods nobody needs (stone, ore, iron, tools: demand 0) or that are oversupplied. A floor price means the minimum wage binds there (0.1 a day); it does not reduce hiring elsewhere. |
| Wage parameters | Negligible | Wage share 500 / 850 and minimum wage 0.05 / 0.20: employment 33%, 36%, 35%, 35% against 35%. |
| Labour allocation | No | Hiring is national and proportional to free workers in every cohort of the country (including elites, a uniform 60% of each cohort). Free workers are never the constraint (capacity is 1.8x). |
| Country resource differences (no deposits, no trade) | A tail effect | 18 of 400 countries (4.5%) have employment below 15%; all of them lack at least one raw good (15% of the 118 countries that lack one; none of the 282 countries with all raw goods). Excluding them lifts mean country employment from 33.7% to 34.9%: **about 1 point**. |

## 2. Definitions and what "35%" means

- **Workforce** = 60% of the population of every cohort (`Labour.WorkforcePermille = 600`), **including children and the elderly**, identical for every cohort kind. It is a potential labour force, not an age band.
- **Employed** = people hired this tick; wages are paid per tick only for employed people. There is **no household production**, no self-employment, no subsistence farming: the only income source other than transfers is a wage job.
- Therefore 35% of the workforce is 35% x 0.6 = about **21% of the total population in paid work**. For a pre-industrial economy where most households produce for themselves, a paid-employment share of about one fifth of all people is not absurd; but a model with no non-wage production labels the other 79% "not employed", which reads as unemployment.
- 35% is therefore partly a **definition** effect (denominator 60% of everyone) and partly the **structural demand ceiling** (51%). Changing only the denominator to 45% gives 46% employment with the same needs and population (section 5): the share of the *population* in work does not change (21% either way).

## 3. Method

- Harness: `tools/Imperium.Experiments` (see section 9 for commands). 30 seeds per variant (baseline 100), 20 simulated years, 4 countries, monthly sampling, parallel over seeds; the simulation is single-threaded and deterministic and CSVs reproduce byte for byte.
- One variable at a time from the baseline ruleset; combinations only after the singles.
- **Waterfall** (all as a share of the country's workforce, monthly late samples, from the snapshot and a read-only dry run of the next tick's hiring):

  | Stage | Baseline median | Meaning |
  |---|---|---|
  | Installed job slots | 1.81 | `Jobs` summed over companies |
  | Target headcount | 0.83 | what firms ask for after the stock-cover rule |
  | Limited by inputs | 0.35 | target capped by input stock |
  | Limited by cash (after owner funding) | 0.35 | cap by wage bill affordable |
  | Employed | 35% | actual |

  No workers lack a slot at any stage (the first row is above 1.0 everywhere). The big drop (target to input-limited) is firms keeping a stale target while producing only what sells.
- Structural labour demand uses the recipe table: labour per unit of bread is 2 worker-days (1 grain + 1 bread), furniture 4 (wood 1, cloth 2, own labour 1), and so on.

## 4. Baseline (100 seeds, years 11-20)

| Measure | median [p10-p90] | min-max |
|---|---|---|
| Population end / start | 78% [63%–88%] | 47%–95% |
| Employment of workforce | 35% [31%–37%] | 28%–38% |
| Employment, years 1-10 | 31% [27%–35%] | 21%–36% |
| Needs met | 72% [64%–77%] | 53%–82% |
| Goods at price floor (country-good cells) | 44% [36%–48%] | 27%–51% |
| Raw goods at floor | 50% [43%–55%] | 33%–58% |
| Goods at ceiling | 6% [2%–15%] | 0%–23% |
| Money held by households / companies / treasuries | 6% [3%–27%] / 52% [40%–54%] / 41% [32%–45%] | |
| Income per capita per day / need basket cost per capita per day | 0.19 / 0.38 | |
| Ledger violations | 0 | 0 in all 100 |

This matches the C5-C7 report (mean employment 34.6% here vs 34.5% there; mean population 77%; mean needs 71%). Per good (median over seeds, share of national workforce):

| Good | Price / base | At floor | At ceiling | Supply per cell | Demand per cell | Job slots | Target | Employed | Starved firms |
|---|---|---|---|---|---|---|---|---|---|
| grain | 2.30 | 0% | 25% | 2 907 | 366 | 0.118 | 0.116 | 0.116 | 0% |
| fish | 0.61 | 34% | 0% | 2 365 | 182 | 0.153 | 0.073 | 0.072 | 0% |
| wood | 0.40 | 40% | 0% | 629 | 50 | 0.095 | 0.018 | 0.018 | 0% |
| stone | 0.25 | 100% | 0% | 2 432 | **0** | 0.110 | 0 | 0 | 0% |
| ore | 0.25 | 100% | 0% | 1 393 | **0** | 0.089 | 0 | 0 | 0% |
| wool | 0.32 | 36% | 0% | 1 206 | 96 | 0.166 | 0.038 | 0.038 | 0% |
| bread | 1.61 | 0% | 0% | 1 530 | 159 | 0.191 | 0.182 | 0.060 | 98% |
| cloth | 0.31 | 35% | 0% | 1 141 | 95 | 0.191 | 0.068 | 0.039 | 56% |
| iron | 1.19 | 75% | 25% | 22 | 1 | 0.191 | 0.041 | 0 | 25% |
| tools | 0.44 | 75% | 0% | 12 | **0** | 0.191 | 0.041 | 0 | 25% |
| furniture | 0.40 | 14% | 0% | 480 | 47 | 0.191 | 0.137 | 0.018 | 98% |
| wine | 0.74 | 1% | 0% | 93 | 9 | 0.191 | 0.154 | 0.003 | 98% |

(per-good CSV: `baseline.goods.csv`.) Stone, ore, iron and tools have no consumer: no cohort needs them and the only recipe that uses iron makes tools. They hold about 0.58 of the workforce in installed slots and employ no one. Roughly one company in three has a zero target headcount at any time (median 31%).

## 5. Single-variable experiments (30 seeds each; medians, p10-p90 in the CSVs)

"Identity" is the per-seed ratio employment / (structural demand x needs); close to 1 means the model "employment = structural demand x satisfaction" explains the run.

| Variant | What changes | Pop end | Employment | Needs | Structural | Floor share | Reading |
|---|---|---|---|---|---|---|---|
| baseline (100 seeds) | | 78% | 35% | 72% | 51% | 44% | |
| `raw-cap-x0.5` | extractor capacity per richness 50 to 25 | 63% | 40% | 63% | 52% | 42% | Employment rises only because paid workers exceed capacity (idle, paid): needs and population fall. Not a fix. |
| `raw-cap-x0.25` | capacity 12.5 | 45% | 40% | 53% | 54% | 41% | Same, stronger: more "jobs", less food. |
| `raw-cap-x2` | capacity 100 | 78% | 35% | 72% | 51% | 44% | No effect: capacity is not binding today. |
| `raw-jobs-x0.5` | extractor job slots per richness 40 to 20 | 55% | 30% | 59% | 52% | 41% | Slots do bind a little at half: lower needs and employment. |
| `proc-jobs-x0.5` | processor slots 9% to 4.5% of population | 75% | 34% | 70% | 50% | 44% | Slots still not binding (capacity 1.26x workforce). |
| `proc-jobs-x2` / `x4` | 18% / 36% | 76% / 78% | 35% / 35% | 70% / 71% | 51% | 45% | **No effect. Jobs are not the problem.** |
| `cons-x0.5` | consumption per person 0.06 to 0.03 | 100% | 21% | 84% | 25% | 50% | Employment halves with the structural demand; needs and population rise. |
| `cons-x0.75` | 0.045 | 88% | 29% | 76% | 38% | 44% | |
| `cons-x1.5` | 0.09 | 61% | 44% | 62% | 76% | 42% | **The only single lever that raises employment honestly**, but needs and population fall: households cannot afford more. |
| `cons-x2` | 0.12 | 51% | 53% | 57% | 101% | 41% | Structural ceiling 100% of workforce; employment 53%; needs 57%: purchasing power is now the limit. |
| `wage-share-500` / `850` | wage share of value added | 75% / 79% | 33% / 36% | 70% / 72% | 51% | 43% | Small: higher wage share gives a point or two. |
| `wage-min-50` / `200` | minimum wage 0.05 / 0.20 | 78% / 77% | 35% / 35% | 72% / 71% | 51% | 44% | Nothing. |
| `workforce-450` | workforce 45% of population | 78% | 46% | 71% | 68% | 43% | **Pure denominator effect**: employed share of population unchanged (about 21%). |
| `workforce-750` | 75% | 77% | 28% | 71% | 41% | 43% | Same, other way. |
| `demand-all-goods` | artisan and elite also need tools | 74% | 37% | 71% | 60% | 33% | Opens the iron/tools chain: employment +2, floor share -10, needs -1. |
| `price-cover-5` / `20` | price balance cover days 10 | 80% / 40% | 36% / 20% | 72% / 51% | 51% | 60% / 37% | Sensitive: cover 20 days **halves the population** (prices rise too far). Do not touch without re-running. |
| `labour-fast` / `labour-slow` | hiring step 3% to 10% / 1% | 76% / 78% | 36% / 34% | 71% / 71% | 51% | | Hiring speed is irrelevant. |
| `payout-0` | companies keep all profit (StateHeld) | 12% | 0% | 1% | | | **Total collapse**: all money ends in company accounts. Profit that does not return to households kills demand. |
| `payout-250` / `500` | | 64% / 73% | 29% / 32% | 65% / 69% | | | Monotone: the more profit circulates, the more employment. |
| `reserve-0` / `20` | wage reserve held by firms 5 days | 79% / 69% | 36% / 31% | 71% / 67% | | | Giving firms less idle cash changes nothing; more idle cash hurts. Cash is not the binding constraint. |
| Ownership A / B / C | see TEON-0031-D | 76% / 69% / 34% | 34% / 30% / 20% | 70% / 64% / 43% | | | Private ownership reduces employment (profit leaves circulation). |

Identity check, per-seed median emp / (structural x needs): baseline 0.96, `cons-x0.5` 0.97, `cons-x0.75` 0.97, `cons-x1.5` 0.93, `cons-x2` 0.92, `workforce-450` 0.95, `workforce-750` 0.96, `wage-share-850` 0.98, `proc-jobs-x2` 0.96, A 0.95, B 0.92, C 0.91, `demand-all-goods` 0.88 (tools are made but not bought). The identity breaks (above 1) only for `raw-cap-x0.5/0.25` (1.22/1.44) because paid idle workers are counted as employed.

### Combinations (after the singles; 30 seeds)

| Variant | Pop end | Employment | Needs | Reading |
|---|---|---|---|---|
| `cons-x1.5+workforce-450` | 61% | 60% | 62% | Employment 60% with a smaller denominator; but needs 62% and population 61%: purchasing power limits. |
| `cons-x1.5+demand-all-goods` | 58% | 47% | 62% | |
| `cons-x1.5+wage-share-850` | 64% | 48% | 63% | Higher wage share recovers about 1 point of needs. |
| `workforce-450+demand-all-goods` | 74% | 50% | 71% | |
| `cons-x1.5+workforce-450+demand-all-goods` | 58% | 63% | 61% | |

## 6. Findings that need their own mention

1. **Employment follows demand; demand is capped by satiation.** A person consumes 0.06 units per need good per day; a worker makes one unit per day. Weighted over the cohort mix (70% laborer 3 goods of chain depth 1+2+1, 20% artisan, 10% elite 3 goods of depth 2+2+4), full satisfaction needs 0.31 workers per person, which is 51% of a 60% workforce. This is a modelling choice, visible nowhere in the rules table, and the dominant cause.
2. **Unmet needs are mostly purchasing power, and the limiter is circular.** Income per capita covers about half of the basket cost at current prices. Wage-share, minimum wage and hiring speed hardly move it. What moves it is anything that returns profit to households: payout rate, ownership by the treasury (which re-spends) vs by private owners (who do not), owner demand. The supply side is not short: raw goods sit at 17 times demand at the floor. I could not isolate a single remaining cause for the last 28% of unmet needs; supply gaps in countries without a needed raw good explain the tail only (1 point of employment).
3. **Dead-economy absorbing state.** In 4 of 400 baseline countries (for example seed 8 and seed 22, country 4, both lacking 2 raw goods) employment is 0.0-0.2% and needs 1%: treasury 0 and company cash 0, so wages cannot be paid, jobs capacity is 7 times the workforce, and nothing can restart because money is never created after seeding. These are 1% of countries but a hard failure mode.
4. **Stale targets.** `TargetJobs` (the "jobs open" number a UI would show) is 0.82 of the workforce while 0.35 is employed, because the hiring rule shrinks a target only when output stock exceeds 20 days of sales.
5. **Paid idle workers.** If extractor capacity is below the workers hired, the extra workers still get paid and are counted as employed. This is a latent accounting oddity (it is why `raw-cap-x0.25` raises "employment" while food falls).
6. **Population does not stabilise** (0.85 at year 10, 0.78 at year 20, 0.72 at year 40; 30 seeds), because births need satisfaction above 60% and need satisfaction averages 72% with a long low tail.
7. All 800+ runs were ledger-clean and none minted money after seeding.

## 7. Proposed target range and acceptance criteria

Reasoning (to be confirmed by the owner, not sourced from historical statistics):

- With workforce defined as 60% of total population including children and the elderly, a realistic **potential** labour force is closer to 45-55% for a pre-industrial population (working-age band plus partial participation). If the owner keeps 60%, then full employment of the workforce is not a sensible expectation; if the owner wants "employment rate" to read like a modern statistic, the denominator should be the working-age band.
- In an economy where wage work is the only productive role, structural plus frictional unemployment of 5-15% is plausible in steady state, with larger seasonal and regional variance; 20-30% would already be a crisis state to be reached through events and policy, not the resting state.
- A resting state of 35% (21% of everyone in paid work, with 79% idle and no subsistence) is not a defensible default. Neither is the M1 plan's upper bound of 98% (that is full employment with no friction, not a target).

**Proposed target (resting state, defaults, years 11-20, 100 seeds):**

| Measure | Target | Hard floor |
|---|---|---|
| Employment of the workforce, median over seeds | **60-85%** | median at least 50% |
| Employment p10 over seeds | at least 50% | at least 40% |
| Employment p90 over seeds | at most 92% | at most 95% (above = no friction) |
| Employed share of total population (invariant to the workforce definition) | 30-50% | at least 25% |
| Countries with employment below 25% | at most 1% | at most 3% (today 4.5%) |
| Needs met, median | at least 80% | at least 70% |
| Population at year 20 / start, median | 0.9-1.3 and not falling in the last 5 years | inside 0.3-5 in 100% of seeds |
| Ledger violations | 0 | 0 |
| Dead-economy countries (employment under 1%) | 0 | 0 |
| Report with every run | structural labour demand, needs satisfaction and the identity ratio | |

If the owner prefers to keep today's workforce definition and recalibrate only demand, the equivalent of 60-85% is a structural demand of 80-100% of the workforce at full satisfaction (about 2x today's consumption), which today also needs household purchasing power to double (section 5, `cons-x2`).

## 8. Recommended changes, ranked by evidence (none implemented here)

| # | Change | Evidence | Expected effect (measured analogue) |
|---|---|---|---|
| 1 | **Close the profit-to-demand loop**: give profit a use that reaches households (investment spending on wages and capital goods, wealth-scaled owner consumption, a capital-income tax that feeds public spending, or higher payout to local wages). | `payout-0` collapses; payout 25/50/100% gives employment 29/32/35%; ownership A/B/C monotonically worse; C with a wider owner basket recovers +10 points. | This is the main lever for **needs and employment together** and is the precondition for any private-ownership scenario. Size of the effect is not measured because no such channel exists. |
| 2 | **Raise structural labour demand to a defensible level**: recalibrate `ConsumptionPerPerson` (or add need goods and tiers) together with the purchasing-power fix in 1. | `cons-x1.5`: employment 44%, `cons-x2`: 53%, but needs fall to 62%/57% and population to 61%/51% without 1. | Changing consumption alone trades employment for needs and population. Do 1 and 2 together and re-run. |
| 3 | **Fix the workforce definition**: use an explicit age-band share (for example about 50% working age), and report "employed share of population" next to the rate. | `workforce-450`: employment 46% with identical needs and population. | +11 points of reported rate, no change in the economy. Honest relabelling, not a fix. |
| 4 | **Give dead-end chains consumers**: stone, ore, iron and tools have zero demand and about 30% of firms have zero target. Add buildings/construction, military or tool-using production as consumers, or remove the goods from M1. | `demand-all-goods`: +2 points employment, floor share -10 points. | Small alone (+2 pts employment); it is the content gap behind the "prices stuck at floor" symptom (100% floor for stone and ore, 75% for iron and tools). |
| 5 | **Remove the dead-economy trap**: when a country's treasury and firms are empty, wages stop forever. Options: minimum subsistence transfer or capital injection from the owner pool regardless of balance, a floor on treasury, or allow trade for missing raw goods. | 4 of 400 countries at 0-0.2% employment; countries lacking a raw good are the only ones below 15%. | Removes the worst tail (about 1 point of mean employment, but removes complete failures). |
| 6 | **Stabilise firm targets**: shrink `TargetJobs` towards realised sales or input-limited headcount so that "open jobs" is meaningful, and count only productive employment (cap paid workers at extractor capacity). | `TargetJobs` 0.82 vs employment 0.35; `raw-cap` variants show paid idle workers. | No effect on levels; improves UI honesty and removes a distortion. |
| 7 | Do **not** use: wage share, minimum wage, processor jobs, extractor capacity, hiring speed, price cover as employment levers. | Section 5: employment within +-1.5 points (wage), 0 (jobs, hiring), distortion (capacity) or collapse (`price-cover-20`: population 40%). | Avoid. |

## 9. Reproduce

```
export PATH=$HOME/.dotnet:$PATH
dotnet build tools/Imperium.Experiments -c Release
# baseline and the single-variable runs (30 seeds each unless noted)
dotnet run --project tools/Imperium.Experiments -c Release --no-build -- --variants baseline --seeds 100 --out docs/reports/economy-experiments
dotnet run --project tools/Imperium.Experiments -c Release --no-build -- --seeds 30 --out docs/reports/economy-experiments --variants \
  raw-cap-x0.5,raw-cap-x0.25,raw-cap-x2,raw-jobs-x0.5,proc-jobs-x0.5,proc-jobs-x2,proc-jobs-x4,cons-x0.5,cons-x0.75,cons-x1.5,cons-x2,\
wage-share-500,wage-share-850,wage-min-50,wage-min-200,workforce-450,workforce-750,demand-all-goods,price-cover-5,price-cover-20,labour-fast,labour-slow,\
payout-0,payout-250,payout-500,reserve-0,reserve-20,\
cons-x1.5+workforce-450,cons-x1.5+demand-all-goods,cons-x1.5+wage-share-850,workforce-450+demand-all-goods,cons-x1.5+workforce-450+demand-all-goods
python3 tools/Imperium.Experiments/compare.py docs/reports/economy-experiments baseline cons-x1.5 workforce-450 -m employment_y11_20,needs_y11_20
# inspect one country on given days
dotnet run --project tools/Imperium.Experiments -c Release --no-build -- --variants baseline --probe 1 1 5400,5430
```

## 10. Honest limits

- The structural identity is an approximation (0.88-0.98 per seed); where it breaks (capacity-limited extractors, unused chains) it is explained above.
- Purchasing power as the main limiter of needs is supported (income 51% of basket; profit-return experiments) but not isolated: the remaining 28% of unmet needs has several candidate causes (price formation by stock cover, supply gaps, minimum-wage floors in sectors at floor prices) that single-variable runs did not separate.
- "Input-starved is a symptom" is argued from stocks, sales and the `reserve-0` run, not from a counterfactual that forces processors to over-produce.
- Historical reasoning for the target range is judgement, not citation.
- The runs use 4 countries and the default world generator; worlds with more countries or other layouts were not tested.
