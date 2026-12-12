# M1.C Implementation Plan — historical MVP economy

Date: 2026-12-12. Basis: accepted `M1_IMPLEMENTATION_PLAN.md` §1/M1.C, `ECONOMY_MODEL.md` (ledger §2.2, goods §2.3, recipes §2.4), ADR-0007 (common ledger), ADR-0014 (numerics), code at `15348b7`. Scope: **only** the historical MVP economy; no multi-ruleset mechanics are implemented, only kept possible (§9).

## 0. Gate: what is resolved before starting

| Question | Resolution |
|---|---|
| Who *owns* economic assets vs who *commands* them | Separate. Ownership is a ledger fact (`OwnerRef`); command authority is a controller grant (integration review §3). M1.C needs no controller semantics: nothing economic is commandable yet. |
| Does the contract change before M1.C? | Yes, once: **C0** (controller identity, viewer-scoped snapshot signature, manifest/goods in hash). It is first because it touches the hash and snapshot that every later task extends. Requires owner decisions P1–P2. |
| Existing money creation (`Treasury += TaxBase × rate`) | Recorded as an explicit `Mint(TaxPlaceholder)` ledger entry until M1.D replaces it with household/company → treasury transfers (P5). |
| "Households" | Per-settlement class cohorts (Laborers, Artisans, Elite): count + cash + need satisfaction, as in the accepted M1 plan (P6). |

Do not start C1 before C0 is merged and P1–P2 are answered.

## 1. Vocabulary (the distinction the brief asks for)

| Term | Definition in this model | Lives in |
|---|---|---|
| **Stock** | A quantity at a point in time: account balance, inventory of a good, population count, price. Changes only through posted transactions or demography. | Tables |
| **Flow** | A quantity over a period (per tick/month): wages paid, units produced, units sold. **Never stored as authority**: derived by summing ledger entries; cached per tick only for the snapshot. | Ledger aggregates |
| **Transaction** | An immutable entry: `Transfer(from, to, amount, category, tick)` for money; `GoodsMove(from, to, good, qty, category, tick)` for goods; plus the three non-conserving entries below. The **only** way a balance or inventory changes. | Ledgers |
| **Ownership** | `OwnerRef(kind: Cohort\|Treasury, id)` on a company; receives dividends. Does not grant command rights. | Company row |
| **Price** | Per `(market, good)` value in `Money per Quantity unit` (extra precision), a *state variable* updated once per tick by the clearing rule; it never moves money by itself. | Market table |
| **Money creation/destruction** | Only `Mint(category, amount)` / `Burn(category, amount)` entries. In M1.C the allowed uses are: initial endowment at tick 0 and `TaxPlaceholder` (until M1.D). Nothing else may change total money. | Ledger |
| **Goods production/consumption** | Only `Produce(company, good, qty, recipe)` and `Consume(holder, good, qty, reason)` entries (input use, household consumption, decay). Everything else is a `GoodsMove`. | Ledger |

## 2. Data model (Imperium.Sim, ids via `Table<T,Row>`, all amounts `Money`/`Quantity`/`Fixed`)

- **Accounts**: `Account(kind, ownerId)` for each Cohort, Company, Treasury, plus the two system accounts `Mint` and `Burn`. Balance ≥ 0 for all but system accounts.
- **Cohort** `(settlement, kindKey)`: count, cash, `needSatisfaction` (Fixed per tier), employed. Kinds/tiers come from the ruleset data (`laborer`, `artisan`, `elite`), not an enum.
- **Company** `(settlement, recipe, owner)`: cash, input stock, output stock, capacity, job slots, wage offer, employed.
- **Market** (one per country): per good `price`, last `supply`, `demand`, `volume`, trend. Settlements trade in their country's market (M1). Cross-market trade is stretch only; distances use hop count over `Neighbours`.
- **Ruleset data** (one concrete record, `HistoricalRuleset`, built in code): extended `GoodDef` (base price, need tier, decay), `Recipe` (inputs, output, labour per batch, deposit requirement), cohort kinds and need baskets, price/wage parameters. Hashed into the manifest (C0).
- **State hash** adds every new table in id order.
- **No strings in Sim state**; display names come from the ruleset keys.

## 3. How M1.B data feeds the economy (deterministic seeding, `EconomySeeder`)

Runs once at `Simulation.Create` after `WorldValidator`, with `Rng.Derive(seed, SystemIds.EconomySeed, 0, partition)` and ids in ascending order.

1. **Cohorts** from `Settlement.Population`: split into Laborers/Artisans/Elite by `Apportion` with fixed weights per `Kind` (city/town/village); ties by index.
2. **Raw-goods companies** from `Province.Deposits`: one per deposit; capacity from `Richness` (1–5); located in the province's settlement, or in the nearest settlement of the same country by province-graph distance when the province has none (provinces have at most one settlement, 14 settlements for 24 provinces). Fish only in coastal provinces (existing deposit data).
3. **Processing companies** (Bread, Cloth, Iron, Tools, Furniture, Wine, ≈40 total): placed in towns/cities by `Kind`, count per country by weights; recipe from the ruleset.
4. **Markets**: one per country; initial prices = `BasePrice`.
5. **Initial endowment**: cash and stocks seeded near an analytically computed equilibrium (so the first year is not a transient). The total is posted as `Mint(InitialEndowment)` entries at tick 0; from then on total money is constant except `TaxPlaceholder`.
6. Seeding is tested for validity (every country can feed its settlements from own deposits, which the validator already guarantees) and for determinism.

## 4. Tick processing order (deterministic)

`Input → Production → Labour → Market → Consumption → [monthly: Demography] → [monthly: Finance (M1.D)] → PostTick (hash)`.

Rules: all loops iterate tables in ascending id; market clearing iterates goods by id then markets by id; every proportional split uses `Apportion` (largest remainder, ties by lowest index); every random draw uses `Rng.Derive(seed, systemId, tick, partition = entity id)`; each new system id is registered in `SystemIds` with the collision test; no `float`, no wall-clock, no unordered collections (banned-API analyzers already enforce).

1. **Production**: per company in id order: batches = min(capacity, labour-limited, input-limited); post `Consume(inputs)` then `Produce(output)` into company stock.
2. **Labour**: per settlement, job slots (from capacity) vs unemployed Laborers/Artisans; hiring order by company id, quantity by `Apportion`; wage adjusts by a bounded rule on vacancy vs unemployment; wages are `Transfer(company → cohort, Wage)`, limited by company cash (unpaid wages reduce next tick's slots, never create money).
3. **Market**: each company offers its output stock (reserve kept for own inputs); buyers are cohorts (budget = cash share per need tier) and companies (inputs). Clearing per `(market, good)`: matched quantity = min(total supply, total demand at current price); buyers and sellers are served pro-rata by `Apportion`; payment = `price × qty` (floor to `Money`, identical amount debited and credited); then **price update** `p' = clamp(p × (1 + k·(D−S)/max(D,S,ε)), p(1−s), p(1+s))`, additionally clamped to `[BasePrice/4, BasePrice×4]`, `k`, `s` from the ruleset. No negotiation, no trade-offs hidden in floating point.
4. **Consumption**: cohorts consume by tier from their stock (food first); unmet need updates `needSatisfaction` (smoothed `Fixed`).
5. **Demography (monthly)**: birth/death rates from food satisfaction; population changes by `Apportion`-exact integers; affects workforce next month.
6. **Dividends (monthly)**: company cash above a reserve → owner cohort/treasury via `Transfer(Dividend)`.

## 5. Testable invariants

Property tests over ≥100 seeds × 20 simulated years, plus smaller always-on versions in the default test run:

| ID | Invariant |
|---|---|
| E1 | **Money conservation**: `Σ balances(t) − Σ balances(t−1) == Σ Mint − Σ Burn` posted in tick `t`, for every tick. |
| E2 | Every `Transfer` debits and credits the same amount; no account except `Mint`/`Burn` is negative. |
| E3 | **Goods conservation**, per good: `Δ Σ stock == Produce − Consume − Decay` (closed single-world economy; `GoodsMove` nets to zero). |
| E4 | No negative inventory, cash, population or employment. |
| E5 | Market clearing: per `(market, good, tick)` units sold == units bought; money paid == `Σ price × qty` over matched trades. |
| E6 | Prices stay in `[BasePrice/4, BasePrice×4]`; per-tick change ≤ `s`; no zero or overflowing price. |
| E7 | Employment: employed ≤ job slots; employed ≤ workforce; unemployment visible and 40–98% employment band in the standard scenario. |
| E8 | Population within `[0.3×, 5×]` of initial over 20 years in ≥ 90% of seeds (collapse definition from the M1 plan). |
| E9 | Flow = state difference: aggregates derived from the ledger equal differences of stocks (catches side-channel mutation). |
| E10 | No path mutates economic state outside a system running in its phase (architecture test on public surface of `Simulation`, existing pattern). |
| E11 | Determinism: same seed ⇒ same hash; chunked vs single `Advance`; log replay; 3-OS CI comparison of an economy run; JIT/GC probe matrix extended with the economy run. |
| E12 | Snapshot consistency: snapshot totals (population, cash, stock) equal sums over sim tables at that tick. |
| E13 | Shock test: halving grain output raises grain price and lowers population growth, with all of E1–E6 still holding. |
| E14 | Mutation harness gains mutants: skip a ledger posting, double-pay a wage, unclamped price, wrong tie-break; each must be killed. |

## 6. Economic snapshot for the client (contract v3, additive)

New views in `Imperium.Api`; no change to existing fields beyond C0.

- `SettlementView` gains cohort counts, employed/jobs, cash totals.
- `MarketView` per country: per good `{price, supply, demand, volume, trend}`.
- `CompanyView {id, settlement, outputGood, employees, jobs, cash, stock}`.
- `CountryView` gains money-supply and monthly budget lines (from ledger categories, available once M1.D posts them).
- `EconomySummary {totalMoney, ledgerOk}` for a debug overlay.
- Static content (recipes/needs) is shared by reference like the world statics; dynamic views are rebuilt after each `Advance`.

The Godot economy window (goods table, budget) is M1.E scope and consumes only these views.

## 7. Task breakdown and critical path

| Task | Content | Size | Depends on | Exit |
|---|---|---|---|---|
| **C0** | Controller identity, `Snapshot(viewer)`, manifest hash incl. goods/limits, `Reject` codes, tests | S (0.5–1 d) | owner P1–P2 | tests per integration review §3.3; CI green |
| **C1** | Accounts, `Ledger` (Transfer/Mint/Burn/Produce/Consume/GoodsMove), invariant checker, hash of ledger state | M | C0 | E1–E4, E9 on a synthetic scenario; mutants for the ledger |
| **C2** | `HistoricalRuleset` tables, `EconomySeeder`, tables + hash | M | C1 | seeding determinism, validity on 1000 seeds |
| **C3** | Production + Labour | M | C2 | E3, E4, E7 on closed-market runs |
| **C4** | Market clearing, price rule, consumption | L (**risk**) | C3 | E5, E6, no zero trades while produced |
| **C5** | Demography (monthly), dividends | S | C4 | E8 |
| **C6** | Headless economy report (`--economy`), sweeps (100 seeds × 20 y), damping/tuning, shock test | L (**schedule risk**) | C4–C5 | E1–E14, ≥ 90% non-collapse |
| **C7** | Snapshot v3, host wiring, smoke/CI economy compare | S | C6 (shape may be drafted at C2) | E12, E11 |

Critical path: **C0 → C1 → C2 → C3 → C4 → C6**. C5 and the client window (M1.E) run beside C6. M1.D starts after C1 (needs ledger categories and C0 controllers) and can run parallel to C3–C6 in `Sim/Finance/`. Highest risk: price/wage oscillation and death spirals; mitigation is damping parameters, tuning in the headless sweep before any UI exists, and not reusing the determinism probe's market logic (it showed trade dying in long runs).

## 8. Acceptance (M1.C)

1. E1–E14 green; 100 seeds × 20 years invariant-clean; non-collapse in ≥ 90% of seeds.
2. 3-OS CI identical hash for a 20-year economy run; JIT/GC matrix extended.
3. Headless output shows plausible prices, employment 40–98%, no zero or infinite price.
4. No gate lowered, no architecture test weakened; test manifest regenerated; layering unchanged.
5. `M1_C_REPORT.md` with measured sweep results.

## 9. Keeping other rulesets possible (without building anything)

- Mechanisms are accounting and clearing: ledger, accounts, `Apportion`-based proportional allocation, bounded price rule. They do not mention grain, humans or money's historical form.
- Everything world-flavoured is ruleset data: goods and their need tiers, recipes (inputs may be any keyed good, including future non-material ones), cohort kinds, base prices, rule parameters (`k`, `s`, bounds, reserves).
- Not generalised now (no concrete second use): alternative clearing algorithms, multiple currencies (the design allows it; M1 has one), non-market allocation, species-specific needs. Adding one later means a new system registered by the ruleset, not an edit of this one.
- Guardrail tests: no reference to `Goods.Grain`-style constants inside economy systems (they read ruleset tables); no `enum` of cohort kinds in Sim state.

## 10. Explicit non-goals

Company entry/exit, investment, credit, inflation, tariffs, inter-market trade (stretch), skills, unions, culture/religion, any fantasy or expansion mechanic, performance work beyond staying inside the 24-province budget.
