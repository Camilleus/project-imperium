# M1.C5 Demographics: implementation plan

**Date:** 2026-12-16 · **Status:** plan only; implementation **not started** (see §10).
**Sources of truth:** `docs/implementation/M1_C_IMPLEMENTATION_PLAN.md` §4.5–4.6, §5 (E8), §7 (C5 row), §9; `M1_C4_REPORT.md`; code on `origin/feat/m1c-c4-market-prices` (`f912072`). TEON ticket: TEON-0015-W.

## 1. What C5 was specified to deliver

Verbatim scope from the approved M1.C plan: **"Demography (monthly), dividends"**, size S, depends on C4, exit **E8** (population within [0.3×, 5×] of initial over 20 years in ≥ 90% of seeds). Tick text: "birth/death rates from food satisfaction; population changes by `Apportion`-exact integers; affects workforce next month." and "company cash above a reserve → owner cohort/treasury via `Transfer(Dividend)`".

The broader wish list in the assignment (social groups, settlement-level demography, migration, employment relationships) is **not** in the approved C5 scope. Existing employment allocation is C3; consumption needs are C4; dynamic social groups are explicitly deferred. They stay out.

## 2. Existing model (VERIFIED in C4 code)

- `CohortRow { Id, SettlementId, CountryId, KindIndex, long Population, Employed, Jobs, AccountRef }`; kinds from ruleset `CohortKindDefinition` (laborer 700‰ / artisan 200‰ / elite 100‰).
- Population is seeded per settlement by `Apportion` in `EconomySeeder`; **never changes afterwards** (E8 is therefore trivially true today).
- Household consumption in `RunMarketsAndConsumption` removes goods via `Ledger.Consume(..., GoodsReason.Household)`; there is **no stored need-satisfaction state** and no monthly phase.
- Ledger has `Transfer` (with `TransferCategory`), `Mint`, `Burn`, `Produce`, `Consume`, `Move`. A `Dividend` category exists in the plan, but check the `TransferCategory` enum before use (UNKNOWN until read in the worktree).
- `SystemIds` has no demography id. `EconomyState` hash covers ruleset and rows (ledger + cohort state).

## 3. Missing functionality

1. Per-cohort need satisfaction (smoothed `Fixed`, 0..1) written by consumption.
2. Monthly demography phase after Consumption: births and deaths per cohort.
3. Dividends: company cash above reserve → owner.
4. Population caps/guards so E8 holds; snapshot already exposes `Population`.

## 4. Proposed scope (three tickets, not microtasks)

| Ticket (to be created after #16 merges) | Content | Size |
|---|---|---|
| **W: Need satisfaction + monthly demography** | `NeedSatisfaction` per cohort; monthly births/deaths; workforce effect next month | M |
| **W: Dividends** | reserve rule, `Transfer(Dividend)` company→owner cohort | S |
| **H: C5 acceptance** | E8 on 100 seeds × 20 y, mutants, determinism, 3-OS hash | M |

Owner of dividends: the plan says "owner cohort/treasury". Treasury does not exist before M1.D, so **owner = the Elite cohort of the company's country (decision to confirm with owner)**; this is the single open product decision.

## 5. Data model changes

- `CohortRow` += `Fixed NeedSatisfaction` (hashed, snapshot field later in C7).
- No new tables. No save-format change before M1.G (saves do not exist yet; hash changes are expected and must regenerate probe/economy baselines in the same PR).

## 6. Ruleset parameters (all in `EconomicRules`, hashed, validated)

`BirthRatePermillePerYear`, `DeathRatePermillePerYear`, `StarvationDeathExtraPermille`, `SatisfactionSmoothingPermille`, `SatisfactionBirthThreshold`, `DividendReservePerWorker`, `DividendPayoutPermille`, `DaysPerMonth` reuse the clock. Defaults chosen so a satisfied population grows ≈ 0.5–1%/yr and a starving one declines. Values are tuned in C6; C5 only must keep E8 and stability.

## 7. Tick integration

`Input → Production → Labour → Market → Consumption → [monthly: Demography → Dividends] → PostTick`. Monthly gate uses the existing `Frequency`/`GameDate`. Cohorts iterate by ascending id.

## 8. Determinism, RNG, ledger

- Births/deaths are **expected values with `Apportion` remainder distribution**, no RNG needed. If a draw is wanted for remainders, register `SystemIds.Demography = 4` and `Rng.Derive(seed, 4, tick, cohortId)`; default plan: no RNG (simplest, deterministic by construction).
- All arithmetic `long`/`Fixed`/permille, overflow `checked`.
- Demography moves **people, not money**: no ledger posting. Dividends are `Transfer` only; no Mint/Burn. Money conservation (E1) must hold unchanged.
- Newborns/dead do not carry cash; cash of a cohort stays in its account (per-capita cash dilutes/concentrates by design, noted as a tuning item for C6).

## 9. Tests and acceptance

Unit: need satisfaction smoothing and bounds; birth/death exactness (Σ delta by `Apportion`); no negative population; dividend never overdraws company and respects reserve. Property: E1–E4, E8 (≥ 100 seeds × 20 y; always-on small version), E9, E11 (same seed ⇒ same hash; chunked vs single `Advance`; log replay; 3-OS compare), shock test E13 (halved grain ⇒ lower growth). Mutants (E14): skip dividend posting, wrong remainder tie-break, unclamped satisfaction. Architecture tests unchanged and green.
Acceptance: all above green, no gate weakened, `M1_C5_REPORT.md` with sweep numbers.

## 10. Dependencies, authorization check and explicit exclusions

| Authorization condition (assignment §18) | Result |
|---|---|
| Repo state inspected | met |
| Isolated worktree possible | met |
| Architecture understood | met (code read for C4) |
| No other agent's work overwritten | met |
| C5 spec sufficiently clear | **partly**: owner of dividends is an open decision |
| **Dependencies satisfied** | **NOT met**: C4 (#12, base of the C2→C3→C4 stack) is unmerged; C5 cannot target `main` without carrying C2–C4, and merging them requires explicit human authorization |

Therefore **C5 implementation was not started**. When C2–C4 are merged, C5 starts from `main` in a new worktree.

Exclusions: dynamic social groups, migration between settlements/countries, genetics/ethnicity/religion/species, age structure, treasury dividends, price/wage retuning (C6), snapshot v3 (C7), client views.
