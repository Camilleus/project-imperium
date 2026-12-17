# TEON-0156 design: economic circulation, save snapshots, ownership recommendation and the next milestone

**Status:** proposal for owner review. **Nothing in this document is implemented.** It builds on the measurements in `TEON-0156_ECONOMY_ACCEPTANCE_REPORT.md` and on PR #18, #19 and #20 as audited there. **Date:** 2026-12-17.

## 1. What the measurements say about circulation (read this before designing anything)

The task brief assumed that money is "disappearing into inactive reserves" and that investment or similar mechanisms must bring it back. The measurements do not support that as the cause of the weak economy:

| Observation (100 seeds unless noted) | Source |
|---|---|
| Companies hold about 52% of all money, treasuries about 45%, households about 3% | baseline, years 11-20 |
| Companies keep a wage reserve of `ReserveDays` x wage x **`TargetJobs`**; `TargetJobs` is about 0.83 of the workforce while 0.35 is employed. So the reserve is about 2.4 times what the firm can ever use | PR #19 waterfall |
| Removing the reserve (`reserve-0`) changes nothing measurable: employment 36% vs 35%, needs 71% vs 72% | PR #19 |
| Paying dividends and public spending out in 10 days or 3 days instead of 30 (lab run, 30 seeds, not committed): household share of money 3% -> 17% -> 35%; employment 37.6% / 37.9% vs 35%; needs 72.3% / 71.7% vs 72%; population unchanged | `lab_release10`, `lab_release3` |

So: **money held in reserves is a symptom of stale targets, not a cause of low demand.** Changing how fast money is released moves stocks, not flows. What fixes the *flow* is production and prices, as the following (measured, healthy countries only) shows:

| Need good | wanted by households / full need | bought / full need | price / base | Reading |
|---|---|---|---|---|
| fish (raw, cheap) | 100% | 100% | 0.34 | saturated; leftover budget is not reassigned |
| bread (processed staple) | 58% | 56% | 1.25 | limited by household budget, not by supply (supply is 5.6 days of need) |
| wine (elite) | 45% | 45% | 0.61 | budget-limited |
| furniture | 74% | 74% | 0.31 | budget-limited |

Household budgets are split **equally across need goods** (`balance / number of needs`) and the satisfaction figure is the **unweighted mean** of per-good fulfilment. That rewards filling cheap goods and is why "needs met" can read 72% while the staple (bread) is at 56%. This is a definition and a modelling choice worth knowing about before any acceptance target is fixed on that number.

Consequence for the design below: the next step should not be "make money flow faster". It should (1) make income and demand reach the goods that are actually short (government purchases, a firm that retains and reinvests profit as capacity), (2) stop the stale-target distortion, and (3) fix the world so that no country lacks a staple with no way to import it.

## 2. Target model of money and goods flows

Accounts that exist today: household cohort accounts, company accounts, one treasury per country. What is missing is only **flows**, not accounts. Proposed target (arrows are ledger transfers; goods move with `Move`):

```
                       wages (net of wage tax)
   Company ----------------------------------------> Household cohort
     ^  |  \                                              |  ^
     |  |   \ dividend (by stake)                        |  | public spending (existing)
     |  |    v                                           |  |
     |  |  Owner account (treasury or cohort stake)      |  |
     |  |      |  profit tax (NEW, policy)               |  |
     |  |      v                                         v  |
     |  +---> Treasury <----- wage tax (existing) -------+  |
     |            |                                         |
     |            +-- government purchase of goods (NEW) -->Company
     |            +-- public-sector wages (NEW, state firms)
     +-- consumption purchases (existing) <-----------------+
   Company --purchase of inputs--> Company (existing)
   Company --export/import--> foreign account (LATER, trade)
   Company --investment: capacity purchase from tool/furniture/etc. firms (LATER)
```

Four layers that must stay separate:

1. **Accounting mechanism (Ledger, exists).** A new flow is a new `TransferCategory` and nothing else. No new way to create money. Invariants already enforced: conservation, no negative balances, mint only at seeding. **Rule:** every new flow adds a category, a test that the treasury balance change equals the reported flows (this audit added `EconomyAcceptanceTests.TreasuryBalanceChangeEqualsTheReportedFlowsEveryTick`) and a per-country closed-money test (also added) that is relaxed only by the explicit trade account later.
2. **Economic mechanism (Sim, rules table).** How firms decide to hire, buy, invest, how prices move. Pure functions of ledger state and the ruleset. Deterministic, integer, ruleset-owned parameters.
3. **Player policy (commands).** `SetTaxRate`, `SetPublicSpending` exist. New: `SetGovernmentPurchases` (category budget), `SetProfitTax`. Same validated path, same authorization, same command log.
4. **AI behaviour (Host/AI, outside Sim).** Reads the viewer-scoped view and proposes commands. Never touches state.

The brief asked for the **smallest coherent step** that lets money return to the economy through demand. From the measurements, that is **government purchases of goods**, not investment:

### 2.1 Smallest step: treasury purchases (M1.D1)

- New policy value per country: `GovernmentPurchasePermille` of the treasury per month, spent daily like `SetPublicSpending`.
- The treasury becomes a buyer on the existing market clearing with a fixed list of goods from the ruleset (`PublicProcurement` list: for M1 the goods with demand zero today: stone, ore, iron, tools; and a share of grain/bread as reserve). Bought goods go to the treasury's goods account; they are **consumed** by an explicit sink reason `GoodsReason.PublicUse` (new; the Ledger already forces every destruction to name a reason) so the goods loop closes and stock does not pile up.
- Why this first: (a) the biggest idle capacity in the world is in goods nobody buys (the iron/tools chain holds about 0.58 of workforce in job slots and employs nobody); (b) it needs no new account kind, no new ownership concept, no new AI; (c) it makes tax revenue useful in a way the player can see (taxes buy a road/tools/granary); (d) it is an honest answer to "firms -> wages -> households -> consumption -> market -> firms" missing its public leg.
- Expected, **to be measured not assumed**: employment in the iron/tools chain rises; needs of households barely change (they do not eat iron). That is a gameplay lever for the player, not a fix for the need gap. The need gap needs the next item.

### 2.2 Second step: retained profit as capacity (M1.D2, decision required)

Investment as purchases of capital goods by firms from other firms, paid out of retained profit, increasing `Capacity` and `Jobs`. Needs a rule for which firms invest (owner policy: state firms by treasury decision; private firms by a payout-versus-retain ratio). This interacts with the ownership model and is **not** proposed before the owner decides section 4.

### 2.3 Later: profit tax, bankruptcy, trade

- Profit tax: a `Tax` transfer from firm to treasury before dividends. Mechanically trivial; economically it only matters once owners are private (under `StateHeld` it is a transfer from the treasury to itself with extra steps). Do it with the ownership decision.
- Bankruptcy: a firm with zero target for N months and no owner funding is closed; its stocks go to owners/treasury; its jobs vanish. Needs founding rules or the world slowly empties. Not before there is a founding mechanism.
- International trade: a `Foreign` account kind per world, prices from a world market, transport cost. The only structural fix for countries that lack grain (see report section 4.4). Largest item; separate milestone.

## 3. Save snapshots: architecture proposal (no implementation)

Measured load cost of the current command-log save (`SaveGame`): replay is linear in game age, about 0.4 s per game year on a loaded 24-core machine (0.42 s at 1 y, 2.9 s at 10 y, 5.8 s at 20 y, 11.1 s at 40 y). A typical M1 session is a few game years, so **snapshots are not needed for M1**. They become necessary when a campaign passes about 20-30 years, or when many AI countries multiply the per-tick cost.

Constraints a snapshot design must respect (all already stated in ADR-0009 and ADR-0015):

1. The command log stays the **source of truth**. A snapshot is a cache of state at a tick, never a replacement for the log.
2. A snapshot must be provably equal to replay: load it, advance N ticks, compare hash with full replay from tick 0.
3. No new nondeterminism: no timestamps, no host-specific data in the snapshot.

Proposed design:

- **Container.** Version-1 save text is kept. Add an optional section `snapshot <tick> <stateHash> <payloadChecksum>` followed by a payload; a loader that does not understand snapshots ignores it and replays (forward compatible). A new `FormatVersion 2` only when the payload encoding changes.
- **Payload.** Binary-stable serialization of authoritative state only: ledger accounts and stocks, goods totals, cohort/company/stake/market rows, country rows, controller and grant tables, RNG stream counters. **Generated from the same field list as `AddTo(ref StateHasher)`** (a reflection-free source generator or a single hand-written visitor used for both hashing and serializing, so the two cannot drift). That removes the main risk: a state field that is hashed but not saved, or saved but not hashed.
- **Verification on load.** Recompute the state hash from the loaded payload and compare to the recorded one; then verify the ledger (`Verify()`); then, in debug builds and CI, also replay from the last full log and compare. Failure falls back to full replay when the log is present, otherwise refuses with a named reason.
- **When to write.** Every N game years (suggest 5) and at manual save, keeping the log beyond the snapshot tick so that the replay fallback remains possible. The log after the snapshot is always kept; the log before it may be compacted only when the owner accepts losing full replay.
- **Tests required before enabling:** round trip equality for every seed in the 8-seed sweep at random ticks; chunk equivalence (snapshot at t, advance k, equals uninterrupted run); corruption fuzz as in `SaveGameAuditTests` extended to the payload; cross-OS hash comparison in the existing probe job.
- **Cost estimate.** About 1.5-2 weeks for one engineer; the hash visitor refactor is the bulk.

Recommendation: **do not start before the economic model stops changing.** Every change to economy state in M1.D would otherwise change the payload and its tests.

## 4. Ownership model: comparison and recommendation

This is a recommendation for the owner. It is not a decision. The measurements are from PR #19 (30 seeds per variant, 20 years) re-run here at 100 seeds with paired statistics; see the report, section 3, for the exact figures and confidence intervals. In short, under the **current** economy:

| | A. State ownership (current default `StateHeld`) | B. Mixed (`own-B`: laborers, artisans and elites hold stakes, treasury keeps the rest) | C. Concentrated private (`own-C`: elites hold 70%, artisans 15%) |
|---|---|---|---|
| Stability | best of the three in the long run: dividends go to a treasury that spends them | slightly lower | clearly worse: population ends near a third of the start in the PR #19 run; money accumulates in few accounts |
| Economic dynamics | profit is recycled only through treasury spending policy | profit is recycled by a mix of stakes and treasury | profit is held by a few owners who spend little (they need only 3 goods) so it leaves circulation |
| Investment motivation | none (no owner who wants more profit) | partial | strongest *in principle*, but there is no investment mechanism yet, so this advantage cannot show up in the data |
| Concentration risk | none | low | high; this is a modelling fact, not a bug: richer owners do not consume 20x more |
| Gameplay meaning | the player is the sovereign; tax policy is nearly neutral (+-2 points of employment), because tax moves money between the treasury and firms the treasury owns | owner classes appear; tax and dividend policy start to matter | strong class conflict, strong policy leverage, high collapse risk |
| Mechanisms required | none beyond what exists | allocation rules (exists in PR #19) | plus owner demand (luxury goods), plus investment, plus a stabilizer, else the economy starves |
| Implementation cost | zero | zero to low (already in PR #19) | medium to high (owner consumption model, investment, anti-collapse tuning) |

**Recommendation.**

- **First scenario (M1.D): A, `StateHeld`**, with the mixed allocation `own-B` available as a ruleset option. Reason: it is the only model under which the current economy is stable and the only one whose tax levers are not already dominated by a missing mechanism. It is also the cheapest to explain to a first-time player.
- **Engine mechanism:** keep exactly what exists: stakes are data (`company, owner account, share`), dividends follow stakes, the remainder goes to the treasury. That already supports A, B and C and any later share trading without an engine change. Do **not** add a class-implies-ownership shortcut anywhere.
- **Scenario-configurable models:** B and C as `Allocated` ownership tables in scenario or ruleset data. C should only be offered in a scenario that also ships an investment mechanism and owner consumption; offering it now would present a model that collapses for reasons the player cannot influence.
- **Long-term game:** private ownership with trading and investment is where the genre's depth lies, but it requires the second step of section 2 first. Choosing A for M1 does not close that door; the ownership data model is already neutral.

Open owner decisions are collected in the report, section G.

## 5. Next milestone proposal: M1.D "A playable fiscal loop"

Triage of the candidate list, by whether it blocks a correct economy, blocks the first playable loop, matters but does not block, or is future work:

| Item | Class | Why |
|---|---|---|
| Fix stale `TargetJobs` and the wage reserve based on it | **Critical for correct economy** (honesty of the "open jobs" and "company cash" figures; behaviour-neutral measured) | PR #19 finding 4 |
| Guarantee staples per country, or a world-level rule | **Critical for correct economy** | 1.0% of countries die and 3.5% lose 70% of population only because grain/wood deposits are missing; no trade exists |
| Government purchases (section 2.1) | Critical for the first playable loop | gives tax a visible purpose and activates idle chains |
| Budget UI for taxes and spending with last-tick flows and a 12-month history | Critical for the first playable loop | the economy tab shows only the last tick |
| Price and flow history (ring buffer in the view, not in state) | Important, not blocking | derived data, not part of the hash |
| Economic events and notifications ("treasury empty", "staple missing", "unemployment rising") | Important, not blocking | derived from the view; replayable |
| Economic AI beyond tax | Important, not blocking | needs purchases and spending in the observation first |
| Bankruptcy | Future | needs founding rules |
| Investment | Future (after owner decision) | section 2.2 |
| International trade | Future (own milestone) | section 2.3 |
| Save snapshots | Future (not before M1 economy stops changing) | section 3 |

### Proposed scope (small, valuable, one milestone)

**M1.D: government purchases, honest firm targets, a budget screen, and a staple guarantee.**

1. **Honest firm targets.** `TargetJobs` follows realised sales and input limits; the wage reserve is sized from the realised headcount. Acceptance: reported "open jobs" within 15% of the headcount firms actually try to fill; company share of money below 30%; employment, needs and population within the paired 95% interval of the pre-change baseline (this is a presentation fix, not a tuning change).
2. **Staples per country.** World generation guarantees at least one grain deposit and one wood deposit for every country (or the scenario states the exception). Acceptance: zero dead countries and no country below 50% employment-of-structural-demand in 100 seeds x 20 years.
3. **Government purchases.** Section 2.1: `SetGovernmentPurchases`, `PublicProcurement` list, `GoodsReason.PublicUse`, `Purchase` category reused for the money leg. Acceptance: treasury delta equals reported flows every tick; closed-country money holds; deterministic in the cross-OS probe; hash and ruleset identity change are documented; at 0 it reproduces today's behaviour exactly.
4. **Budget screen.** Tax, spending, purchases, last-tick and trailing-12-month flows in the economy tab; a warning when the treasury has been above X months of spending without payout (the hoarding trap measured in the report).
5. **Notifications from the view.** Three events only: treasury empty, staple good short in a country, employment fell more than N points in a year. Derived from the view, not stored in state.
6. **Acceptance for the milestone as a whole:** the criteria in report section 5.5 (replacing "employment 40-98%"), CI green on the exact head SHA, determinism and save round trip unchanged.

**Estimated size:** about 12-14 tasks: 3 for targets/reserve (change, tests, experiment re-run), 2 for staple guarantee, 4 for purchases (command, procurement, ledger reason, tests), 3 for UI, 1 for notifications, 1 for acceptance sweep and report. Roughly 2-3 weeks for one engineer including review.

**Explicitly not in M1.D:** investment, profit tax, bankruptcy, trade, snapshots, new AI.
