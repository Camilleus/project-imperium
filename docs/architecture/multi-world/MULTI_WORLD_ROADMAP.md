# Multi-World Roadmap

Status: proposal. Sequencing of the findings in [MULTI_WORLD_ARCHITECTURE_AUDIT](MULTI_WORLD_ARCHITECTURE_AUDIT.md) against the existing M1 plan (`../../implementation/M1_IMPLEMENTATION_PLAN.md`). Estimates use the plan's scale: S ≈ 1–2 agent-days, M ≈ 3–5. They are guesses.

Principle: **spend now only what is cheap now and expensive later.** Everything else gets a *trigger* — an observable event that starts the work — instead of a date. Nothing below implements a second world, species, magic, or a modding framework.

## Phase 0 — before M1.C starts (the economy hardens the content seam)

Cost: ≈ M in total. Touches Api contract v2→v3 (allowed now: no frozen golden hashes, no saves, one client).

| # | Change | Findings | Type | Size | Acceptance |
|---|---|---|---|---|---|
| 0.1 | Accept ADR-0016 (world identity), ADR-0017 (ruleset boundary), ADR-0018 (controller identity, viewer-scoped snapshots) — or amend them | F-19–F-25 | decision | S | owner decision recorded |
| 0.2 | `Ruleset` record in Sim (content tables, rule parameters, enabled system keys, presentation key); `Simulation.Create(Ruleset, WorldParams)`; build the single M1 ruleset from today's C# tables; dense ids resolved from keys at construction | F-07–F-09, F-25 | code + tests | M | existing 1160 tests still pass after mechanical updates; generator reads goods/terrains/kinds/names from the ruleset object |
| 0.3 | `WorldIdentity` / `ManifestHash` (Api record; Sim computes); mix manifest hash into the state-hash seed; carry it in `NewWorldOptions` result, `WorldSnapshot`, command-log header, headless output | F-22, F-23 | code + tests | S–M | test: changing any content value or parameter changes the hash; same ruleset ⇒ same manifest across 3 OS (extends the existing compare job) |
| 0.4 | Controller identity: `ControllerId` + kind (none/human/AI); validator checks control relationship; scripted AI gets a legal issuer; `Snapshot(viewer)` signature (same content for all viewers in M1) | F-19, F-20 | code + tests | S–M | AI-issued `SetTaxRate` accepted and logged; replay hash equal; host tests updated |
| 0.5 | Architecture tests: (a) Sim systems/generator contain no reference to content constants (only the ruleset-building class may name keys); (b) `Imperium.Api` contains no rule-limit constants; (c) Sim and Api source contain no user-visible string literals except in the M1 content table | F-07, F-09, F-10 | tests | S | tests fail on a deliberate violation (use the existing "verify violations with a real build" pattern) |
| 0.6 | **Canary ruleset** (test fixture only): a second, deliberately different `Ruleset` in `Imperium.Sim.Tests` — 3 goods with other keys, a different tax cap, different terrain list, different start date — run through generation, a command, replay and hash comparison. It proves the seam; it is *not* game content and is never shipped | F-08 | tests | S | canary generates a valid world, differs in manifest hash, replays identically |

Explicitly **not** in Phase 0: JSON loader, packs, scheduler, persistence, anything per-world.

## Phase 1 — during the first world (M1.C – M1.H and until 1.0)

| # | Change | Trigger / milestone | Findings | Size |
|---|---|---|---|---|
| 1.1 | All M1.C/D systems resolve content through the ruleset handles; population *classes* are a ruleset list (3 entries), never an enum; every M1 constant that is a game rule is a parameter | M1.C start | F-07, F-31 | part of M1.C |
| 1.2 | Save header fields = `WorldIdentity` + section list with module keys; load refuses on `ManifestHash`/sim-version mismatch with a precise diff; fixture save committed (ADR-0009 requirement) | M1.G | F-24 | part of M1.G |
| 1.3 | Host join/replay/load all use one `CheckCompatible(WorldIdentity)` routine | M1.G / M1.D | F-22 | S |
| 1.4 | Minimal scheduler with declared phases and `SystemKey` registry; systems listed by the ruleset | first M1.C system or when the second ordering dependency appears, whichever is first | F-05, F-14 | M (part of M1.C) |
| 1.5 | RNG system ids derived from module keys, with a registry + collision test; existing ids 1–2 keep their values | before the first module beyond world gen is added | F-04 | S |
| 1.6 | Names and labels: remove literals from Sim; goods/terrain/kind names move to content/loc keys; name generator becomes a ruleset definition | M1.F (UI/economy window) or before any localization work | F-10, F-29 | S–M |
| 1.7 | Client: no new `switch (key)` on content strings; introduce `PresentationProfile` with a lookup for terrain/kind colours and a `VisualProfile` resource (review and merge from `art/visual-foundation` after owner review of the art direction) | when the client gets its second look *or* the 3D view is adopted, whichever first | F-27, F-28 | M |
| 1.8 | **Decision doc, no code:** population/identity model — cohort key = location × occupation × declared *identity dimensions*; population *kinds* declare needs/lifecycle parameters; amend `WORLD_MODEL.md` §8 | before the first cohort table is written (post-M1) | F-30, F-31 | S (writing); implementation with M2 |
| 1.9 | JSON content pipeline per ADR-0008: schemas, loader producing the same `ContentTables`, `PackRef` hashes, base pack only | after M1.H, start of M2 | F-24 | M–L |
| 1.10 | Persistence assembly split from Host if the container outgrows it (existing plan) | M2+ | — | — |
| 1.11 | Scenario definition format (map/generator choice + initial state + rule options) | when the second scenario of The Eons of Nations is wanted | F-13 | S–M |

Gate for leaving Phase 1: the canary ruleset (0.6) still passes against the shipped Sim; no content constants in Sim systems (0.5a green); save header carries identity (1.2).

## Phase 2 — before the first major expansion

Start only when an expansion is committed (named scope, owner). Everything here is designed *with* that expansion's actual needs, not speculatively.

| # | Change | Why now | Findings |
|---|---|---|---|
| 2.1 | Pack layering base → expansion → mod with replace/merge/patch and conflict reports (ADR-0008 as designed) | expansions are packs | F-24 |
| 2.2 | Two-tier compatibility enforced: host manifest exact; client presentation-pack resolution with fallback policy; lobby shows differences | multiplayer + downloadable content | F-22 |
| 2.3 | Save compatibility policy implemented: ruleset-version lineages, expansion-added content rules, minimal migrations or explicit refusal; migration tests per released version (existing CI pattern) | expansion changes data/rules | F-24 |
| 2.4 | Module registration seam for world-specific systems: static registry, module state sections, module-keyed saves, per-module hash (already planned in TECHNICAL_ARCHITECTURE §10) | first expansion that needs code, not just data | F-14, F-15 |
| 2.5 | Viewer visibility implemented for the categories the expansion needs (map exploration, secret offices/knowledge) | W2-type secrecy or any fog of war | F-20 |
| 2.6 | Population kinds and identity dimensions implemented per 1.8 | expansion with a new species or identity model | F-30, F-31 |
| 2.7 | Presentation pack format: `VisualProfile` + `AssetCatalog` (key → scene, fallback chain) + `UiTheme` + animation/audio banks; pack loading by `PresentationKey`; asset packaging (Godot resource packs) | second art direction in production | F-27, F-28 |
| 2.8 | World-selected AI profiles (controllers keyed by ruleset), same `Submit` path | expansion adds AI-relevant mechanics | F-21 |
| 2.9 | Topology decision for the expansion: reuse the planar province graph, extend edge kinds as data, or provide a world-specific generator; **no generalized topology framework** | W2-type geometry | F-12 |
| 2.10 | Content lint in CI (schema, key uniqueness, loc coverage, IP denylist for W4-type packs) | content volume | architecture §9 |

## Phase 3 — long-term possibilities (not committed)

| Possibility | Trigger |
|---|---|
| Data-only community mods, workshop distribution, in-game browser | post-1.0 stabilization of schemas; moderation plan |
| Sandboxed deterministic scripting (ADR-0008 says post-1.0) | a concrete mod need that data cannot express *and* an API stability promise |
| Per-module assemblies for worlds | a second mechanism-heavy world makes namespace-only isolation painful |
| Network transport assembly, deltas for ~20 clients | multiplayer milestone (ADR-0015) |
| Non-monetary ledger | a second world's mechanics that cannot be goods/stocks |
| Generalized topology (multi-layer maps) | two worlds need it; until then world-specific |

## Explicit non-goals (all phases until a trigger fires)

Generic plugin framework; reflection-based discovery; open property bags on entities; generalized "agent" abstraction; implementing any W2–W4 species, magic, runes or fantasy content; migration infrastructure before an expansion changes data; multi-currency before a world needs it.

## Dependency sketch

```
ADR 0016/0017/0018 ─► 0.2 Ruleset ─► 0.5 arch tests ─► 0.6 canary
                  └─► 0.3 Identity ─► 1.2 save header ─► 1.3 compat check ─► 2.2 lobby policy
                  └─► 0.4 Controller/viewer ─► (M1.D AI) ─► 2.5 visibility
0.2 ─► 1.1 M1.C systems ─► 1.4 scheduler ─► 2.4 module seam
1.8 identity decision ─► M2 cohorts ─► 2.6
1.7 presentation lookup ─► 2.7 presentation pack
```
