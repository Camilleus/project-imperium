# TEON-0157-LW: M1.D government demand and playable economy

**Date:** 2026-12-17. **Branch:** `feat/m1d-government-demand` (worktree `project-imperium-m1d`), based on PR #21 head `887beb1`. **Decisions for the owner:** `TEON-0157_OWNER_DECISIONS.md`. **Evidence:** `docs/reports/economy-experiments-teon0157/`.

## Verdict

**`M1.D TECHNICALLY READY - OWNER DECISION REQUIRED`**

Government purchases work, are bounded, deterministic, ledger-correct, saved and replayed, visible in the Economy tab and driven by a real Godot 4.7.2 UI smoke. The staple guarantee removes the countries that were doomed by missing grain or wood. But the measured economic benefit of purchases is small, and in kind instead of cash it is negative, so the milestone is not `GAMEPLAY READY`: whether the lever is worth shipping as designed, and what purchased goods are ultimately for, is the owner's call (decision 2). Not claimed: visual layout (no GPU here), a fix for needs or employment. Cross-OS identity is shown only by the CI probe-compare on the pushed head (green).

## A. Integration (PR #21)

| Check | Result |
|---|---|
| Head / base | `887beb1c0e72a9430672b6838e9b86adff77b526` / `feat/m1c-c5-demographics` (PR #18's branch); mergeable |
| CI on that exact head (run 50022404027) | all pass: build-test on ubuntu, windows and macOS, client-smoke (Godot 4.7.2), probe-compare, ticket-registry, GitGuardian |
| Contains #18, #19, #20 | yes: `9b2a39d`, `6d778ef`, `639fc25` are all ancestors of the head (`git merge-base --is-ancestor`) |
| PR #13 inside #20 | yes: `2274eeb` is an ancestor of `639fc25`; nothing missing |
| Accidental changes | none: against #18 the delta is `docs/reports` CSVs (141), `tools/Imperium.Experiments` (8), docs (9), `src/Imperium.Sim` (5), tests (5), CI manifest, solution file |
| Merges into `main` | clean (`git merge-tree`), but `main` is 23 commits behind and #21 is stacked on #18, so #18 must land first |
| Independent integrated audit | re-run on the integrated tree, not copied from the #18 audit: Sim, Host, Core, Architecture and Client suites all green on `887beb1` plus this branch's changes (below); ledger, determinism, StateHash, controller authorization, view scoping, save/load, demography, ownership, public finance and AI behaviour are exercised by those suites and by the 100-seed runs (0 ledger violations and 0 mint drift in all 1 148 experiment runs of this work) |
| Documentation against code | the TEON-0156 figures reproduce: baseline medians (employment 0.351, needs 0.719, population 0.783 before; see B) |

**Defects found and not hidden:**

1. TEON-0010, 0011 and 0012 were set to DONE by the TEON-0156 audit although the tickets' own notes say they must stay IN_REVIEW pending an actor other than the author, and the PRs have zero reviews. The ticket tool allows only DONE to OPEN, so the status was **not changed**; a note on each ticket and owner decision 4 record it.
2. Some seeds generate a non-contiguous country and `Simulation.Create` throws (4 countries: seeds 1543, 1606, 3269, 5271, ...; 17 of 20 000). Pre-existing, independent of this work. Ticket **TEON-0045-H**. Not fixed here because it changes generated worlds and was not part of the milestone.
3. The AI test `AdaptivePolicyDoesNotChaseTreasuryIntoTheCapOverSeveralYears` asserted a result for one world (seed 42, country 3); the staple guarantee legitimately changed that world and the inequality flipped. Over 12 seeds the direction holds (max tax lowers needs in 10 of 12; mean needs -18 points of a thousand, mean employment -6%). The test now compares eight worlds. Nothing was deleted or loosened; it is a larger sample.
4. The state hash changed for every world (new hashed country policy and market fields): seed 42 / 30 ticks `c4fb330c053b7bf8` -> `dc404a90b99f4e39`; the Godot-hosted and headless hashes match. Save format is now version 2, so version 1 saves are refused with a version message (tested). Worlds with a patched country also change the world hash and the manifest hash (the guarantee list is in the ruleset).

## B. Economy

Method: `tools/Imperium.Experiments`, 100 seeds x 20 years x 4 countries, all four countries analysed separately, second half of the run, medians with p10-p90. "Before" is `887beb1`; "after" is this branch with no purchases.

| Metric | Before | After (no purchases) |
|---|---|---|
| Population end / start | 0.783 [0.629-0.882] | 0.793 [0.692-0.883] |
| Needs satisfaction | 0.719 [0.636-0.774] | 0.723 [0.664-0.774] |
| Employment (of workforce) | 0.351 [0.313-0.371] | 0.356 [0.337-0.376] |
| Active work / idle employment | not measured | 0.356 / 0.000 |
| Capacity utilisation | not measured | 0.181 [0.150-0.205] |
| Households / firms / treasury share of money | 0.064 / 0.522 / 0.414 | 0.035 / 0.527 / 0.431 |
| Treasury at end | 31 700 | 33 600 |
| Countries below 30% / 50% / 10% of start population (of 400) | 18 / 45 / 0 | **0 / 26** / 0 |
| Minimum country employment | 0.000 | 0.170 |
| Ledger violations | 0 | 0 |

Per country (after, no purchases; median over 100 seeds): country 1 population 0.772 and 7 below 50%; country 2 0.796 and 5; country 3 0.814 and 9; country 4 0.858 and 5. Needs 0.689, 0.711, 0.724, 0.745. Employment 0.343, 0.366, 0.366, 0.366. Country 1 is weakest by a small margin; the cause was not investigated.

**Collapse.** 26 of 400 countries still end below half their starting population. 22 of those have every raw good, so the cause is not resources and is **not identified**. A guess would be starting-population or demographic drift; it was not tested.

**Why the numbers stay low.** Households earn 56% of what their need basket costs (income over basket 0.56). Supply of needed goods exceeds demand about ten times. Employment equals the number of jobs firms can fill from inputs and cash (0.356 each), while firms would hire 80%. This is a purchasing-power constraint, not a supply constraint. 40-year runs (12 seeds) show the same pattern with slow decline: population 0.705 at year 40, needs 0.751, employment 0.377.

## C. Government purchases

### Architecture and rules

- **Command:** `SetGovernmentPurchases(issuer, country, budgetPermille 0..1000, goodsMask)`, validated in `Simulation.Validate` and applied in the Input phase; same authorization (`Sovereign` grant) as tax and spending; rejected (`OutOfRange`) for a budget outside 0..1000 or any good no household segment needs. State: two integers per country, hashed.
- **Daily plan** (`PlanPurchases`, in market clearing): daily budget = treasury balance x budget share / 30,000. For each selected good, order = what households still lack (need per person x population minus stock, summed over cohorts that need it) minus what they will buy themselves with their own budgets, minus what the treasury already holds. If the orders cost more than the day's budget, it is split across goods in proportion to order value (`Apportion`), so no good has priority by id.
- **Clearing:** the treasury is one more buyer in the existing pro-rata market clearing with households and firms, no priority. The payment is `Transfer(treasury -> seller, TransferCategory.GovernmentPurchase)`; a final guard clamps the amount to the treasury balance. Nothing creates money.
- **Delivery:** goods are moved from the treasury to the country's cohorts in proportion to what each still lacks, never more; they are consumed through the normal household path. The treasury holds no goods at the end of a tick (tested), so there is no hidden warehouse.
- **Who receives and what happens to the goods:** the country's households, which consume them. This answers the brief's question; strategic reserves and infrastructure upkeep are not built.
- **Determinism:** integers only, no RNG, iteration in id order, the existing `Apportion`. Per-good ordered, funded and bought quantities are hashed state and exposed in the view.
- **Authorization and visibility:** the viewer's `EconomyView` holds only the countries it controls (tested: another controller sees no purchase data); the policy values appear in `CountryView` next to tax and spending, as those do.
- **History and explanations:** per tick, per good: ordered, funded (allowed by budget), bought, price, spent. The Economy tab states the outcome as one of: filled; partly filled limited by the budget, the supply, or both; rejected with the same causes; nothing to buy because households cover their own need.

### Flows and limits

Treasury money -> sellers (firms) -> wages, taxes, dividends as before; goods seller -> treasury -> households -> consumption. Limits: the daily budget is a share of the balance, so it shrinks as the treasury does; orders are bounded by unmet need, so a good no one lacks is never bought; no purchases of non-need goods, no stockpiling, no multi-year contracts, no AI.

### Impact on market and economy (paired, 100 seeds x 20 years)

See the table in `TEON-0157_OWNER_DECISIONS.md` section 2.5 and `after/paired_vs_baseline.md`. Summary:

- Purchases fill only 5% (low) to 21% (high) of what households lack; the budget, not the supply, is the limit.
- At the highest level (80% of the treasury per month, 595 a day): employment +0.7 pp (clear), population +0.9 pp (clear), needs +0.1 pp (not distinguishable), treasury -9 700, firms hold +13 points more of all money.
- The same outlay as 30% purchases with public spending cut to 70% is **worse than cash**: employment -0.6 pp, needs -0.4 pp, population -0.8 pp (all clear). Staples push up prices (bread +48% in the probe seed) and crowd out private buying.
- No effect on collapse count (24-28 of 400 against 26), none on price-floor share. 40-year runs (12 seeds) agree: employment +0.4 to +0.7 pp, needs +0.1 pp, firms' money share +6 and +12 points.
- Cause and correlation: each comparison is paired (same seed, same world, only the policy differs), which supports "the policy caused the difference" for this model. It does not show why firms' money share climbs; removing the wage reserve (diagnostic only) raised the lever from +0.7 to +1.2 pp of employment and left firms with 53% of money, so reserves are a minor cause. What is left is not isolated.

### Tests

New: `GovernmentPurchaseTests` (12: default buys nothing; treasury delta equals reported flows each tick; daily cap; empty treasury; only selected goods and an empty treasury stock; country isolation; replay hash; command validation; policy and hash; in-kind feeding), `GovernmentPurchaseHostTests` (14: authorization, viewer scoping, Advance(n) versus ticks, save/load, replay, malformed lines, old format, heavy purchasing), `StapleGuaranteeTests` (11), `PurchaseFormatTests` (11). The expected-test manifest is updated. Full suite on this branch: Core 278, Architecture 358, Client 47, Sim 625, Host 115, all pass. Determinism across Linux, Windows and macOS was not run locally; the CI probe-compare on the pushed head passed (section F).

## D. World generator

- **Problem (measured over 2 000 seeds):** with 4 countries, 12.3% of country slots have no grain or no wood and 41% of worlds contain at least one such country; the old rule only required grain or fish.
- **Rule:** a ruleset field `GuaranteedDeposits` (default grain, wood) in `RuleParameters`, hashed in the content manifest. The generator adds a missing deposit to the country's lowest-numbered province whose terrain can hold it (else its lowest-numbered province) at richness 3; the validator rejects any world that breaks the list. Deterministic, no RNG, terrain and borders untouched. Scenarios with trade may list fewer goods.
- **Tests:** 400 seeds x {2, 3, 4, 6, 8} countries; geography and settlements unchanged; at most two deposits added per province; diversity (at most 20% of country slots changed); custom and empty lists; invalid list rejected; manifest hash differs; every country starts with grain and wood producers.
- **Result:** countries below 30% of starting population 18 -> 0; minimum employment 0.00 -> 0.17; median population, needs and employment up by about a point; 45 of 100 worlds changed (only in deposits).
- **Not claimed:** that no country can fail. 26 of 400 still end below half their start, mostly without a resource cause.

## E. Gameplay

**The player can** set how much of the treasury goes to buying goods each month and tick which household goods to buy (only goods someone needs are offered); see the treasury balance, income and outgoings (now including purchases) for the last day with how many days the balance lasts; see for each chosen good what was ordered, what the budget allowed, what was bought and at what price, and why the order was filled, partly filled or rejected; see spending per day by month; and trade it off against the cash payout slider. **New decisions:** cash against goods, which goods, how large a share. **Observable:** employment, needs, population, firms' money, treasury, prices. **Still missing:** a reason for a player to prefer goods over cash (today the data says cash is at least as good); the hoarding warning and three notifications (TEON-0039); strategic reserves; trade and investment; a root-cause fix for firms hoarding money (TEON-0034).

**UI verification.** `Main --smoke-ui` starts a game in Godot 4.7.2 (.NET), steps 30 days, moves the purchase slider to 50%, ticks grain and bread through the panel's own controls, applies, steps 90 days and checks policy, report text and spending. Run here: `IMPERIUM_UI_SMOKE OK tick=120 boxes=True policy=True report=True spent=91250 bought=62287`. The existing smoke also passes and its hash equals the headless host's. **Not verified:** how the panel looks. Screenshots need a GL context; under `xvfb` here the renderer stalled, so no picture is attached and the layout (a scrolled column in a 340-pixel panel) is unchecked.

## F. Repository

| Item | State |
|---|---|
| `origin/main` | `371cfe246f8515ea7c2f5eaee59e24f695f23289` (unchanged; nothing merged by this work) |
| PR #21 | open, head `887beb1c0e72a9430672b6838e9b86adff77b526`, untouched |
| PR #18 / #19 / #20 / #13 | open, heads `9b2a39d`, `6d778ef`, `639fc25`, `2274eeb`; untouched |
| This branch | `feat/m1d-government-demand` in worktree `/home/camilleus/projekty/project-imperium-m1d`; first commit `4b5e675bd131769edd7b94ea33d0899956e28fe0` (implementation, tests, harness); documentation and registry in the commit after it |
| Tickets | created TEON-0043-W (purchases), TEON-0044-H (validation), TEON-0045-H (contiguity defect); notes on 0010, 0011, 0012, 0031-D, 0032-H, 0035-W, 0037-W, 0038-D, 0039-W, 0041-W. 0043 and 0044 cannot be claimed until TEON-0018-W (PR #18) is DONE, so they stay OPEN with their evidence here |
| Your dirty worktree `project-imperium` | not touched; `git status` there is the same as at the start (`docs/README.md` modified, ADR 0016-0018, `docs/architecture/`, one implementation doc and `docs/reports/` untracked) |
| Other worktrees | untouched; a temporary detached worktree for the hash comparison was created and removed |
| Force push, merge, CI bypass | none |
| PR | #22 (draft, base `audit/teon-0156-acceptance`, i.e. stacked on #21): https://github.com/Camilleus/project-imperium/pull/22 |
| CI on head `1b13df5b031dd6271d73a1c130e11728064470bd` | pass on both runs (push and pull_request): build-test ubuntu, windows, macOS; probe-compare (cross-platform hash comparison); client-smoke (Godot 4.7.2); ticket-registry; GitGuardian. A later commit only touches ticket records and this report |

## G. Owner decisions

Full text with alternatives is in `TEON-0157_OWNER_DECISIONS.md`, section G. In short:

1. Confirm `StateHeld` as the M1 default (recommended). Blocks TEON-0031-D.
2. What purchased goods are for: keep public consumption in kind, add reserves later, infrastructure only with its system (recommended). Blocks TEON-0043 acceptance, because the benefit is small and the in-kind form loses to cash.
3. Whether a needs target is part of M1 acceptance and what it is; recommended: accept the criteria in 2.2, keep consumption at 0.06, set a number only after stating a production-per-worker intent. Blocks TEON-0038-D, TEON-0032-H.
4. Independent acceptance of TEON-0010-0012 (recommended: accept after reading the evidence). Blocks the truthfulness of the registry.
5. Merge order for the stacked PRs (recommended: #18 first). Blocks everything downstream.
