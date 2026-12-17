# TEON-0158-LW report: economic foundations, world generation and integration readiness

**Date:** 2026-12-17. **Actor:** claude-agent-teon0158-lw. **Final status:** `SUBSTANTIAL PROGRESS — OWNER DECISION REQUIRED`.

Nothing was merged, no base consumption, productivity, wage model, ownership default or purpose of government purchases was changed, and the owner's dirty worktree `project-imperium` was not touched (section I).

Evidence: `docs/reports/economy-experiments-teon0158/` (raw CSVs, `results.md`, audits, `productivity/`). All runs use the same worlds per comparison (paired by seed), 4 countries, 100 seeds x 20 years unless stated. Every experiment is reproducible with `tools/Imperium.Experiments` (`--list`, `--variants`, `--firm-audit`, `--capacity-audit`, `--guarantee-audit`).

## A. World generator (TEON-0045-H, PR #23, IN_REVIEW)

**Problem.** For some seeds a generated country was not contiguous, `WorldValidator` rejected the world and `Simulation.Create` threw (4 countries: seeds 1543, 1606, 3269, 5271, 6062, 6556 and 11 more of 20 000; 5, 6 and 8 countries similar).

**Cause.** Provinces were dealt to countries in the lattice snake order, which is a path only while every lattice neighbour pair shares a border on the Voronoi map. Jittered sites sometimes sever one lattice link, and a run of the snake then spans two provinces that do not touch. The fault was in the dealing rule, not in the validator.

**Fix** (`WorldGenerator.DealingOrder`). The order is now a path through the real adjacency graph that prefers the snake order and falls back to a depth-first search only where the map broke a link. Any consecutive run of such a path is contiguous. Worlds whose map keeps every lattice link keep the exact old allocation, which is tested (`WorldsWhoseMapKeepsEveryLatticeLink_StillGetTheSnakeAllocation`). No seed-specific exception exists.

| Check | Result |
|---|---|
| Known bad seeds | all pass (`KnownSeveredLatticeSeeds_...`) |
| Seeds 1..20 000 x 2..8 countries (140 000 worlds) | 0 validator errors |
| 65 000 further worlds over 1..24 countries | 0 validator errors |
| Unowned province, country without province, isolated province, disconnected province graph, cells of a province not connected | all rejected by the validator and 0 occurrences |
| Determinism | `ResolvedWorld_IsDeterministic`; CI probe-compare identical on Linux, Windows, macOS |
| Map diversity | unchanged for every world that did not fail before (snake allocation retained); only the about 0.05 percent that used to throw differ |
| CI on head `fc1ef3a` | build-test x3 OS, probe-compare, client-smoke, ticket-registry all green |

**Save compatibility.** Worlds that used to be creatable are generated identically, so no existing save changes meaning. The worlds that changed could not be created before, so no save of them exists. Save format stays v2 (`SaveGame.FormatVersion`); the generator has no version number of its own, and the first change that alters worlds which already exist must add one (see decision 5).

**Three levels, kept apart.**
1. *Generator correctness* (always required): every province owned, every country non-empty, province graph connected, adjacency derived from the map. Enforced.
2. *Scenario constraint*: in the M1 scenario each country is one contiguous territory. Today this is a hard rule in `WorldValidator` for all worlds.
3. *Political geography* (future): islands, exclaves and overseas territories are not modelled. The contiguity rule should move from the validator into the scenario or ruleset as an explicit flag when such a scenario exists. Not done now because no scenario needs it; recorded here so the rule is not mistaken for a law of the engine.

## B. Economy: what the model actually does

### B.1 Origin of the headline numbers

The earlier figures are real, but they are one fact seen from several sides, not independent findings.

* **Output is employment.** One worker-day makes exactly one unit (`EconomyState.Tick.cs`; recipes use `LabourPerBatch`). Production per worker is 1.00 for every firm kind (`firm-audit.console.txt`). It is a constant, not a parameter and not a ruleset value.
* **Employment is the smaller of what firms want and what they can fill from inputs and cash.** Firms target 0.80 of the workforce; input-limited and cash-limited jobs are both 0.457 of the workforce at the end; employed is 0.356. Idle employment is 0.000 in every seed because hiring is capped at productive capacity.
* **Money is closed and circulates.** Median per head and day: wages 0.150, treasury returns 0.065 (dividends 0.051 + tax 0.015 go in, public spending comes out), household income 0.250, household purchases 0.200, basket cost 0.360. Labour income is 0.494 of value added.
* **Why income covers 56 percent of the basket.** In a closed circular flow households can buy exactly what is produced: income 0.250 divided by an average price of about 1.15 is 0.217 units per head, which is the production per head. The basket needs 0.312 units per head. Income over basket cost (0.56) and production over need (0.70) are the same shortfall measured in money and in units. Neither causes the other.
* **Supply is ten times demand only for goods at the price floor.** Four of twelve goods (stone, ore, iron, tools) have no consumer and employ nobody; 46 percent of goods sit at the floor price; their supply is 17 times their demand. This is why capacity utilisation is 18 percent: about 30 percent of installed capacity belongs to goods nobody can demand.

### B.2 Firm audit (median over 100 seeds, late half; per firm kind, 4 countries)

| kind | employed | capacity | produced | wages/day | revenue/day | profit/day | stock | utilisation |
|---|---|---|---|---|---|---|---|---|
| grain | 1186 | 1500 | 1186 | 1620 | 2269 | 649 | 10 359 | 0.79 |
| fish | 731 | 1900 | 731 | 270 | 374 | 104 | 8 582 | 0.38 |
| wood | 212 | 1350 | 212 | 55 | 76 | 21 | 2 772 | 0.16 |
| wool | 416 | 1950 | 416 | 197 | 267 | 70 | 4 881 | 0.21 |
| bread | 620 | 1929 | 620 | 341 | 1528 | -0.6 | 5 586 | 0.32 |
| cloth | 416 | 1929 | 416 | 104 | 382 | 11 | 4 415 | 0.22 |
| furniture | 213 | 1929 | 213 | 71 | 345 | 4.5 | 2 031 | 0.11 |
| wine | 35 | 1929 | 35 | 16 | 84 | -0.5 | 335 | 0.02 |
| stone, ore, iron, tools | 0 | 1250-1929 | 0 | 0 | 0 | 0 | stock only | 0 |

Active workers equal employed workers everywhere (no idle hands). Processors earn about zero: bread and wine are at or below break-even; the wage floor of a quarter of gross value and the equal-split household budget decide this, and both are calibration choices, not consequences of the mechanism.

### B.3 Indicators: definitions and what the UI claims

The simulation measures nine different things that the UI and earlier reports call "employment" or "needs". Proposed definitions (ticket TEON-0046-W; none changes simulation state):

| Indicator | Definition | Baseline |
|---|---|---|
| Employed share | employed / workforce (workforce = 60 percent of population) | 0.356 |
| Active share | labour consumed by the day's production / workforce | 0.356 |
| Capacity utilisation | produced units / capacity of goods with any demand | not yet measured; 0.181 over all capacity |
| Labour demand | sum of firm targets / workforce | 0.805 |
| Unfilled labour demand | targets minus jobs fillable from inputs and cash | 0.45 of workforce |
| Unemployment | workforce minus employed, / workforce | 0.644 (structurally 0.49 even with full basket) |
| Idle capacity | capacity minus produced | 0.82 of capacity |
| Output per worker / per active worker | produced / employed, produced / active | 1.00 / 1.00 |
| Needs satisfaction | unweighted mean of consumed / required per need good | 0.723 |

Mismatches found: "capacity utilisation" counts capacity nobody can demand; "needs" is an unweighted mean in which a saturated cheap good offsets a missing staple; "employment" alone hides that active work equals employment by construction. The harness diagnostic "labour for full needs / workforce" is computed from recipes at k=1 and does not scale with a productivity setting (limitation, section C).

### B.4 Consumption, needs and demography

Needs are in units per person per good per day (`ConsumptionPerPerson`, 0.06) and priced at market prices for the basket cost. The household budget is split equally across need goods; a good that sells out leaves part of the budget unspent and it is not reallocated. Births and deaths depend only on the satisfaction ratio (`DemographyRules`), so lowering the requirement raises satisfaction and population while absolute consumption falls 42 percent (`cons-x0.5`, TEON-0157). **Base consumption was not changed.** No double counting of consumption was found in the ledger tests (0 violations, 0 mint drift in every run).

## C. Experiments

Paired by seed against `baseline`; 95 percent bootstrap CI of the median per-seed difference; "up/down" counts seeds. Full tables: `economy-experiments-teon0158/results.md`.

| Lever (one change at a time) | Pop end/start | Employed | Needs | Verdict (100 seeds) |
|---|---|---|---|---|
| baseline | 0.793 [0.692-0.883] | 0.356 [0.337-0.376] | 0.723 [0.664-0.774] | 26 of 400 countries below 50 percent |
| Wage share 0.50 / 0.85 | -0.029 / +0.023 | -0.021 / +0.017 | -0.017 / +0.008 | clear, small |
| Minimum wage 200 | -0.001 | -0.001 | -0.002 | no effect |
| Tax 0 / 40 percent | +0.005 / -0.020 | +0.005 / -0.018 | +0.001 / -0.016 | small |
| Public spending 0 / 500 | -0.677 / -0.059 | -0.356 / -0.034 | -0.714 / -0.029 | spending is the circulation channel |
| Gov purchases 30 percent (gp-mid) | +0.004 | +0.004 | +0.001 | not distinguishable |
| Demand for all goods | -0.037 | +0.025 | -0.014 | clear, wrong direction for needs |
| Price cover 5 / 20 days | +0.022 / -0.391 | +0.013 / -0.153 | +0.007 / -0.210 | cover days are a fragile parameter |
| Raw capacity x0.5 | -0.148 | -0.030 | -0.087 | grain-bound |
| Processor jobs x2 | -0.004 | -0.001 | -0.004 | no effect |
| Workforce 45 percent | -0.002 | +0.118 | -0.001 | employment moves, welfare does not |
| Consumption x0.5 / x1.5 / x2 | +0.228 / -0.167 / -0.270 | -0.147 / +0.101 / +0.187 | +0.120 / -0.088 / -0.145 | a ratio, not a lever (B.4) |
| Ownership mixed (own-A) | -0.006 | -0.009 | -0.011 | neutral to slightly negative |
| Ownership concentrated private (own-C) | -0.423 | -0.140 | -0.255 | collapse without owner consumption and investment |

State and mixed ownership are the only configurations that are stable today; the engine supports all three without code change. Ledger violations and mint drift are 0 in every run listed.

### C.1 Productivity (section 5 of the mission; owner-gated)

Productivity is not a parameter, so the experiment is a **throwaway patch** applied only to produce these numbers (`productivity/experiment-productivity.patch`, not part of any PR): output per worker-day is multiplied by k, wages follow the value a worker adds so they scale with k, the number of useful jobs scales with 1/k. Check: k=1 reproduces the earlier baseline bit for bit on all 100 seeds.

| Median [p10-p90], 100 seeds x 20 y x 4 countries | k=0.5 conservative | k=1 base (current) | k=2 high | k=4 very high |
|---|---|---|---|---|
| Population end/start | 0.560 [0.488-0.626] | 0.793 [0.692-0.883] | 0.864 [0.747-0.955] | 0.842 [0.730-0.933] |
| Employed / workforce | 0.603 [0.558-0.641] | 0.356 [0.337-0.376] | 0.184 [0.172-0.193] | 0.089 [0.083-0.094] |
| Needs satisfaction | 0.590 [0.549-0.631] | 0.723 [0.664-0.774] | 0.766 [0.693-0.814] | 0.752 [0.679-0.806] |
| Units consumed / person / good / day | 0.035 | 0.043 | 0.046 | 0.045 |
| Income / basket cost | 0.447 [0.372-0.526] | 0.560 [0.462-0.662] | 0.591 [0.496-0.676] | 0.563 [0.471-0.645] |
| Basket cost per head per day | 0.547 | 0.358 | 0.316 | 0.310 |
| Goods at price floor (share) | 0.416 | 0.455 | 0.500 | 0.526 |
| Countries below 50 percent (of 4) | 1 [0.9-2] | 0 [0-1] | 0 [0-1] | 0 [0-1] |

Paired against k=1: k=2 gives needs +0.036 [+0.033,+0.038] (100/0), population +0.065, employment -0.173; k=4 gives needs +0.027, population +0.046, employment -0.268 and **no change in income over basket** (+0.000 [-0.009,+0.005]).

Reading. Productivity changes how many people a given demand employs, not how much households can buy. Needs rise by 4 points when productivity doubles and then fall back, because purchasing power is set by the circular flow, which productivity does not enlarge (income over basket stays 0.56-0.59). Low productivity (k=0.5) puts the economy against the labour limit: employment 0.60, but prices rise (basket cost +53 percent), needs fall by 13 points and one country in four ends below half its population. Very high productivity produces unemployment (employment 9 percent) and more goods at the floor price without improving welfare.

**Recommendation (owner decision 1).** Do not use productivity to hit a needs target; it cannot. Choose the intended productivity by the labour the full basket should cost: at k=1 the full basket needs 0.51 of the workforce, at k=2 it needs 0.25. Recommended **base k=1 for M1 as is**, with the choice stated as intent and productivity made an explicit hashed parameter (TEON-0048-W) so that any later change is a recorded decision. Raising k to 2 is defensible only together with a source of new demand (investment, trade, exports); without it, 82 percent of the workforce is unemployed or inactive.

Limitations: one scaling mechanism (uniform across goods); the structural labour diagnostic does not follow k; 20-year results for 100 seeds, 40 years for 20 seeds (C.2).

### C.2 Long run

20 seeds x 40 years x 4 countries (`productivity/results-y40.md`), same seeds for every k. Median [p10-p90]:

| | k=0.5 | k=1 (current) | k=2 |
|---|---|---|---|
| Population end/start | 0.424 [0.383-0.528] | 0.714 [0.605-0.869] | 0.811 [0.670-0.990] |
| Employed / workforce | 0.716 | 0.377 | 0.188 |
| Needs satisfaction | 0.675 | 0.756 | 0.786 |
| Income / basket cost | 0.555 | 0.614 | 0.630 |
| Countries below 50 percent (of 4) | 2 [1-3] | 1 [0-1] | 1 [0-1] |

The 20-year picture holds and does not converge to anything better: at k=1 population drifts from 0.793 (year 20) to 0.714 (year 40) while needs rise slightly (0.723 to 0.756) and employment from 0.356 to 0.377, i.e. a slowly shrinking population in a stable economy, not a collapse. Paired differences are the same sign as at 20 years in 20 of 20 seeds (k=2: needs +0.025 [+0.021,+0.031], population +0.087; k=0.5: needs -0.081, population -0.288). Per-country results for the 20-year baseline (countries 1 to 4 analysed separately) are in `results.md`: all four are within a few points of each other (population 0.77-0.86, needs 0.69-0.74, employment 0.34-0.37), so no country is a systematic outlier and the worst-seed cases come from the map, not from the country slot.

### C.3 Confidence and limits

High: direction and sign of every effect in the table (100/0 or 0/100 on paired seeds, CI excluding zero) for consumption, productivity, public spending, ownership. Medium: wage share and tax (small effects, consistent sign). Not distinguishable: minimum wage, processor jobs, workforce share on welfare, government purchases. Limits: 4 countries per world; M1 default ruleset only; no trade, no investment, no events; "collapse" is a population ratio below 0.5, which is partly a demography artefact (B.4); the cause of the 26 collapsed countries in baseline (22 with every raw good present) is still not identified.

## D. Government purchases (PR #22; no new functions added)

| Question | Answer from the data |
|---|---|
| Needed in the first scenario? | No. Cash transfers of the same outlay beat purchases in kind (TEON-0157: purchases with spending cut to 70 percent are worse than cash: employment -0.6 pp, needs -0.4 pp, population -0.8 pp). In this run `gp-mid` is not distinguishable from baseline on 100 seeds (employment +0.004 [+0.002,+0.006], 66/34). |
| Should a state purchase mean immediate consumption? | Today yes, by construction. That makes purchases a worse version of cash transfer: it spends the same money and removes the household's choice of goods. It is only meaningful once purchased goods have somewhere to go that is not immediate consumption. |
| State warehouse? | Not needed for any decision the player can take now. |
| Strategic reserves? | Not needed for playability yet; they only matter once trade or shocks make scarcity a risk. |
| A real decision or an extra slider? | An extra slider. The player chooses cash against goods and which goods, but the data say cash is at least as good, so there is no trade-off to weigh. |
| Optional scenario policy? | Yes. The mechanism is technically correct: bounded budget, deterministic, ledger-booked, saved and replayed. |

**Statement.** The feature is technically sound and gameplay-neutral to negative in the M1 scenario. I recommend keeping the code but shipping it off by default as an optional scenario policy, and not building reserves, warehouses or infrastructure for it in M1 (decision 2). The staple deposit guarantee in the same PR is a separate matter (section D2) and does not depend on it.

### D2. GuaranteedDeposits audit

Measured over 2 000 seeds x 4 countries (`audits/guarantee-audit.md`):

* Deterministic: yes (derived from the world seed, fixed richness 3). Represented in `RuleParameters` and enforced by the validator with the same list the generator uses (`WorldValidator` lines 120-131 check the guaranteed goods from the ruleset).
* Geography: 827 of 2 000 worlds (41.4 percent) get at least one added deposit, 985 of 8 000 country slots (12.3 percent) change; 1 033 deposits added (378 grain, 655 wood); the remaining 88 percent of slots are untouched.
* **Defect.** 145 of 1 033 added deposits (14 percent) sit on terrain the generator's own table says cannot hold that good. The rule places presence, not viability.
* Does not create country-specific advantage: it adds what is missing, at the lowest fixed richness, to any country.
* Viability: presence does not make a country self-sufficient. Grain capacity over need at start has median 0.66 (p10 0.23), below 1.0 in 81 percent of countries, with or without the guarantee; wood improves from 18 percent below 1.0 to 8 percent. Fish 17 percent, wool 7 percent.

| Option | Geography kept | Countries doomed | New systems | Verdict |
|---|---|---|---|---|
| Full guarantee of presence (now) | 88 percent of slots untouched | doomed by absence: none; doomed by shortfall: still 81 percent below grain need | none | acceptable stop-gap |
| Minimum strategic availability (capacity ratio, capped number of altered provinces) | most | fewer | none | **recommended** (TEON-0047-W) |
| Generator limits (reject bad worlds) | yes | none | none | rejected: retries make seeds unpredictable |
| Trade and substitution | fully | none | trade | right long term, not available |

Not all countries need to be self-sufficient. The recommended rule sets a floor, not parity, and leaves hard countries possible; the owner approves the floor and the tolerance (decision 3).

## E. Integration readiness

Verified on 2026-12-17 against GitHub; `origin/main` = `371cfe2`.

| PR | Base | Head | CI on exact head | State |
|---|---|---|---|---|
| #18 | main | `9b2a39d` | green (3 OS, client-smoke, ticket-registry, probe-compare, GitGuardian) | open, mergeable |
| #19 | feat/m1c-c5-demographics (#18) | `6d778ef` | green | open, included in #21 |
| #20 | feat/m1c-c5-demographics (#18) | `639fc25` | green | open, included in #21 |
| #21 | feat/m1c-c5-demographics (#18) | `887beb1` | green | open draft; contains #18, #19, #20 |
| #22 | audit/teon-0156-acceptance (#21) | `7e66a28` | green (macOS finished) | open draft |
| #23 | feat/m1d-government-demand (#22) | `fc1ef3a` | green | open draft, TEON-0045-H |

`9b2a39d` (#18) is an ancestor of `887beb1`, which is an ancestor of `7e66a28`, then `fc1ef3a`: the chain is linear, so there is a single integration order. PR #13, #14 and #17 are still open on the old main (#14 conflicts) and are outside this chain.

**Plan (nothing merged).**
1. Owner merges #18 into main (or #21 after retargeting; #19 and #20 then close as included). Verify the new main by full CI at the exact merge SHA.
2. Retarget #22 to main; its base then contains everything it was built on, so the diff is only M1.D. No update-branch is needed and none was run. If main moved in between, rebase #22 and #23 and re-run CI on the exact new heads.
3. Independent audit of #22 by someone other than the author, with the owner's decision 2 applied (purchases on or off by default) before merge.
4. Merge #23 after #22 (it is independent of purchases; it could be retargeted to main earlier at the cost of rebasing).
5. Ticket updates only after merge, with `--verify-github`.

Save compatibility: format v2 is the version #18 introduces, so no older economy save exists to break; #22 adds a purchase command that saves made before it cannot contain; #23 does not change worlds that could be created before (A). I did not run a cross-version load test of #22 saves on the #18 build; it is a check for the independent audit in step 3. The generator needs its own version number the first time a change alters existing worlds (decision 5, ticket not opened yet because nothing needs it).

## F. Ticket system

| Ticket | Registry state | Finding |
|---|---|---|
| TEON-0010-W, 0011-W, 0012-W | DONE | DONE rests on the author's note; three audit notes say independent acceptance is missing. Not changed. The tool only allows DONE to OPEN, so the true state (needs review) cannot be recorded without reopening. Proposed tool fix: TEON-0049-LW. |
| TEON-0018-W, 0021-W | OPEN | Implemented in PR #18, correctly still OPEN until it is merged. |
| TEON-0031-D | OPEN, NEEDS_DEFINITION | Analysis done (ownership model); owner decision pending. |
| TEON-0032-H | OPEN | Its 60-85 percent employment target is invalid (section B); replaced by TEON-0038-D once decided. |
| TEON-0033-W | OPEN | AI compatibility reviewed in TEON-0033 report. |
| TEON-0034-W | OPEN | Firm hoarding of money not fixed. |
| TEON-0035-W | IN_REVIEW | Guarantee implemented; viability defect found (D2) and tracked as TEON-0047-W. |
| TEON-0037-W / 0043-W / 0044-H | OPEN | Purchases: acceptance blocked by decision 2. |
| TEON-0045-H | IN_REVIEW | Done on PR #23; independent acceptance needed from someone other than the author. |

New tickets (all OPEN, no duplicates; each has scope, acceptance, dependencies and source): **TEON-0046-W** honest indicators, **TEON-0047-W** staple viability, **TEON-0048-W** production per worker as a parameter, **TEON-0049-LW** DONE to IN_REVIEW in the ticket tool. The registry was edited only through `tickets.py` and validates (49 tasks).

## G. M1.E proposal

Full plan in `M1E_PLAN.md`. **Goal: an economy the player can read and trust.** Scope: E1 honest indicators (TEON-0046-W, TEON-0019-W), E2 calibration by stated intention (TEON-0038-D, TEON-0048-W), E3 staple viability (TEON-0047-W), E4 three notifications and a budget view (TEON-0039-W). Out of scope: reserves, warehouses, infrastructure, investment, trade, economic AI, price charts, events, new purchase features. Acceptance criteria are in the plan. Priority: E1, then decisions 1 and 3, then E2/E3, then E4.

## H. Owner decisions (maximum five)

1. **Intended productivity and calibration (TEON-0038-D).** *Alternatives:* keep k=1 (full basket needs 51 percent of the workforce); k=2 (25 percent, 82 percent of workforce unemployed without new demand); k=0.5 (labour-bound, prices up, needs down). *Consequence:* decides what "full needs" means and what the acceptance criteria are. *Recommendation:* keep k=1, record it as intent, make it a parameter. *Blocks:* TEON-0048-W, E2. *When:* before M1.E calibration starts.
2. **Government purchases (TEON-0043-W).** *Alternatives:* ship on, ship optional and off by default, remove. *Consequence:* the data show no benefit over cash. *Recommendation:* keep the code, off by default, no reserves or warehouses in M1. *Blocks:* acceptance of #22 and TEON-0037/0043/0044. *When:* before #22 is merged.
3. **Staple viability floor (TEON-0047-W).** *Alternatives:* presence only (today); minimum capacity ratio with capped alterations; none. *Consequence:* how many countries start doomed (grain below need in 81 percent). *Recommendation:* capacity floor with a cap on altered provinces, a number to be fixed by the owner. *Blocks:* TEON-0047-W. *When:* can wait until after #22 integration.
4. **Default ownership (TEON-0031-D).** *Alternatives:* StateHeld, mixed (own-A, neutral), concentrated private (collapses without investment). *Recommendation:* StateHeld for M1, engine unchanged. *Blocks:* TEON-0031-D, calibration baseline. *When:* before E2.
5. **Independent acceptance and merge order.** *Alternatives:* review TEON-0010-0012 and TEON-0045-H now by a different actor, or accept author notes. *Recommendation:* independent review; merge #18 first, then retarget #22 and #23. *Blocks:* closing 0010-0012, 0045-H, 0035-W. *When:* now, it gates all integration. Also decide whether the generator gets a version field now.

## I. Repository

* `origin/main`: `371cfe2` (unchanged).
* Branch `fix/teon-0045-h-territorial-contiguity`, worktree `/home/camilleus/projekty/project-imperium-gen`, PR #23, code head `fc1ef3a`. The TEON-0158 work is on `docs/teon-0158-economy-audit` (stacked on #23); see its head SHA in the PR.
* Tests run: Sim, Host, Core, Architecture and Client suites in CI on `fc1ef3a` (green); WorldContiguityTests locally; experiment runs recorded under `docs/reports/`. CI for the TEON-0158 branch head is listed in its PR.
* The owner's worktree `/home/camilleus/projekty/project-imperium` was only read (`git status`, `git worktree list`); its modified and untracked files are as they were at the start (docs/README.md modified; ADR 0016-0018, `docs/architecture/`, `docs/reports/`, `NEXARA_INTELLIGENCE_ARCHITECTURE.md` untracked).
