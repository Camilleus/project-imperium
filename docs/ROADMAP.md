# Roadmap

Status: Draft v1. **Milestones M1–M4 below are superseded by `implementation/M1_IMPLEMENTATION_PLAN.md` (M1.A–M1.H, first playable world); this roadmap is re-baselined after M1.H.** Until then read "M1" as the new plan, and old M1–M4 content as a backlog. Estimates are planning estimates with ±40% uncertainty at this stage; they are re-baselined at the end of M0 and M3.

## 1. Strategy

1. **Prove the simulation before the presentation.** Headless first: M1–M3 produce a running economy tested without a UI.
2. **Vertical slices.** Each milestone leaves the project in a runnable, tested state.
3. **Scale proof early.** A synthetic scale generator exists before content does.
4. **One era first.** Engine and tools mature on one era pack; further eras are content work.
5. **Decision checkpoints** for the engine (TECHNOLOGY_DECISION §7).
6. **No fake systems.** A system is merged only with real behavior + tests.

## 2. Stages

| Stage | Name | Goal | Gate |
|---|---|---|---|
| S0 | Foundation | Toolchain, CI, core library, determinism harness, UI/map spikes | CP-0, CP-1 passed |
| S1 | Simulation kernel + world + people | Headless world with geography, populations evolving | Determinism + conservation tests green |
| S2 | Economy core | Production, markets, labor, enterprises, consumption, ledger | Economy self-organizes in headless runs |
| S3 | Public sector | Tax, budget, debt, minimal politics, groups, law-lite | MVP simulation complete headless; scale generator results |
| S4 | Client MVP | Godot client: map, panels, charts, commands, save/load | **MVP** acceptance (§4) |
| S5 | Depth I | Law/admin/regional autonomy full; group dynamics; dynasties; crises | Playtest-driven |
| S6 | Depth II | Technology & diffusion, religion/culture, diplomacy, warfare, trade logistics | Vertical slice of the "grand strategy" loop |
| S7 | Cities | Detailed city mode, urbanism per era | |
| S8 | Eras and world scale | Era packs, Earth map, scale to target | |
| S9 | Polish, mod support, release | Balance, UX, localization, distribution | 1.0 |

## 3. Milestones (S0–S4 in detail)

Effort in "person-months (pm)". Duration assumes the core team in §8.

### M0 — Foundation and spikes (≈ 4–6 weeks, ~5 pm)
- Dev environment: .NET SDK + Godot .NET pinned; bootstrap script; repo layout; CI on 3 OSes (builds, tests, headless smoke).
- `Imperium.Core`: typed IDs, `Fixed`/`Money`/`Quantity`, RNG streams, calendar, event bus, tables, hashing; banned-API analyzers; architecture tests.
- Determinism harness: hash comparison across OS in CI (even with a trivial sim).
- **Spike A (UI)**: Godot `VirtualTable` (10k rows), line chart, rich tooltip, localization round-trip (PL/EN plural).
- **Spike B (map)**: data-texture hex shader rendering 20k–100k hexes with 3 overlays on integrated GPU, all 3 OSes.
- ADR set finalized (0001–0013 accepted or amended).
- **Exit**: CP-0 and CP-1 results documented; roadmap re-baselined.

### M0.1 — Core verification and determinism (hardening of M0; in progress)
- Verification of `Imperium.Core` against independent references (Python RNG/hasher references, BigInteger oracle), CI test-count gate, analyzer verification plus a semantic floating-point scan, `Imperium.DeterminismProbe` with cross-OS hash comparison.
- Status and open decisions: `docs/implementation/M0.1_COMPLETION_REPORT.md`. **Exit**: numeric policy decided (ADR-0014), CI green on 3 OSes, probe golden hashes reviewed and frozen.

### M1 (old numbering, superseded — see banner) — World, scheduler, population (≈ 8–10 weeks, ~8 pm)
- Scheduler with tiers, buckets, phases; `SimState`; command queue; snapshot publisher.
- Procedural world generator (small): heightmap, rivers, provinces, regions, resources.
- Population cohorts with demography (births, deaths, aging), carrying capacity via food proxy.
- Headless runner, metrics CSV, state hashing, invariant checker, replay.
- Save/load container v1 with section versioning.
- **Exit**: 200 simulated years × 100 seeds with no invariant violations; population plausible; hash determinism 1 vs N threads and across OS; save round-trip.

### M2 — Economy core (≈ 12–16 weeks, ~14 pm)
- Ledger + stock ledger; goods/recipes content pipeline (JSON + schema + validation).
- Production (detailed chains for 3 families), markets (clearing), labor market, consumption & needs, enterprises (entry/exit/expansion), trade between markets with transport costs.
- Settlements (aggregate) emerge/grow; migration.
- Economy diagnostics: price vs cost, profit rates, unemployment, trade balance.
- **Exit**: steady-state and shock tests pass; economy self-organizes (§4 criteria E1–E5) headless.

### M3 — Public sector, society, politics-lite, scale proof (≈ 10–14 weeks, ~12 pm)
- Tax instruments, budgets (central/regional/city), treasury, borrowing, inflation measurement.
- Groups (initial set, dynamic influence), satisfaction/loyalty/demands, legitimacy, government parameters, rulers & succession, 3 crisis types, law-lite with policy compilation and implementation lag.
- Player and AI use the same commands; minimal AI (budget/policy heuristics).
- Scale generator: synthetic 80-state / 10⁴-settlement world measuring tick cost and memory.
- **Exit**: MVP simulation complete headless; scale results documented; risk re-baseline.

### M4 — Client MVP (≈ 12–16 weeks, ~14 pm; overlaps with end of M3)
- Godot client: map renderer (political, economy, population, trade overlays), panels (province, settlement, state, market, enterprise, groups, law, budget), charts, notifications/decision inbox, chronicle, time controls, inspector (dev), settings, localization PL/EN.
- Command UI: policies, infrastructure investment, enterprise founding/subsidy, regional tax settings.
- Save/load UI, autosave, replay recording.
- **Exit**: MVP acceptance (§4) passed on Linux, Windows, macOS.

### M5 — MVP hardening (≈ 4–6 weeks, ~4 pm)
Playtests with outside players, balance sweeps, performance, bug triage, packaging, documentation of lessons → roadmap re-plan for S5+.

**Total S0–S4 (MVP): ~14 months for 3–4 people (≈ 55–60 pm).** Realistic range 12–18 months.

## 4. MVP definition and acceptance criteria

### 4.1 Scope (what ships)
Reference world "Pocket Imperium" (an internal scenario working title, procedurally generated with a fixed demo seed plus seed selector):
- **Geography**: ~1,500 hexes, 24 provinces, 6 regions, coast + river + highlands.
- **Political entities**: 4 states (hereditary monarchy, council/elective republic, tribal chiefdom, a merchant city-state) built from the same parameter vector.
- **Settlements**: ~14 (3 cities, rest towns/villages) with emergence and growth.
- **Population**: cohort model, ~8–12 occupations, 2 cultures, 2 religions (cosmetic differences + minor mechanical effects), ~300k–1M total people.
- **Economy**: 12 goods, 3 production chains, 3–5 markets with trade links, 50–300 enterprises (emergent), labor market (3 skill levels), consumption with 4–5 needs.
- **Public finance**: taxes (land/head, customs, profit), budgets, borrowing, inflation index.
- **Politics**: 5–6 groups, legitimacy, succession, 3 crisis types, ~10 laws/policies with implementation lag.
- **Player actions**: change tax/tariff/regulation/subsidy policies, invest in roads/ports/granaries/markets, found or subsidize enterprises, set regional tax retention, appoint governor-like roles, manage budget lines, pause/speed, save/load.
- **UI**: map with overlays, panels, charts, inbox, chronicle (basic), PL/EN.
- **Excluded**: warfare, full diplomacy, detailed city mode, technology tree (a minimal "productivity improvement" abstraction may exist), religion mechanics beyond tags, Earth maps, multiple eras, mods.

### 4.2 Acceptance criteria (measurable)

**Correctness and robustness**
- **R1** 100 seeds × 100 simulated years headless: 0 exceptions, 0 invariant violations (money conservation exact; goods conservation exact; no negative stocks/cohorts; no dangling IDs).
- **R2** Determinism: for 10 seeds, state-hash logs are bit-identical across (a) two runs, (b) 1 vs 8 worker threads, (c) Linux/Windows/macOS CI builds.
- **R3** Save/load: save at random ticks, load, continue 10 years ⇒ hash log identical to uninterrupted run (10 seeds). A fixture save from the previous milestone loads via migration.
- **R4** Replay: seed + command log reproduces final hash.

**Performance** (reference machine: 8-core, 16 GB RAM, integrated or mid GPU; to be fixed at M0)
- **P1** Headless: 50 simulated years of the MVP world in ≤ 20 s (≥ 900 days/s).
- **P2** Client: ≥ 60 fps at speed 3 with the political overlay; frame time never blocked by sim (> 99% frames < 20 ms).
- **P3** Steady-state allocations in tick loop: ≤ 1 KB/tick average after warm-up.
- **P4** Save ≤ 1 s, load ≤ 3 s for the MVP world.
- **P5** Scale generator (non-MVP, informational): 80 states/10⁴ settlements runs and reports tick budgets (target in SIMULATION_DESIGN §12).

**Emergence (the point of the MVP; evaluated over 100 seeds × 100 years with zero player commands)**
- **E1** Prices self-organize: in ≥ 90% of (market, good) pairs with trade, price stays within [0.4×, 3×] of cost-of-production anchor after year 10; no persistent zero-price/clamp for > 1 simulated year.
- **E2** Enterprise dynamics: ≥ 95% of seeds show both enterprise entries and exits (births and bankruptcies > 0) and a net sector structure change (≥ 1 sector's share shifts ≥ 20% relative).
- **E3** Population stays plausible: after 100 years total population in [0.3×, 5×] of initial in ≥ 95% of seeds; no cohort collapse due to numerical artifacts.
- **E4** Settlement dynamics: ≥ 50% of seeds produce ≥ 1 new settlement and ≥ 1 city growing a size class; ≥ 20% show a settlement decline.
- **E5** Political dynamics without player: ≥ 80% of seeds have ≥ 1 non-trivial political event (succession, crisis or legitimacy swing > 0.3) within 100 years; ≥ 5% show a state fragmentation or regime parameter shift (so outcomes vary).
- **E6** Outcome diversity: Gini of final state sizes and final economic output rank orders vary between seeds (no deterministic "winner"): top-ranked state differs in ≥ 40% of seeds pairs.

**Responsiveness to the player (scripted scenario tests)**
- **C1** Raising land tax by 10 points changes revenue in the expected direction in year 1, reduces landowner/peasant satisfaction in the expected sign, and shows evasion/compliance effect after implementation lag (within documented tolerance).
- **C2** Building a road/port between two markets reduces the price gap for traded goods within 3 years in ≥ 90% of test cases.
- **C3** Subsidizing an enterprise sector increases its capacity/employment relative to a control run with the same seed.
- **C4** A law with low administrative capacity shows de facto implementation < de jure, converging as capacity is raised.
- **C5** A tariff on good G reduces imports of G and increases customs revenue then (depending on elasticity) reduces it, matching the documented model.

**UX and tooling**
- **U1** From launch to a running game ≤ 3 clicks; time controls responsive (< 100 ms).
- **U2** Every displayed key number offers a "why?" tooltip with modifier/driver breakdown.
- **U3** Playtest: 5 external testers can state, after 30 minutes, why one of the settlements grew or declined using in-game tools (≥ 4 of 5).
- **U4** PL and EN switch at runtime, no untranslated keys in screens.
- **U5** Builds run on all three OSes from CI artifacts.

**Quality**
- **Q1** Unit/integration coverage: all ledger, market-clearing, tax and law-compilation code paths covered by tests incl. property tests; CI green on all OSes.
- **Q2** Architecture tests (layer rules, banned APIs) green.

### 4.3 Definition of done for MVP
All criteria above pass on the CI matrix; a recorded 30-minute playthrough demonstrates the player influencing development; retrospective with roadmap re-plan.

## 5. Dependencies between milestones

```
M0 ─► M1 ─► M2 ─► M3 ─► M4 ─► M5 ─► S5…
        └─(map spike)─► M4 (renderer)
 UI spike ───────────────► M4
 Scale generator (M3) ─► feeds S8 planning; informs LOD (S6+)
 Content pipeline (M2) ─► era packs (S8)
```
S5 (law/admin/groups/dynasties), S6 (tech/diplomacy/war/logistics) and S7 (cities) can partly overlap after M5 if the team is large enough; S5 precedes S6 because war/diplomacy depend on stable internal models.

## 6. Risk register

| ID | Risk | Likelihood | Impact | Mitigation | Early signal |
|---|---|---|---|---|---|
| R-01 | Emergent economy unstable/degenerate (hyperinflation, death spirals, absurd prices) | High | High | Bounded price steps; invariants; K-seed sweeps from M2; buffers/floors; diagnostics tools | Sweep distribution tails |
| R-02 | Determinism leaks (float, iteration order, threads) | Med | High | Fixed-point, analyzers, cross-OS CI hash from M0 | CI hash mismatch |
| R-03 | Scale target not achievable in C# | Med | High | Struct-of-arrays, LOD, scale generator M3, GDExtension hotspots as last resort | Scale generator numbers |
| R-04 | UI complexity/cost (dense data screens) | High | Med-High | UI spike M0, dedicated widget toolkit, UX prototyping, progressive disclosure | Spike cost |
| R-05 | Godot C# friction (bindings, hot reload, platform quirks, macOS signing) | Med | Med | Sim independent of engine; checkpoints; Unity fallback plan | Spike results |
| R-06 | Scope creep ("everything is a system") | High | High | Roadmap gates; "no placeholder systems"; cut list; MVP discipline | Milestone slip > 25% |
| R-07 | Content volume (eras) | High | High | Data pipeline early; era packs after engine stabilization; procedural helpers; tooling | Cost per content unit |
| R-08 | Save compatibility churn | Med | Med | Section versions + fixtures from M1; migration CI | Migration test failures |
| R-09 | Legibility: players cannot understand why things happen | High | High | "Why?" provenance, modifier breakdowns, summary UI, playtests U3 | Playtest failures |
| R-10 | AI quality (states acting sensibly) | High | Med-High | Same command path, utility AI with explainable scoring, sweep tests, simplified tier-C | Absurd AI behavior |
| R-11 | Group/government dynamics produce chaos or boredom | Med | High | Bounded numbers, hysteresis, tuning tools, scenario tests | Sweeps show extremes |
| R-12 | Team bus factor / knowledge loss | Med | Med | ADRs, docs-as-code, tests as specifications | |
| R-13 | Licensing of map datasets/art/fonts | Low-Med | Med | License register; prefer CC0/permissive; review at M8 | |
| R-14 | Performance regressions unnoticed | Med | Med | Perf CI, tick profiler | |
| R-15 | Solo/small-team burnout over long horizon | Med | High | Milestone cadence with visible wins, realistic scope, public devlog | |

## 7. Cross-platform and distribution plan

- Per-milestone CI artifacts on all three OSes from M0.
- M4: first signed test builds; macOS notarization path validated.
- Distribution candidates: Steam (primary), itch.io (demo/devlog), direct download. Linux: tar.gz + (optionally) Flatpak. Each channel's requirements assessed at M5.
- Platform limitations documented (TECHNOLOGY_DECISION §6) and tracked in a living `docs/PLATFORM_NOTES.md` once builds exist.

## 8. Complexity estimate and team composition

### 8.1 Complexity
Rough sizing of the full vision (S0–S9) for a content-rich 1.0: **~400–600 person-months** (≈ 6 people × 6–8 years, or a smaller team with a longer timeline and narrower scope). The MVP (S0–S4 + M5) is ≈ **55–60 pm**, roughly 10–15% of the whole. Breakdown (order of magnitude): simulation/domain code 35%, UI/UX 25%, tools/tests/infrastructure 10%, content/data/balance 20%, art/audio 10%. Exact numbers will move after M3.

### 8.2 Recommended team
**MVP phase (3–4 people):**
1. **Technical lead / simulation engineer** (C#, data-oriented design, determinism, performance).
2. **Gameplay/economy engineer** (systems modeling; economics background strongly helpful).
3. **Client/UI engineer** (Godot C#, UI toolkit, shaders/map rendering).
4. **Game designer / systems designer** (part-time → full): content data, balance, UX flows; can double as producer.
+ Contract: UI/UX designer (burst), artist for icons/map style (burst), QA/playtesters (M5).

**Full production (6–9 people):** + second simulation engineer (politics/diplomacy/war), tools engineer (content editors, inspectors, CI/build), technical artist (map/city rendering), content designers (2: economy/history, narrative/events), UI/UX designer (full-time), audio (contract), community/producer.

A solo developer can build M0–M2 (headless economy) in ~12–18 months; the full vision is not realistic solo.

## 9. Immediate next step

**Proposed first implementation milestone: M0 — Foundation and spikes** (scope above). Start condition: approval of this design package. First actions: install pinned .NET SDK + Godot .NET, create solution skeleton and CI, implement `Imperium.Core` primitives with property tests, then the UI and map spikes. No simulation features before M0 exit.
