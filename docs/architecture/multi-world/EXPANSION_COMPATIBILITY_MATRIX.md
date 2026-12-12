# Expansion Compatibility Matrix

Status: evaluation of the **current repository** (HEAD `15348b7`) against the four proposed worlds. Context: [MULTI_WORLD_ARCHITECTURE_AUDIT](MULTI_WORLD_ARCHITECTURE_AUDIT.md) (`F-nn`), [MULTI_WORLD_ARCHITECTURE](MULTI_WORLD_ARCHITECTURE.md).

**Legend**

| Mark | Meaning |
|---|---|
| **R** Ready | implemented (or the design is complete) and nothing blocks this world |
| **P** Partially ready | foundation exists but a named gap remains |
| **N** Not ready | absent, or the current design/code conflicts with the world's needs |
| **–** Not applicable | the world does not need this system |

**Basis column:** **I** = implemented in code on HEAD; **D** = documented design only; **0** = nothing exists. Ratings for systems with basis D or 0 can never be R unless the system is world-neutral infrastructure whose absence does not hinder the world; "N" there does **not** mean "wrongly designed" — the reason column says which.

Worlds/settings: **W1** The Eons of Nations historical base game · **W2** The Rise of Nexara (formerly Beyond the Walls) · **W3** Return of the Wild · **W4** Original Mythological Fantasy (archived, uncommitted architecture placeholder; not a canonical expansion).

## 1. Kernel and platform

| System | Basis | W1 | W2 | W3 | W4 | Reason for any non-R | Ref |
|---|---|---|---|---|---|---|---|
| Fixed-point numerics, `Money`/`Quantity`, apportionment | I | R | R | R | R | — | F-01 |
| RNG derivation | I | R | P | P | P | stream ids are central numeric constants in one static class; expansion modules need a collision-free allocation rule (derive from module key) | F-04 |
| Typed ids, tables, never-reused ids | I | R | R | R | R | — | F-01 |
| Event bus | I | R | R | R | R | — | F-01 |
| State hashing | I | P | P | P | P | hash does not cover goods table or any ruleset/manifest identity, so content differences are undetectable | F-23 |
| Calendar (12×30, tiers) | I | R | P | P | P | fixed structure; acceptable — names/eras are presentation; start date is a hard-coded literal (becomes a ruleset parameter). Do not generalize | F-03 |
| Layering/engine independence | I | R | R | R | R | — | F-02 |
| Scheduler / phases / system registry | D | N | N | N | N | does not exist; tick is hand-written. W1 needs it for M1.C anyway; W2–W4 additionally need world-selected systems | F-05, F-14 |
| Modifier tables (rune/tech/species effects) | D | N | N | N | N | not implemented; design is world-neutral and suits all four | F-17 |

## 2. Content and rules boundary

| System | Basis | W1 | W2 | W3 | W4 | Reason | Ref |
|---|---|---|---|---|---|---|---|
| Ruleset / world definition passed to Sim | 0 | N | N | N | N | `Simulation.Create(seed, countryCount, players)` is the whole definition; generator and rules are static | F-08 |
| Content definitions (goods, terrains, kinds) | I (C# consts) | P | N | N | N | W1 content exists as constants and is consumed by constant name; other worlds cannot supply content without editing Sim | F-07 |
| Data-driven content pipeline (JSON, schemas, layered packs) | D | N | N | N | N | ADR-0008 accepted, deferred; layering base→pack→mod is exactly what expansions need | F-24 |
| Rule parameters (limits, rates, start date) | I (consts, duplicated) | P | N | N | N | duplicated in Sim and Api; not data | F-09 |
| Content ids stable across content change | D | N | N | N | N | interning designed (ADR-0005), not implemented; ids are positions in a C# array | F-25 |
| Display text / localization | D | P | N | N | N | Sim emits English strings contrary to ADR-0012; W2–W4 need their own vocabularies and name languages | F-10, F-29 |
| Name generation per culture | D | P | N | N | N | one hard-coded pseudo-Germanic syllable table; W4 needs original phonologies | F-10 |
| Scenarios / start conditions | D | N | N | N | N | only `Generate(seed, countryCount)` | F-13 |

## 3. World model and generation

| System | Basis | W1 | W2 | W3 | W4 | Reason | Ref |
|---|---|---|---|---|---|---|---|
| World generation (deterministic, validated) | I | P | N | N | N | generator works and is validated, but one fixed algorithm/grid/terrain list; no parameterization by ruleset | F-07, F-12 |
| Map topology | I | P | N | P | P | planar single-layer grid; W1 Earth plan is hex [DOC]; **W2** needs a bounded crater with a dome boundary, an outside world and likely vertical movement (flying ships) | F-12 |
| Province graph (sim-facing adjacency) | I | R | P | R | R | graph exists; W2 may need edge kinds (dome gates, air routes) — add as data on edges when needed, not now | F-12 |
| Geography/environment rules (biome, climate, hazards) | D | N | N | N | N | design only (hazards via data events) | — |
| Settlement model | I (3 kinds) | P | N | P | P | kinds are hard-coded strings and population ranges; W2 dome city/outside colonies, W3 migration camps, W4 forgotten ruins need kinds as data | F-07 |

## 4. Population and society

| System | Basis | W1 | W2 | W3 | W4 | Reason | Ref |
|---|---|---|---|---|---|---|---|
| Population model | I (an `int`) / D (cohorts) | N | N | N | N | M1 has one integer per settlement; cohort design is human-centric. Not a defect for W1 now; schema decisions are due before M2 | F-30, F-31 |
| Multiple intelligent species | 0 | – | N | – | N | needs/lifecycle must be properties of a population *kind* declared by the ruleset; not designed | F-31 |
| Identity dimensions (ancestry, language, culture, religion, institution, political identity) | D (culture, religion only) | P | P | N | P | W3 requires independent interacting dimensions; design has a fixed pair. Decision needed before cohort schema | F-30 |
| Culture emergence/transformation, assimilation, revival | D | P | P | N | P | assimilation exists as a cohort transition in doc; emergence of *new* cultures and revival are not designed | F-30 |
| Non-biological populations / possessed machines | 0 | – | N | – | P | W2 (and possibly W4 constructs): entity kind with agency and a controller of kind "spirit"; requires controller identity first | F-19, F-31 |
| Social groups / interest groups | D | R | P | P | P | machinery is data-derived (groups form from bases); bases list humanoid classes; extend via ruleset | `POLITICAL_MODEL` §3 |

## 5. Economy

| System | Basis | W1 | W2 | W3 | W4 | Reason | Ref |
|---|---|---|---|---|---|---|---|
| Ledger/goods model | D (ADR-0007) | R | R | R | R | goods, recipes, needs are data; magical coal, rune components, dragon products are goods | F-32 |
| Production / markets / labour | D | R | P | R | P | designs are goods/recipe driven; W2/W4 species with different labour or no wage labour need labour-regime data (design already treats unfree labour as law data) | `ECONOMY_MODEL` §6 |
| Public finance / tax | I (accrual only) | P | P | P | P | tax rules are hard-coded in Sim and limit duplicated in Api; machinery will suit all worlds once parametrized | F-09 |
| Non-monetary value (mana, knowledge, favour) | 0 | – | P | – | P | model as goods/stocks first; do not generalize the ledger (class C) | F-32 |
| Currency model | D | R | R | P | R | single currency in MVP, multi-currency designed; W3 may have non-currency exchange cultures → barter as market variant | `ECONOMY_MODEL` |

## 6. Politics, technology, supernatural, military

| System | Basis | W1 | W2 | W3 | W4 | Reason | Ref |
|---|---|---|---|---|---|---|---|
| Government / institutions / laws as data | D | R | R | R | R | labels are derived, not hard-coded; cult hierarchy, tribal councils, kingdoms are definitions | F-33 |
| Hidden offices / secret structures | 0 | – | N | – | P | needs per-viewer visibility (ADR-0018) | F-20 |
| Technology progression | D | P | P | P | P | tech tree is data in design; W2's knowledge-as-power couples tech with politics and access → knowledge domains and access rules unspecified; W3 cultural/linguistic transmission is not tech-tree shaped | `TECHNICAL_ARCHITECTURE` §3 |
| Religion/culture systems | D | R | P | P | P | doc reserves hooks only | `POLITICAL_MODEL` §9 |
| Magic / rune engineering | 0 | – | N | – | N | world-specific module (class C); no registration seam to host it | F-05, F-14 |
| Warfare | 0 | N | N | N | N | not designed beyond a module slot; W2/W4 add aerial/dragon/mythic forces | F-14 |
| Diplomacy | 0 | N | N | N | N | not designed in detail; neutral to worlds | — |
| Per-world AI | D | N | N | N | N | M1.D scripted controller not built; no issuer identity for AI; no per-ruleset profile selection | F-19, F-21 |

## 7. Multiplayer, save/load

| System | Basis | W1 | W2 | W3 | W4 | Reason | Ref |
|---|---|---|---|---|---|---|---|
| Authoritative host, command log, replay | I | R | R | R | R | world-independent | F-18 |
| Command validation and typed commands | I | R | R | R | R | closed hierarchy is a strength; world modules add commands | F-16 |
| Controller identity (human / AI / none) | I | P | P | P | P | AI cannot issue commands (`Issuer <= 0` rejected) | F-19 |
| World/ruleset identity, version validation between participants | 0 | N | N | N | N | absent in options, snapshot, log, hash; no handshake | F-22 |
| Viewer-scoped snapshots / fog of war | 0 | P | N | P | P | global snapshot; W1 can ship without; W2 is built on controlled knowledge | F-20 |
| Save/load container | D | N | N | N | N | not implemented; W1 needs it in M1.G | F-24 |
| Save identity (ruleset, packs, modules, versions) | D | N | N | N | N | header design lacks ruleset/module/pack-hash/sim-version fields and mismatch policy | F-24 |
| Save migration across ruleset versions | 0 | – | – | – | – | intentionally later; required before first expansion that edits existing data | roadmap P3 |
| Expansion compatibility in multiplayer lobby | 0 | N | N | N | N | depends on identity (F-22) + two-tier policy | architecture §5 |

## 8. Presentation

| System | Basis | W1 | W2 | W3 | W4 | Reason | Ref |
|---|---|---|---|---|---|---|---|
| Client/sim separation (Api only) | I | R | R | R | R | enforced by tests | F-26 |
| Visual profile (palette, light, atmosphere) | prototype on unmerged branch | P | P | P | P | data-only resource exists in `art/visual-foundation`; not in main client, no selection mechanism, W3/W4 need more than mood | F-28 |
| Asset catalogue keyed by content key + fallbacks | 0 | N | N | N | N | not designed; client uses `switch` on strings | F-27 |
| Architectural styles per culture/world | 0 | P | N | N | N | W3 needs culture-keyed variants, so catalogue lookup must accept identity keys | F-27 |
| Species/character models and animation sets | 0 | – | N | – | N | asset-production and rig pipeline, not sim | F-28 |
| UI theme per world | 0 | P | N | N | N | single static `Palette`; theme variants unplanned | F-27 |
| Camera/map presentation | I (2D `_Draw`) / prototype (3D rig) | P | P | P | P | M1 map is flat 2D by decision; 3D camera rig exists only in the prototype | F-28 |
| Shaders/materials with parameters | prototype | P | P | P | P | terrain/water shaders take profile values in the prototype; W4 may need an alternative shader set (allowed as pack content) | F-28 |

## 9. Content ecosystem

| System | Basis | W1 | W2 | W3 | W4 | Reason | Ref |
|---|---|---|---|---|---|---|---|
| Downloadable expansion packs | D | N | N | N | N | layering designed; no loader, no manifest, no identity | F-22, F-24 |
| Community content | D | – | – | – | – | data-only mods post-1.0; code mods out of scope; not a requirement for any world | ADR-0008 |
| Original-IP hygiene (W4) | 0 | – | – | – | N | process controls (lore bible, name provenance, lint) not yet defined | architecture §9 |

## 10. Summary count

Counting cells is not meaningful (many share one cause). The roots of almost every N/P above are five items:

1. No world/ruleset identity (F-22, F-23, F-24).
2. No ruleset/content boundary; content as constants in Sim (F-07–F-10, F-25).
3. Controller identity and viewer scoping missing in the Api (F-19, F-20).
4. No scheduler/system registry, so worlds cannot add mechanisms (F-05, F-14).
5. Population schema undecided for identity dimensions and species (F-30, F-31).

Items 1–3 are cheap now and expensive after M1; item 4 is a design-now/build-later; item 5 is a decision-before-M2. Everything else is ordinary future work or deliberately class C.
