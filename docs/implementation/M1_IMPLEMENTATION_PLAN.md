# M1 — First Playable World: implementation plan

Status: Accepted by owner 2026-12-12 (D1–D4 resolved, §8); M1.0 done. Basis: `M1_REPOSITORY_STATE.md`. Parallel execution: `M1_AGENT_WORKSTREAMS.md`.
**M1 is done when a person can launch the game, watch a small economy run, inspect it, save, quit, load and continue — not when documents are complete.**

## 1. Scope (reduced, coherent)

| Target | M1 version | Cut / deferred |
|---|---|---|
| 4 countries, 24 provinces, ~14 settlements | Generated from a seed (fixed demo seed + seed field). 6 provinces/country, 3–4 settlements/country | Hexes, regions, rivers, terrain art |
| 12 goods | 6 raw (Grain, Fish, Wood, Stone, Ore, Wool), 6 made (Bread, Cloth, Iron, Tools, Furniture, Wine). Content in C# tables shaped like future JSON defs | JSON content pipeline (ADR-0008 deferred, no behavior lost) |
| Population & groups | Per settlement 3 classes (Laborers, Artisans, Elite). Counts + money pool per class. Births/deaths driven by food satisfaction | Age cohorts, culture, religion, migration |
| Production & consumption | ~40 companies fixed at world gen, 1 recipe each, capacity-limited. Households buy by need tiers (food → clothing/tools → furniture/wine) | Company entry/exit, investment |
| Markets & prices | One market per country (4). Daily clearing, bounded price adjustment on excess demand | Inter-market trade/transport (stretch only, §5 M1.C) |
| Employment & wages | Job slots per company; unemployment visible; wage adjusts on vacancy/unemployment | Skills, unions |
| Taxes & budgets | Head tax on Laborers/Artisans + profit tax on companies → country treasury → public wages and upkeep (paid to Laborers/Elite). **No debt, no money creation** | Borrowing, inflation, tariffs |
| Political ownership | Province→country ownership, country info, 1 player-controlled country | Groups, legitimacy, succession, laws, war, diplomacy |
| Clock, save/load | Daily tick, pause, 3 speeds, manual save/load, continue-latest | Autosave, replay UI, mods |
| Commands | `SetTaxRate`, `SetSpeed` (host-level) — enough to prove validated command path for human **and** scripted AI | Everything else |

Trade-off: the economy is deliberately a closed, conservative loop (money and goods are exactly conserved or explicitly sunk/produced). It will be simplistic but every UI number is the result of the simulation, and invariants are testable.

## 2. Player loop

Main menu (New game: seed + country; Continue; Load; Quit) → world generates in <2 s → map with 4 coloured countries, 24 selectable provinces, settlement markers → click province/settlement → panel (owner, population by class, employment, companies, stocks, local prices, treasury) → top bar: date, speed, pause, country treasury, total population → Economy window (goods table: price, supply, demand, trend; country budget: income/spend lines; tax-rate control) → run time, watch prices/employment/treasury move, change tax rate and see revenue and satisfaction respond → Save → quit → Continue → identical state. Errors (corrupt/incompatible save, command rejected) show a message and never crash.

## 3. Architecture decisions for M1

Reuse as-is: everything in `Imperium.Core`. Follow `TECHNICAL_ARCHITECTURE.md` with these concrete choices:

- **Assemblies added (3 + 1 exe + client):** `Imperium.Sim` (state, systems, worldgen, save sections), `Imperium.Api` (plain commands/snapshot records + `ISimHost`), `Imperium.Host` (tick driver, command queue, snapshot build, save container with Brotli+checksum), `Imperium.Headless` (CLI), `client/Imperium.Client` (Godot, outside `src/` and `Imperium.sln`). No `Content`/`Persistence` assemblies in M1.
- **Layering enforced by new architecture tests:** Sim → Core only; Api → Core only; Host → Sim, Api, Core; Client → Api, Host only (never Sim); no Godot in `src/`.
- **Host is synchronous and single-threaded in M1.** The client calls `Host.Advance(maxTicks)` from `_Process` (a tick costs microseconds at this size). ADR-0013's sim thread is added later inside Host without touching Sim or Api. Snapshots are immutable and built after ticks, so the contract is already thread-safe.
- **Authoritative host + command log** (ADR-0015): all state changes go `Command → validate(PlayerId) → apply in Input phase`; scripted AI uses the same path. Single-player = in-process host.
- **Numerics:** current M0.1 semantics are frozen for M1 (ADR-0014). No `float`/`double`/`DateTime`/`Random` in Sim (already enforced by analyzers).
- **Tick order (ADR-0003 subset):** Input (commands) → Demography (monthly) → RealEconomy (daily: production, labor, market clearing, consumption) → Finance (monthly: wages, taxes, budget) → PostTick (metrics history, snapshot, hash).
- **Save:** header (format version, hash version, RNG version, seed, tick, command log) + one binary section per module via `ISaveSection`; `Rebuild()` for derived data; verified by "save at tick N, load, run K ticks == uninterrupted hash". Needs additive `Table` restore API in Core.
- **Map:** 2D, province-level. World gen assigns ~1,500 integer cells to 24 provinces (seeded integer Voronoi); client draws cells with `_Draw` (flat colour per owner/overlay) and province borders from adjacency. Province id lookup = cell→province array in the snapshot. Hex/data-texture shader (ADR-0011) is not needed at this scale.

## 4. Milestones

Legend: S ≈ 1–2 agent-days, M ≈ 3–5, L ≈ 6–10 (single agent, includes review/fix loop). Estimates are guesses.

### M1.0 — Baseline and decisions (S) — **DONE 2026-12-12**
- Objective: stable base; settle ADR-0014/0015.
- Work: owner merges the M0.1 PR (supersedes PR #1) or authorises M1 branches from M0.1 head; accept/amend ADR-0014, ADR-0015.
- Acceptance: `main` (or agreed base) green on all required checks; ADRs Accepted.
- Parallel: no. Blocks everything that changes Core semantics (`Table` restore, hash version).

### M1.A — Bootstrap: contracts, skeleton host, Godot shell (M) — **critical path**
- **Progress 2026-12-12:** A1 (Sim/Api/Host/Headless, layering tests, contract v1) and the Godot spike are done — see `M1_A1_REPORT.md`. Client shell (menu, world scene, `HostBridge`) landed with M1.B (see `M1_B_REPORT.md`). Remaining: promote `client-smoke` to required.
- Godot.NET.Sdk restores from nuget.org; the "fall back to a pinned local feed" risk below is retired.
- Objective: a Godot app that starts, opens a world screen, and shows a date advancing from a real `Imperium.Sim` tick loop.
- User-visible: menu → empty map placeholder + top bar with date, Play/Pause, speeds.
- Work: create `Imperium.Sim` (empty `SimState`, `Scheduler`, phase list, `CommandQueue`), `Imperium.Api` (contract freeze: commands, snapshot records, `ISimHost` — see workstreams §3), `Imperium.Host`, `client/Imperium.Client` (project.godot, main menu scene, world scene, `HostBridge` node), architecture tests for new layering, CI job `client-smoke` (ubuntu, pinned Godot 4.7.2 download with SHA-512, `--headless --quit-after` smoke script that boots host and advances 30 ticks), update `expected_tests.json`.
- Files: `src/Imperium.{Sim,Api,Host}/`, `client/Imperium.Client/`, `tests/Imperium.Architecture.Tests/`, `.github/workflows/ci.yml`.
- Tests: layering tests; scheduler order test; Host advances N ticks deterministically (hash equality over two runs); client smoke.
- Acceptance: `dotnet build/test Imperium.sln` green; Godot smoke green in CI; running the editor project shows the date advancing; contracts frozen in git tag/commit referenced by workstreams doc.
- Risks: Godot.NET.Sdk restore on CI runners (spike only proved local nupkg) → try nuget.org first, fall back to pinned local-feed download in CI; net10 vs Godot's net8 default (spike OK).
- Parallel: no (it creates the contracts others need). Within it, client shell and Sim skeleton can be split after the Api freeze.

### M1.B — World model and deterministic initialization (M) — **DONE 2026-12-12 (branch `feat/m1b-world-and-client`, contract v2; see `M1_B_REPORT.md`)**
- Objective: seed → full world state with the target counts.
- User-visible (headless): `Imperium.Headless new --seed 42 --dump` prints countries/provinces/settlements; map cell layout available in snapshot.
- Work: tables (`Country`, `Province`, `Settlement`, `Company`, `Market`, goods defs), generator (cells→provinces→countries→settlements→resources→companies→initial stocks/money/population), `StateHasher` snapshot of world, invariants (ownership integrity, no dangling ids, money total recorded).
- Tests: same seed ⇒ same hash; different seeds differ; counts (4/24/14±, 12 goods); 200 seeds generate without invariant violation; every province reachable (connected adjacency).
- Acceptance: all above + generation <200 ms; cross-OS hash equality added to CI compare.
- Risks: generator producing degenerate maps (disconnected countries, no food producers) → rejection/repair loop deterministic, bounded.
- Parallel: after M1.A. Map/UI (E) and Economy (C) code against its tables; table shapes are part of the contract freeze.

### M1.C — Economic core (L) — **critical path, highest risk**
- Objective: production, labor, consumption, market clearing produce a self-consistent, non-collapsing economy over 10+ years.
- User-visible: numbers move plausibly in headless output; no zero/∞ prices; employment between 40–98%.
- Work: daily systems in this order — Production (inputs consumed, output to company stock), Labor (job slots vs unemployed per settlement, wage adjust), Market (company sells stock, households/companies buy by budget; price adjusts by bounded excess-demand rule using `Fixed`; remainders via `Apportion`), Consumption (need tiers; unmet need feeds demography), Demography (monthly, food-satisfaction driven). Goods ledger (produced − consumed − Δstock = 0) and money ledger (Σ constant).
- Tests: conservation after every tick (property test over seeds); 10-year runs: no negative stock/cash, prices within [0.25×, 4×] base, population within [0.3×, 5×]; a "shock" test (drop grain output 50%) raises grain price and lowers growth; determinism hash over 200 seeds × N ticks; probe-style cross-OS compare.
- Acceptance: invariants clean on 100 seeds × 20 years; economy does not collapse in ≥ 90% of seeds (define "collapse": >50% population loss or any good with zero trades for >1 year while produced).
- Risks: price/wage oscillation or death spirals (mitigate with damping, tuned in headless sweep before UI exists); probe showed trade dying in long runs → do not reuse probe market logic; tuning time is the main schedule risk.
- Stretch (only if C finishes early): arbitrage trade between the 4 markets with distance cost.
- Parallel: runs alongside E (client) and G-prep (save sections can be written per module as modules land). Internal split: Production+Labor / Market+Consumption must share the ledger contract first.

### M1.D — Public finance and commands (M)
- Objective: taxes, budgets, and one validated command used by human and AI.
- User-visible: country treasury, income/expense lines; player changes tax rate and sees revenue and household cash/satisfaction respond; AI countries adjust tax rates by a scripted rule.
- Work: Finance phase (monthly collection → treasury → public wages/upkeep; spend clipped at treasury), `SetTaxRate` validation (player owns country, 0–40%, rate-change cooldown), `ScriptedController` in Host issuing the same command, command log appended per tick.
- Tests: money conservation including treasuries; invalid commands rejected with reason codes, state unchanged; command-log replay (seed + log ⇒ same hash); C1-style scenario (tax up ⇒ revenue up in first month, household cash down).
- Acceptance: as above; no path mutates state outside the Input phase.
- Parallel: starts once C's ledger contract exists; Finance code touches only `Sim/Finance/`.

### M1.E — Map and inspection UI (M) — can start after M1.A+B contract
- Objective: world is visible and inspectable.
- User-visible: coloured province map, borders, settlement markers, hover/click selection, province and settlement panels, country panel, overlay switch (owner / population / main-good price).
- Work: `MapView` (cells from snapshot), selection (cell→province), `ProvincePanel`, `SettlementPanel`, `CountryPanel`, simple table widgets (plain Godot `Tree`/`GridContainer`; no custom toolkit).
- Tests: pure view-model unit tests (no Godot) for formatting/sorting; client smoke loads a snapshot fixture and selects a province headlessly; manual checklist in acceptance.
- Acceptance: every displayed number traces to a snapshot field; province under cursor is always the correct simulation entity (test with all 24).
- Risks: scope creep into UI polish → fixed list of panels above, no theming work.
- Parallel: yes, develops against a canned `WorldSnapshot` fixture generated by Headless.

### M1.F — Time controls and observability (S–M)
- Objective: the player can *see* change over time.
- User-visible: pause/1×/2×/5× (real time per day: 1.0/0.5/0.2 s), economy window with price table + sparkline history (last 360 days) per good, budget history, event feed (famine, insolvency, shortage).
- Work: history ring buffers in Sim `PostTick` (derived, not hashed, rebuilt on load or saved — decide in M1.G), events → snapshot feed, client charts via `_Draw`.
- Acceptance: running 5 simulated years at 5× shows visible trends; UI stays >30 fps.
- Parallel: after C/D expose stats; client side parallel with D.

### M1.G — Save / load (M) — **critical path**
- Objective: durable, verified persistence.
- User-visible: Save, Load, Continue; clear errors for missing/corrupt/newer-version files.
- Work: additive `Table` restore/serialize API (Core), `ISaveSection` per Sim module, container (header + Brotli sections + CRC/SHA), version constants (format, hash, RNG), `Rebuild()`, load validation (invariants + hash recompute), UI.
- Tests: round-trip at random ticks over 20 seeds then +2 years == uninterrupted hash (R3); truncated/bit-flipped/wrong-version file rejected cleanly; fixture save committed for future migration tests; debug JSON dump tool in Headless.
- Acceptance: the above + save ≤1 s, load ≤3 s.
- Risks: forgetting a state field (caught by round-trip hash test, provided the hash covers all authoritative state — hash coverage test: mutating any field changes the hash).
- Parallel: section writers per module in parallel; container+UI separately.

### M1.H — End-to-end playable acceptance (S)
- Objective: prove the 9 player requirements from the brief.
- Work: scripted headless E2E (new → run 5 years → command → save → load → run → compare), Godot smoke E2E, manual playthrough checklist (10 min), fix list, `M1_ACCEPTANCE.md`, tagged build artefact for Linux (Windows/macOS export stays post-M1; documented).
- Acceptance: checklist green; CI green on 3 OS for all non-Godot parts and ubuntu for client smoke; known-issues list written.

## 5. Critical path and sequencing

```
M1.0 ─► M1.A ─► M1.B ─► M1.C ─► M1.D ─► M1.G ─► M1.H
                  │        │        └─► M1.F ───────┘
                  └────────┴──► M1.E (client, parallel from contract freeze) ──┘
```
Critical path: 0 → A → B → C → D → G → H. Longest/riskiest segment: **C (economy tuning)**. E, F-client and G-sections shorten wall time only if contracts are frozen at the end of A. Rough total: **≈ 25–35 agent-days sequential-equivalent, ≈ 3–5 calendar weeks with 3 parallel agents** (low confidence).

## 6. Acceptance summary (M1 as a whole)

1. `dotnet test` green on 3 OS; determinism hash identical across OS for world gen + 20-year headless run.
2. Invariants (money, goods, ids) clean on 100 seeds × 20 years.
3. Save/load round-trip hash-identical.
4. Godot client: new game, map, selection, panels, time controls, tax command, save/load/continue — manual checklist passes; smoke job green.
5. No Godot reference in `src/`; layering tests green; no new banned-API suppressions.

## 7. Risks (ranked)

1. Economy tuning instability (C) — mitigate: headless sweeps before UI, damping, conservative bounds, shock tests.
2. Contract churn after parallel start — mitigate: freeze at end of A; changes only via main agent.
3. Godot CI/restore across environments — mitigate: client excluded from `Imperium.sln`; smoke job isolated and not a required check initially.
4. Save completeness — mitigate: hash-coverage test + round-trip.
5. Scope creep (UI polish, extra systems) — mitigate: §1 cut list is binding.
6. Owner-gated items (M1.0) stalling work — mitigate: M1.A can start from the M0.1 head without ADRs; ADR-0014 only gates M1.G.

## 8. Owner decisions (resolved 2026-12-12)

- **D1** M0.1 merged to `main` via PR #2 (PR #1 closed as merged; it could not satisfy the new required `probe-compare` check on its own). **D2** accepted; ROADMAP carries a supersession banner and is re-baselined after M1.H. **D3** ADR-0014 and ADR-0015 Accepted. **D4** Linux-only playable artefact accepted; architecture and CI stay cross-platform.

Original questions, kept for the record:

- **D1** Merge M0.1 PR (and thereby close PR #1) before M1 starts, or branch M1 from the M0.1 head? *Recommended: open PR for M0.1 and merge when ready; M1 can proceed from M0.1 head meanwhile.*
- **D2** Accept that "M1" in this plan = reduced vertical slice replacing ROADMAP M1–M4 for now (ROADMAP re-baseline after M1.H).
- **D3** Accept ADR-0014 (freeze numerics as-is) and ADR-0015 (authoritative host + command log; lockstep not pursued).
- **D4** Linux-only client artefact for M1 acceptable?
Everything else (content in C# tables, map style, synchronous host, assembly set) is decided here and does not need approval.
