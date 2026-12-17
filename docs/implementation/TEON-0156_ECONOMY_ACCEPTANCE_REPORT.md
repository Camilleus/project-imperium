# TEON-0156-LW: economy stabilisation and M1 acceptance report

**Date:** 2026-12-17. **Auditor:** claude-agent (independent of the authors of PR #18, #19, #20). **Evidence base:** the exact heads listed in section A, a local integration of all three, 1 400+ tests, 100-seed x 20-year experiments with paired statistics, 40-year runs, a 30-seed AI evaluation. Nothing was merged, no branch of anyone else was changed, `origin/main` is untouched.

## Verdict

**`SUBSTANTIAL PROGRESS - OWNER DECISION REQUIRED`** (with concrete technical work still open; see section C.5 and ticket list).

- PR #18, #19 and #20 integrate without conflict and are green on every tested head. The ledger, determinism, authorization, view scoping and save/load pass an independent audit. No defect was found that corrupts money, goods, state hash or saves.
- The economy is **not acceptable as an M1 economy yet**, by criteria that do not depend on one seed or on a tuned number: late need satisfaction is 72% (target 80% or more) and population keeps falling (78% of the start after 20 years, 71% after 40). 1% of countries die and a further 3.5% lose most of their population only because they have no grain or wood deposit and there is no trade.
- The proposed employment band of 60-85% is **not supported**: employment is a *dependent* quantity in this model, bounded above by about 51% of the workforce by the consumption and productivity constants, and the model reproduces that identity to within 4%.
- The tax AI (PR #20) is safe, bounded, deterministic and correctly scoped, but **no benefit over a fixed 5% tax or over doing nothing can be shown**, because under the current ownership model tax moves employment by less than two points. It should not be presented as an economic improvement.

## A. State of the pull requests

All data fetched on 2026-12-17 from GitHub and re-checked against the local refs.

| PR | Head (verified) | Base | CI on this exact head | Audit result | Problems found | Fix made here | Recommendation |
|---|---|---|---|---|---|---|---|
| #18 C5-C7 | `9b2a39d` (unchanged since TEON-0155) | `main` (`371cfe2`) | `pull_request` run `50002572924`: build-test on ubuntu, windows and macOS, client-smoke, probe-compare, ticket-registry all **pass**. The parallel `push` run `50002566446` first showed macOS **queued**, then **cancelled** (the job never started; `probe-compare` was skipped as a result, no test failed). Re-run on 2026-12-17 it passed on all jobs, including macOS and `probe-compare`. The merge state reads `BLOCKED` only because merging needs a review or owner action, not because of a check. | PASS on all five categories, with notes (section B) | no money, hash or save defect; latent idle-pay path; `Workforce` rounding; full-information `CountryView` | hiring cap (below) in the acceptance branch, not on #18 | Acceptable as the C5-C7 *implementation* step once the queued run is green. **Not** an acceptance of the economy. |
| #19 experiments | `6d778ef`, base = `feat/m1c-c5-demographics` | #18 branch | all green (run `50002573397`) | Reproducible: first 30 baseline seeds re-run here equal the committed CSV cell for cell. Method gaps below | unpaired medians only; 30 seeds for most variants; label `*_y11_20` is really "second half of the run" for other horizons; two flat claims too strong (C.4) | `paired.py` (bootstrap interval, sign counts), `spend-0/250` variants, 100-seed paired re-run of 15 variants | Valuable and sound; accept after the method gaps are noted in its report. |
| #20 AI compat | `639fc25`, base = #18 branch | #18 branch | all green (run `50002576334`) | Safe and correct; benefit unproven (section D) | contains PR #13's two commits (ancestor), so #13 is redundant once #20 lands; policy reads one indicator | none | Do not merge as "better AI". Merge only as a safe contract and policy framework if the owner wants it. |
| #13 first AI | `2274eeb` | `main`, 2 commits behind, mergeable | all green on its own head | Its `TaxPolicyAI` is blind to the economy; its content is wholly inside #20 | n/a | none | Keep open until the owner decides on #20; then close as superseded. |

Integration: `audit/teon-0156-integration` = #18 `9b2a39d` + #19 `6d778ef` + #20 `639fc25`. Two merge commits, **no conflicts**, 1 351 tests all pass locally on the integrated tree (Sim 593, Host 86, Architecture 358, Core 278, Client 36); 1 375 with the 24 tests added by this audit. `tools/ci/expected_tests.json` merged cleanly. The default-ruleset state hash is unchanged by the integration and by the hiring cap added here (6 seeds x 3 600 ticks, identical hashes before and after).

## B. Audit of PR #18: PASS / FAIL per category

### B.1 Demography: PASS

- Exact integer arithmetic with a carried remainder per cohort; no RNG. Births and deaths happen once a month. Population cannot go negative (`Math.Min(population, deaths)`).
- New tests (`EconomyAcceptanceTests`): extreme rates (death 1000 permille a year -> monotone extinction to exactly 0; birth 1000 permille a year -> growth equals (1 + 1/12)^60, about 122 times in 5 years, ledger clean), 100 simulated years of one world with the ledger audited every year, per-tick bounds on `Employed`, `NeedSatisfaction`, `Population`, cash.
- Notes. (1) Births equal deaths exactly where need satisfaction is about 81% (45 = 30 + 80 x (1 - s)); below that the population shrinks **by construction**, so "needs at least 80%" and "stationary population" are the same criterion. (2) Arithmetic is `checked`: a pathological ruleset (birth rate near the validated maximum for 30+ years) throws `OverflowException` rather than wrapping. Loud, not silent; the validation range could be tightened. (3) Extinction is absorbing.

### B.2 Ownership and dividends: PASS

- Stakes are data; shares are validated (sum at most 1000 permille, per-rule and total); the unassigned remainder goes to the company country's treasury; the split uses `Money.Split` (exact apportionment); every payment is a ledger `Transfer`. Owners fund a wage shortfall only up to the balance they hold.
- Evidence: `C5OwnershipTests`, `AllocatedOwnershipTests`, the 100-seed experiments (0 ledger violations in all 1 500 variant-seed runs), and `TreasuryBalanceChangeEqualsTheReportedFlowsEveryTick` (new).
- Note: `Allocated` seeding (PR #19) picks owner accounts by `(company.Id + i) % pool`; deterministic, but ownership of a given company depends on the numbering of companies, not on a geographic rule. Fine for experiments; to be revisited if scenarios author ownership by hand.

### B.3 Public finance: PASS

- New tests: for three (tax, spending) settings over 240 ticks and four countries, **the treasury balance change equals tax + treasury dividends - public spending - treasury capital injections on every tick**. Each country is a **closed money system** (households + companies + treasury constant over 720 ticks, no trade). With tax 0 and spending 0 the ledger stays consistent over 4 simulated years.
- Reported flows are derived from ledger entries, so they cannot disagree with balances; the new test proves it.
- Behavioural note, important for design: the **spending policy is the dominant lever, tax is nearly neutral** (section C.3). Setting payout to 25% costs 7 points of employment and 14 points of population; 0% kills the country.

### B.4 `EconomyView`: PASS with notes

- New tests: a controller with two grants sees exactly those two countries, each equal field by field to the server view; revoking a grant removes the country at once; building and reading views every tick leaves the state hash unchanged (hash equality against an unwatched twin world).
- Notes. (1) `CountryView` (in the same snapshot) shows **every country's treasury, tax and spending policy to every viewer**, and `Settlements` carry live populations of all countries. That is ADR-0018's stated M1 position ("identical for every viewer") but is inconsistent with the stricter `EconomyView`; hidden information is later a content change in one place, as the ADR says. Ticket TEON-0036. (2) `Workforce` is computed at country level (`population x 600 / 1000`) while the engine floors per cohort; the two differ by at most the number of cohorts (3). Cosmetic. Test pins the bound.
- AI scoping is by construction: `AIObservation` carries only the own `CountryView` and own `CountryEconomyView`, never the world.

### B.5 Save/load: PASS with notes

- The existing `SaveGameAuditTests` (truncation of every 7th prefix, every token mutated with seven hostile replacements, duplicated and swapped command lines) and `SaveGameTests` pass; every failure is a named `SaveException`. New: rejected and foreign commands are not written; a loaded game reproduces every view field; a 360-tick game round-trips.
- Notes. (1) The checksum covers only the command lines; the header (tick, hash, seed) is protected because replay must reproduce the recorded state hash. (2) Version 1 only, no migration path yet (none needed: no earlier format existed). (3) `Load` discards replay results; a command that is rejected on replay is caught only by the hash mismatch. Correct but indirect.
- **Cost of loading** (measured on a loaded 24-core machine, so conservative): 0.42 s at 1 game year, 1.6 s at 5, 2.9 s at 10, 5.8 s at 20, 11.1 s at 40. Linear in game age. A save is 160 bytes. Snapshots are **not needed for M1**; an architecture that keeps the log as the source of truth is in `TEON-0156_ECONOMIC_CIRCULATION_AND_NEXT_MILESTONE.md` section 3.

### B.6 Determinism and ledger: PASS

Chunked advance equals single advance (existing and new tests); all four seeds of the integration produce identical hashes before/after the hiring cap; ledger violations 0 in 1 500 variant-seed runs; money minted equals money in existence in every run (`mint_drift` 0).

## C. Economy

### C.1 Definitions used here

| Term | Definition in this audit |
|---|---|
| Workforce | 60% of the population of every cohort (`Labour.WorkforcePermille`), regardless of age. A potential labour force, not an age band. |
| Nominal employment | Workers assigned to firms in the last production step, divided by workforce. This is `EconomyView.Employed`. |
| Productive employment | Worker-days that became output. **Measured here as 100.00% of nominal employment** (20 seeds, years 11-20: 0.00% paid idle labour), because extractor capacity exceeds hired labour and processors are capped by inputs. |
| Capacity utilisation | Production over capacity; 1.81 x job slots per workforce member exist, so slots never bind (PR #19). |
| Need satisfaction | Unweighted **mean over need goods** of consumed/needed, smoothed. Household budget is split equally across need goods, so cheap goods saturate and the mean overstates the staple: bread is bought at 56% of need when "needs met" reads 72%. |
| Structural labour demand | Workers needed if every need were met, per workforce member: consumption per person x labour per unit down to the deposit. About 51%. |

### C.2 Baseline results, long horizon

100 seeds x 20 years (PR #19's CSV, re-verified on 30 seeds cell for cell): population at the end 78% of the start (p10 63%, p90 88%, min 47%), employment 35% (31-37%), needs met 72% (64-77%), money held by households / companies / treasuries 6% / 52% / 41%.

50 seeds x 40 years (this audit): population at the end **71%** (p10 50%, p90 89%, min 33%), second-half employment 37% (34-39%), second-half needs 76% (70-80%), ledger violations 0, population stays inside the 0.3x-5x bound in all 50. **The population is still declining at 40 years** (78% at year 20); it does not stabilise. (The harness labels second-half columns `*_y11_20` whatever the horizon; with `--years 40` they mean years 21-40.)

The strongest single fact about the whole economy, measured per seed: **employment = structural labour demand x need satisfaction x 0.96** (PR #19; re-checked by the `cons-x` runs below).

### C.3 Required experiments (100 seeds each, paired against the 100-seed baseline)

Full tables with intervals: `docs/reports/economy-experiments-teon0156/PAIRED_VS_BASELINE.md`. "Clear" = the 95% bootstrap interval of the per-seed median difference excludes zero and at least 70% of the moved seeds move the same way. Differences are percentage points of the baseline medians (pop 78.3%, employment 35.1%, needs 71.9%).

| # | Question | Variant | Population end | Employment | Needs | Money held by households | Reading |
|---|---|---|---|---|---|---|---|
| 1 | State ownership | baseline (`StateHeld`) | 78.3% | 35.1% | 71.9% | 6% | reference |
| 2 | Mixed ownership | `own-A` (artisans and elites hold 10% each) | -1.0 | -1.0 | -1.3 | 28% | clear but tiny: nearly as good as state |
| 2 | | `own-B` (laborers 15%, artisans 15%, elites 20%) | -6.8 | -4.2 | -5.6 | 55% | clear fall |
| 3 | Concentrated private | `own-C` (elites 70% through 2 holders, artisans 15%) | **-41.9** | **-14.5** | **-28.5** | **91%** | collapse: owners hold the money, spend little |
| 4 | Level of need satisfaction | `cons-x0.5` (half the consumption) | **+21.3** | **-14.4** | **+11.9** (84%) | 34% | needs and population look excellent, employment halves |
| 4 | | `cons-x1.5` | -16.2 | **+9.2** | -8.8 | 3% | employment rises, needs and population fall |
| 5 | Dividends and money circulation | `payout-500` | -4.4 | -2.4 | -1.8 | 4% | more profit retained -> worse |
| 5 | | `payout-250` | -12.8 | -6.1 | -6.7 | 2% | strongly worse |
| 6 | Household demand -> employment | the two `cons-x` rows | | | | | employment follows demand almost one for one |
| 7 | Tax -> employment and firm health | `tax-0` | +0.4 (not clear) | +0.5 | +0.1 (not clear) | | firms hold 6 points more of the money |
| 7 | | `tax-20` | -0.8 | -0.6 | -0.2 (not clear) | | firms hold 4 points less |
| 7 | | `tax-40` | -1.9 | -1.7 | -1.5 | | firms hold 11 points less; treasury per head +34% |
| 8 | Treasury spending -> stability | `spend-500` | -5.3 | -2.8 | -2.2 | 4% | clear |
| 8 | | `spend-250` | **-14.2** | **-7.1** | **-7.1** | | treasury hoards, firms starve |
| 8 | | `spend-0` | **-66.7** (12%) | **-35.1** (0%) | -71 (1%) | 0% | **every one of 100 seeds collapses** |
| 8b | Tax under private ownership | `own-C` + `tax-40` vs `own-C` | n.s. | -1.0 | -1.5 | 88% | tax does not rescue a concentrated economy |
| 8b | Spending under private ownership | `own-C` + `spend-500` vs `own-C` | +0.5 | n.s. | n.s. | 89% | spending cannot help: the treasury owns nothing |

Release-rate experiment (lab only, 30 seeds, not committed because it changes a constant): paying dividends and public spending out over 10 or 3 days instead of 30 raises the household share of money from 3% to 17% and 35% and changes employment, needs and population by less than 3 points. **The speed at which money is released is not the binding constraint.**

Shock recovery (committed PR #19 data, 100 seeds): a two-year shock (tax 40%, spending 0) at year 5 leaves population 9 points lower and, among the survivors, employment +2.8 points and needs +4.8 points higher. **Need satisfaction can be raised by killing population**, so it must never be an acceptance criterion alone.

What the experiments say:

- **Tax is nearly neutral** (at most 1.7 points of employment from 0% to 40%) under state ownership. **The treasury payout rate is the dominant lever and has a cliff:** below about 50% the economy degrades fast; 0% is a total, permanent collapse.
- **Profit that does not return to households kills demand** (payout and ownership rows agree). Private ownership does not fail because it is private; it fails because owners are satiated after three goods and there is no investment to absorb their money. Both are missing mechanisms, not parameters.
- **Employment is bought with consumption, needs are bought with population.** No row in the table improves employment and needs together.

### C.4 Are PR #19's conclusions supported?

Supported at 100 seeds and paired: ownership ordering (A is within one point of state ownership; B worse; C collapses); payout monotonicity; consumption as the only honest employment lever; wage and hiring parameters irrelevant; the 51% structural ceiling; the dead-economy trap.
Stated too strongly: "100 seeds and 20 years suffice". They suffice for effects of one point and larger (the paired intervals are about 0.3 points wide at 100 seeds); they do **not** settle 40-year behaviour (population still falls) or any claim about differences below one point. The 30-seed variants in PR #19's table cannot separate effects under about 3 points; the paired re-run here removes that limit for the 15 contrasts that matter.
Two claims need a changed reading after this audit: `raw-cap-x0.5/x0.25` "raise employment because idle workers are paid" no longer reproduces once hiring is capped at productive capacity (fix in this branch; the default ruleset is unaffected).

### C.5 Diagnosis of the named problems

| Problem | Cause (evidence) | Scale | Effect on play | Minimal sensible fix | Side-effect risk | Test that confirms it |
|---|---|---|---|---|---|---|
| **Permanent dying of some countries** | Countries with **no grain and no wood deposit** (4 of 400, all four) hold all their money in households with nothing to buy; treasury and firms reach 0. Countries lacking grain only keep 28% of needs and 27% of population (14 of 400). Countries with every raw good: 0 of 282 die. | 1.0% die, 3.5% lose 70%+ | A country can be unplayable from day 1 | Short term: world generation guarantees one grain and one wood deposit per country (or the scenario declares the exception). Real fix: trade. | Changes every world generated; changes ruleset/world identity; no saves exist yet | 100 seeds x 20 years: zero countries below 5% employment; none below 50% of structural demand |
| **Population falls to about 72% in 40 years** | Birth 45 vs death 30 + 80 x (1 - s): stationary only at s = 81%; measured s = 72% median. Needs are limited by household budget for processed goods (bread 56%, wine 45%, furniture 74% of need; fish 100%). | median -22% at 20 y, -29% at 40 y; p10 -50% | The world slowly empties | None without a design decision: raise income/purchasing power (government purchases of goods, owner policy) or recalibrate consumption. Do **not** change the birth/death constants to fit. | tuning to the number defeats the purpose | acceptance criterion in C.6 |
| **About 52% of money held by firms** | Wage reserve = days x wage x **`TargetJobs`**, and `TargetJobs` is 0.83 of the workforce while 0.35 is employed (stale target: it shrinks only when stock exceeds 20 days of sales). | 52% of money, 2.4 x real need | None measured: `reserve-0` and a 10-day or 3-day release change employment and needs by under 3 points. It is a **presentation and budgeting error, not a cause of weak demand.** | Size reserve and target from realised sales and headcount | small; reserve is cash, not hiring | company share of money < 30% with paired interval of employment, needs, population containing 0 |
| **Paying idle workers** | Latent only: workers hired beyond an extractor's or processor's capacity were paid but produced nothing. **Not active at default values** (0.00% of employed in 20 seeds; capacity 1.25 x slots). Reachable by any ruleset with capacity below slots; made `raw-cap-x0.25` look like higher employment. | 0% default | none at default | **Fixed in this branch:** hiring is capped at the plant's capacity in worker-days; default hashes identical; `HiringNeverExceedsWhatTheFirmCanTurnIntoOutput` fails without the fix | none for the default ruleset | `EconomyAcceptanceTests.HiringNever...` (mutation-checked) |
| **No demand for some raw goods** | Stone, ore, iron and tools have no consumer: no cohort needs them and the only recipe using iron makes tools. They hold 0.58 of the workforce in job slots and employ nobody; prices sit at the floor. | 4 of 12 goods | Dead content; the player sees goods that do nothing | Government purchases (design doc 2.1) or consumers for them; not a tuning change | adds a policy lever | after purchases: employment in those chains > 0 with needs unchanged within the interval |
| **Profit -> demand loop not closed** | Under state ownership it is closed through the treasury **only if payout is high**; `payout-250` -6 points employment, `spend-250` -7. Under private ownership it is open: owners hold 91% of money. | see C.3 | The player can wreck the economy with one slider; no warning | UI warning for hoarding (design doc), purchases, and an investment sink before offering private ownership | none | `spend-*` and `own-C` rows must improve after the mechanism is added |

### C.6 Proposed acceptance criteria for M1 (replacing "employment 40-98%" and the TEON-0155 hypothesis "median 60-85%, p10 50%")

The hypothesis is **not endorsed**. Reasons: the structural ceiling is 51% of the workforce at 0.06 units per person per day and one unit per worker per day; doubling consumption (`cons-x2`, PR #19) reaches 53% employment only with needs at 57%; no variant reaches both 60% employment and 80% needs. Employment is therefore a **reported dependent measure** whose value is set by a designer constant (consumption versus productivity), not an acceptance target.

Proposed, measured over 100 seeds x 20 years and 50 seeds x 40 years, in countries with every staple endowment, on the exact head under test:

| # | Criterion | Now | Status |
|---|---|---|---|
| 1 | Ledger violations, mint drift, hash chunk-equivalence, cross-OS probe: zero | 0 | PASS |
| 2 | **Self-consistency:** employment at least 0.90 x structural demand x needs (no hidden idle labour) | 0.96 | PASS |
| 3 | **Needs:** median at least 80%, p10 at least 65% | 72% / 64% | FAIL |
| 4 | **Population:** at 40 years median at least 90% of the start, and falling by less than 0.5% a year over years 31-40 | 71%, still falling | FAIL |
| 5 | **No dead country** among countries with all staples; and every country has all staples (or the scenario says otherwise) | 0 of 282; 4 of 400 overall | PASS / FAIL |
| 6 | **Dependence:** employment never reported as a stand-alone target; shown as paid-work share of population (about 21%) and share of structural demand | 21% / 96% | n/a |
| 7 | **Money honesty:** companies hold under 30% of money; "open jobs" within 15% of what firms attempt to fill | 52%; 0.83 vs 0.35 | FAIL |
| 8 | **Policy sanity:** no single slider setting inside its legal range destroys a healthy economy without a warning | spend below 50% does | FAIL |

Needs and population (3, 4) must be read together with the shock result above: neither is acceptable alone.

## D. AI (PR #20, with #13)

**Quality of the policy.** `AdaptiveTaxPolicyAI` reads two things only: `NeedSatisfactionPermille` and `treasury < wages of the last tick x 3`. It does not read employment, firm cash, public spending, flows or any history. It cuts tax when needs are under 65%, raises it when needs are at least 80% and the treasury is thin. Because needs are under 80% in about 9 of 10 countries, it spends nearly all its time cutting to the floor of 5%.

**30 seeds x 4 countries x 20 years** (120 country runs per row; medians; the AI controls all four countries; scratch harness in the audit notes):

| Policy | Employment (p10-p90) | Needs | Population end | Treasury share of money | Tax at end | Dead countries |
|---|---|---|---|---|---|---|
| none (default 10%) | 35.5% (27-40) | 70.4% | 78% | 44% | 10% | 2/120 |
| fixed 0% | 35.4% | 70.0% | 80% | 38% | 0% | 2/120 |
| fixed 5% | 35.1% | 70.3% | 79% | 42% | 5% | 2/120 |
| fixed 20% | 34.5% | 69.2% | 78% | 50% | 20% | 2/120 |
| fixed 40% | 33.5% | 68.1% | 76% | 57% | 40% | 2/120 |
| adaptive (defaults) | 35.4% (28-40) | 70.4% | 79% | 42% | median 5% (5-15) | 2/120 |
| adaptive, range 0-40% | 35.7% | 70.2% | 79% | 38% | median 0% | 2/120 |
| adaptive, thresholds 50/70 | 35.9% | 70.5% | 79% | 42% | median 5% (5-20) | 2/120 |

After a one-year shock (tax 40%, spending 0, year 3) the adaptive policy walks the rate down in 250-point steps (14 months) and ends at employment 36.6%, needs 72.9% (fixed 5%: 36.5% / 72.4%). When spending is held at 0 for the whole run **every policy, including the AI, ends in total collapse**: the AI controls the lever that matters least.

Answers to the brief:
- *Does it decide on the real condition of the economy or one indicator?* One indicator plus one treasury ratio. It cannot see the spending slider's effect, firm health or employment.
- *Oscillation and hysteresis:* median 2 tax changes in 20 years; at most 16 in the shock run; the 650/800 band and the monthly cooldown prevent chatter. The new test `AdaptiveTaxPolicyNeverReversesDirection...` allows at most 6 reversals in 8 years on 6 worlds.
- *Extremes:* the rate stayed between 5% and 20% in every run, in steps of 250; deterministic (hash equal on two runs of each of 8 seeds); at most one change per 30 ticks.
- *Information and authority:* the observation type carries only the own country's views; the AI submits `ControllerCommand`s through `ISimHost.Submit`, is rejected for countries it has no grant on (`AIWithoutAGrantCannotCommand...`), and **never runs on load** (`ReplayOfAGameWithAIIsEquivalentAndNeverInvokesTheAI`). It has no reference to `Simulation`.
- *Verdict:* **safety PASS, determinism PASS, authorization PASS, benefit NOT SHOWN.** Under state ownership tax moves outcomes by under two points, so no tax policy can be told apart from another; there is not enough economic leverage in the tax command for a meaningful AI. The honest use of PR #20 is as the controller contract and its tests. A useful economic AI needs the **spending** command in its remit (it is the dominant lever) and a richer observation (employment, treasury trend), and should be built after government purchases exist. Tracked in TEON-0033-W.

## E. Ownership model

Comparison, recommendation and the distinction between first scenario, engine mechanism and scenario-configurable models are in `TEON-0156_ECONOMIC_CIRCULATION_AND_NEXT_MILESTONE.md` section 4. The measurements above are its evidence. **Recommendation:** state ownership for the first scenario, mixed allocations available as ruleset data, concentrated private ownership only together with an investment mechanism and owner consumption. Decision belongs to the owner (section G).

## F. Repository

- Worktrees (all new, none of the user's existing worktrees touched): `/home/camilleus/projekty/project-imperium-teon0156` (branches `audit/teon-0156-integration`, `audit/teon-0156-acceptance`), `/home/camilleus/projekty/project-imperium-teon0156-lab` (detached, throwaway constant experiment, no commits).
- `origin/main` is still `371cfe246f8515ea7c2f5eaee59e24f695f23289`. The dirty worktree `/home/camilleus/projekty/project-imperium` (branch `docs/multi-world-audit`) was only read, never written. No PR was merged, no force push, no branch protection change, no CI bypass.
- This branch adds: `EconomyState.Tick.cs` (`UsefulJobs`), `EconomyDiagnostics.cs` (same cap in the dry run), `EconomyAcceptanceTests` (9) and `EconomyAcceptanceHostTests` (15), `Variants.cs` (`spend-0`, `spend-250`), `paired.py`, the 100-seed artefacts, three documents, ticket updates and the test manifest.
- Tickets. Closed **DONE** with evidence (merge SHA, green push CI on the merge commit, independent re-run on the integrated tree): TEON-0010-W, TEON-0011-W, TEON-0012-W. Annotated, left open: TEON-0018-W (criteria met, scope not), TEON-0021-W, TEON-0031-D, TEON-0032-H, TEON-0033-W. New: TEON-0034-W honest targets and reserves, TEON-0035-W staples per country, TEON-0036-A viewer visibility, TEON-0037-W government purchases, TEON-0038-D acceptance criteria and calibration (owner), TEON-0039-W budget screen and notifications, TEON-0040-A snapshot design (deferred), TEON-0041-W hiring cap (implemented here), TEON-0042-M demography validation. No ticket was duplicated. No human GitHub review exists on PR #10-#12; the owner may reopen them.
- Exact SHAs, CI links and test counts are in the pull request description of the acceptance branch.

## G. Decisions only the owner can take

1. **Initial ownership model for the first scenario** (A state, B mixed, C private). Recommendation A, with B as data. Not decided here.
2. **What "acceptable economy" means for M1.** Approve, change or reject the criteria in C.6; in particular whether employment stays a *reported* measure and whether the stationary-population criterion (4) applies to M1 or only to later milestones.
3. **Consumption versus productivity calibration** (`ConsumptionPerPerson` 0.06, one unit per worker per day). It decides the employment level and is a designer constant. Halving it gives needs 84% and stable population with 20% employment; raising it does the reverse. Choose a target feel, then the number.
4. **Whether world generation may guarantee staples per country** before trade exists (changes generated worlds and world identity).
5. **Whether to land government purchases as the first fiscal mechanism** (design document section 2) and defer investment and private capital.

Everything else in this report is a technical finding with a proposed fix and does not need a decision.
