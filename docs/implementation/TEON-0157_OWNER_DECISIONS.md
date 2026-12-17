# TEON-0157 owner decisions for M1.D

**Status:** recommendations for the owner. Nothing here changes the default ownership model, base consumption, wages, taxes or productivity. **Date:** 2026-12-17.
**Evidence:** `docs/reports/economy-experiments-teon0157/` (100 seeds x 20 years, 4 countries per world; 12 seeds x 40 years; every number below comes from there). "Before" is PR #21 head `887beb1`; "after" is this branch. All figures are medians over seeds, with p10-p90 in brackets, for the second half of the run unless stated.

## 2.1 Ownership model

Three things were being called "the ownership model" and they should be decided separately.

| Layer | What it is | Recommendation |
|---|---|---|
| Engine mechanism | Stakes are data (company, owner account, share); dividends follow stakes; what no private stake holds goes to the country's treasury. Already supports state, mixed and private holdings with no engine change. | Keep as is. Add no class-implies-ownership shortcut anywhere. |
| First-scenario default | Who owns firms at the start of `historical / m1-default`. | **`StateHeld`.** It is the only model under which the current economy is stable, and it makes M1.D government purchases a closed loop (treasury pays a state firm, the firm pays wages and returns its surplus as dividends). |
| Future scenario configuration | `Allocated` tables in ruleset data. | Mixed (`own-B`) is a supported scenario option today. Concentrated private (`own-C`) should ship only together with owner consumption and an investment mechanism, because without them money leaves circulation (TEON-0156 section E). |

Private ownership with investment and dividend circulation is the long-term depth of the game, and `StateHeld` for M1 does not close that door. **No change was made to the default.** Needed from the owner: confirm `StateHeld` as the M1 default (ticket TEON-0031-D).

## 2.2 Employment: stop using one number

The 60-85% band is not a valid target. In the current model employment is a dependent quantity: hiring is capped by what a plant can turn into output, so a worker is never paid for idle hands (measured: idle employment 0.0 in every seed). The following indicators replace it. All are produced by the experiment harness (`Runner.cs`) and are in the committed CSVs.

| Indicator | Definition | Baseline after this branch |
|---|---|---|
| Employment share | employed / workforce (workforce = 60% of population) | 0.356 [0.337-0.376] |
| Active work share | labour actually consumed by this day's production / workforce | 0.356 (equal to employment) |
| Idle employment | max(0, employed - active labour) / workforce | 0.000 |
| Capacity utilisation | units produced / total plant capacity | 0.181 [0.150-0.205] |
| Labour demand | sum of firms' target jobs / workforce | 0.805 [0.699-0.910] |
| Jobs firms could fill from inputs and cash | min(target, inputs, cash) / workforce | 0.356 |
| Structural labour for full needs | worker-days to produce every household need in full / workforce | 0.510 [0.498-0.520] |
| Demand-driven unemployment | structural labour for full needs minus employment | about 0.15 of the workforce |
| Income over basket | household income per head / cost of the need basket per head | 0.560 [0.462-0.662] |

Reading: firms ask for 80% of the workforce, but production is limited by what processors can buy (59% of processors are input-starved at any time, 30% of firms hold a zero target) and by household income, which pays for only 56% of the need basket. Unemployment here is **demand-driven**: supply of needed goods exceeds demand by a factor of ten (supply 2 900 against demand 290 for grain in the probe seed) while households are short of money.

**Proposed M1 acceptance criteria** (replacing TEON-0032-H), all on 100 seeds x 20 years and none of them a target for employment itself:

1. Ledger violations 0, mint drift 0, reproducible hash; save round trip equal (already true).
2. No country is dead (population below 10% of start): 0 of 400 (true).
3. Country collapse (below 50% of start population) is explained, not hidden: report the count with its cause. Today 26 of 400, of which 22 have every raw good present and are not resource-driven. **Open: cause not yet identified.**
4. No country below 15% employment after year 10 (min today 0.17; before the staple guarantee 0.00).
5. Idle employment stays 0 and active work equals employment.
6. Needs satisfaction is reported with absolute consumption beside it (see 2.3), never alone.
7. Treasury never negative; per-country money closed (tests exist).
8. Median needs 0.72 now; **a numeric needs target is for the owner (decision 3 below)**.

## 2.3 Consumption per person: halving it is not an improvement

Experiment `cons-x0.5` (100 seeds x 20 years, same worlds):

| Metric | Baseline | Consumption x0.5 |
|---|---|---|
| Needs satisfaction | 0.723 [0.664-0.774] | **0.845** [0.784-0.895] |
| **Units actually consumed per person, per need good, per day** | **0.0434** | **0.0253 (-42%)** |
| Employment share | 0.356 | **0.209 (-41%)** |
| Capacity utilisation | 0.181 | 0.131 |
| Income over basket | 0.560 | 0.725 |
| Population at end / start | 0.793 | 1.019 |
| Countries below 50% of start population | 26 | 3 |
| Households' share of all money | 0.035 | 0.261 |

Answers to the five questions:

1. **Are needs calibrated?** `ConsumptionPerPerson = 0.06` units per need good per day is a free constant. Nothing in the model ties it to production per worker or to wages; it was chosen, not derived. Structural labour for full needs (0.51 of the workforce) is the only place it is checked against productivity, and 0.51 sits close to the workforce limit by construction.
2. **Does the level have a justification in the model?** Not yet. The model has no physical reason for 0.06; the only argument is that it makes full needs need about half the workforce.
3. **Does a fall in consumption artificially raise satisfaction?** **Yes.** Satisfaction is consumed divided by required. Halving the required amount raises it by 12 points while people consume 42% less in absolute terms and employment falls by 41%.
4. **Does the population react to real quality of life?** No. Births and deaths depend only on the satisfaction ratio (`DemographyRules`), so the population is stabilised by the lower denominator, not by anyone being better off. The population ending at 1.02 of its start instead of 0.79 is therefore an artefact too.
5. **Can the model tell a supply shortage from too-high requirements?** Partly. Supply against demand per good, and now ordered against bought for government purchases, show that for needed goods there is no supply shortage (supply is about ten times demand); the gap is household purchasing power (income covers 56% of the basket). It cannot yet tell "too-high requirements" because requirements are a constant, which is why 2.3 needs an owner decision.

**Recommendation.** Keep `ConsumptionPerPerson` unchanged. Report absolute consumption next to satisfaction in every acceptance check. If the owner wants a different level, derive it from a stated production-per-worker target instead of from the satisfaction number. **No base consumption was changed.**

## 2.4 Staples: guarantee grain and wood per country

Measured over 2 000 seeds, share of country slots with no deposit of the good at all (the old generator only guaranteed grain *or* fish):

| Countries per world | no grain | no wood | grain or wood missing | worlds with at least one such country |
|---|---|---|---|---|
| 2 | 0.25% | 0.57% | 0.8% | 1.6% |
| 3 | 1.4% | 3.5% | 4.9% | 14% |
| **4 (default)** | **4.7%** | **8.2%** | **12.3%** | **41%** |
| 5 | 8.5% | 14.3% | 21.0% | 69% |
| 6 | 12.2% | 19.3% | 28.2% | 86% |

Options compared:

| Option | Keeps geography | No doomed country | Needs new systems | Verdict |
|---|---|---|---|---|
| Guarantee a minimum deposit of grain and wood | Mostly: only 12% of country slots change, terrain and borders are untouched | Yes | None | **Recommended for M1** |
| Procedural limits that reject bad worlds | Yes | Yes | None | Rejected: costs generator retries and makes seeds unpredictable; the guarantee is simpler and deterministic |
| Access through import | Fully | Only with trade | Trade (own milestone) | Right long-term answer, not available now |
| Local substitution of the resource | Yes | Partly | Recipe alternatives | Not in the content model today |

**Implemented rule** (part of `RuleParameters.GuaranteedDeposits`, hashed in the content manifest, enforced by both generator and validator): every country has a deposit of each listed raw good; where it has none, one is added to the country's lowest-numbered province whose terrain can hold it (otherwise its lowest-numbered province) at middling richness. No randomness. A scenario with trade may list fewer goods or none. Countries are not made equal; they only stop being doomed. Measured effect on 100 seeds x 20 years:

| | Before | After |
|---|---|---|
| Countries below 30% of start population (of 400) | 18 | **0** |
| Countries below 50% | 45 | 26 |
| Countries with some raw good missing | 118 | 67 (fish, stone, ore, wool: not staples) |
| Minimum employment of any country | 0.000 | 0.170 |
| Median population at end / start | 0.783 | 0.793 |
| Median needs | 0.719 | 0.723 |

45 of 100 worlds changed, and only in deposits; the state hash of those worlds changes accordingly (documented in the report).

## 2.5 Government purchases: first step of M1.D?

Yes as a **mechanism**, with a measured caveat as a **fix**. Model implemented (full description in `TEON-0157_M1D_REPORT.md`): the treasury sets a monthly budget share and a set of household-need goods; each day it orders what households still lack after their own purchases, pays through the ledger, and the goods are delivered to the country's households in proportion to unmet need and consumed in the normal way. Money cannot be created; a purchase cannot exceed the treasury; nothing is bought that no household needs.

Measured (100 seeds, 20 years, paired against no purchases; "clear" = 95% interval excludes zero and at least 70% of seeds agree):

| Policy | Daily spend | Employment | Needs | Population | Treasury at end | Firms' share of money |
|---|---|---|---|---|---|---|
| none | 0 | 0.356 | 0.723 | 0.793 | 33 600 | 0.527 |
| low (10% of treasury per month, staples) | 101 | +0.3 pp | +0.1 pp (n.s.) | +0.4 pp (clear) | -1 700 | +2.3 pp |
| mid (30%) | 277 | +0.4 pp | +0.1 pp (n.s.) | +0.4 pp (n.s.) | -4 500 | +6.1 pp |
| high (80%) | 595 | **+0.7 pp (clear)** | +0.1 pp (n.s.) | **+0.9 pp (clear)** | -9 700 | **+13.1 pp** |
| mid, all need goods | 276 | +0.7 pp (clear) | 0.0 (n.s.) | +0.7 pp (n.s.) | -4 600 | +6.1 pp |
| **mid in kind instead of cash (spending cut to 70%)** | 327 | **-0.6 pp (clear)** | **-0.4 pp (clear)** | **-0.8 pp (clear)** | +900 | -0.3 pp |

What this supports and does not support:

- Purchases are safe: 0 ledger violations in 600 runs, no change in collapse count (24-28 of 400, same as baseline 26), treasury never negative.
- They are a **weak lever**: at the highest level, +0.7 point of employment and +0.1 point of needs. The reason is stated by the data, not guessed: only 5-20% of what households lack is bought (unfilled share 79-95%), because the treasury's money is limited, and what is bought displaces cash that households would spend anyway.
- **In-kind purchases are worse than the same outlay as cash** (last row, clear in all four metrics). The equal-split household budget in the market model spends cash on every need good, while a staple purchase pushes up prices (bread +48% in the probe seed) and crowds out private purchases. This is a result about the current model, not about governments in general.
- Cause and correlation: the paired design (same seed, same world, only the policy differs) supports a causal reading of these differences for this model. It does not by itself say why money stays in firms (their share rises 13 points at the highest level). The obvious suspect, the firms' wage reserve sized on stale targets (TEON-0034), was tested with the experiment-only variant `reserve-0` (reserve removed, 100 seeds): purchases at the highest level then raise employment by +1.2 pp instead of +0.7 pp and population by +1.3 pp, and firms still hold 53% of the money. So the stale reserve dampens the lever by roughly a third at most; it is not the main cause. `reserve-0` was not adopted; it is a diagnostic.

**Recommendation:** ship purchases as a player lever (they work, are bounded and are explainable), but do **not** present them as a fix for needs, and decide first on the open question in decision 2 below.

## G. Owner decisions that cannot be settled technically

1. **Confirm `StateHeld` as the M1 default and the first scenario's ownership** (2.1). Blocks: closing TEON-0031-D, scenario content. Alternative: `own-B`, which costs stability for visible class mechanics. Recommendation: `StateHeld`.
2. **What should purchased goods be for?** The implemented use is public consumption in kind (households get the goods). Alternatives: strategic reserve (goods held in the treasury, released in a shortage), or upkeep of infrastructure (needs an infrastructure system that does not exist). Public consumption is the only one that works without new systems, but its measured benefit is small and it loses to cash. Recommendation: keep it, add a reserve as a later increment, and build infrastructure upkeep only with the infrastructure system. Blocks: TEON-0043-W acceptance (owner must approve the effect on the core economy).
3. **Is a needs target part of M1 acceptance, and what is it?** Today 72%, population settling at about 79% of start. Decision 2.3 shows the satisfaction number can be moved by changing the requirement rather than the economy. Recommendation: accept the criteria in 2.2, keep consumption at 0.06, and set the needs target only after the owner states a production-per-worker intent. Blocks: TEON-0038-D and TEON-0032-H.
4. **Independent acceptance of TEON-0010, 0011 and 0012.** They were moved to DONE by the TEON-0156 audit although their own notes said "left IN_REVIEW pending independent acceptance", the pull requests have zero reviews, and the registry cannot express "merged, awaiting acceptance" (DONE can only be reopened to OPEN). Alternatives: accept them yourself, assign a human reviewer, or reopen to OPEN. Recommendation: accept after reading the C2-C4 test evidence in the TEON-0156 report; the code is merged and green. Blocks: truthful status of 0010-0012 and anything that requires them.
5. **Merge order for the stacked pull requests** (#18, #19, #20, #21 and this branch's PR, each based on the previous branch). Not decided here and not done here. Recommendation: merge #18 first, then retarget the others to `main` and rerun the checks on each exact head.
