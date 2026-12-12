# Multi-World Architecture Audit

Status: audit of the repository as of branch `feat/m1b-world-and-client` @ `15348b7` (2026-12-12). Companion documents: [MULTI_WORLD_ARCHITECTURE](MULTI_WORLD_ARCHITECTURE.md) (target), [EXPANSION_COMPATIBILITY_MATRIX](EXPANSION_COMPATIBILITY_MATRIX.md), [MULTI_WORLD_ROADMAP](MULTI_WORLD_ROADMAP.md), ADR proposals 0016–0018.

**Question audited:** can the *actual* repository host The Eons of Nations and its future settings (including *The Rise of Nexara*, formerly *Beyond the Walls*, and *Return of the Wild*) as separate content and rule sets on one simulation platform, without rewriting the simulation engine?

**Short answer:** the *kernel* is world-agnostic and well defended; the *simulation above it is almost empty*, so nothing is yet locked in against multi-world — but the seams that make multi-world possible (world identity, a content/ruleset boundary, controller identity, per-viewer snapshots) do not exist, and the next M1 milestones (M1.C economy, M1.G save/load) are exactly where they would be forgotten and become expensive. No rewrite is needed. Five small, early changes are.

## 1. Method and evidence legend

Inspected: all source under `src/`, `client/`, `tests/`, `tools/`, `.github/`; every ADR (0001–0015); all design documents; M1 plan/workstreams/reports; all local and remote branches (`main`, `feat/m1b-world-and-client` = HEAD, `art/visual-foundation`, `docs/m1-reconcile`, older M0/M1.A1 branches). Ran `dotnet test Imperium.sln -c Release` on HEAD: **1160 tests, 0 failures** (Core 278, Sim 468, Architecture 356, Host 35, Client logic 23). The Godot client was **not** built or run in this audit (no Godot binary used); client findings come from source reading. The `art/visual-foundation` prototype was read as source, its screenshots were not reviewed.

Every claim carries one of three evidence tags:

| Tag | Meaning |
|---|---|
| **[IMPL]** | exists in code on HEAD; file reference given |
| **[DOC]** | described in an accepted ADR or design document, not in code |
| **[ASSUME]** | neither; my inference or an open question |

Classification (per the brief): **A** must support now · **B** design for later · **C** do not generalize.

## 2. What actually exists (current capabilities)

The simulation is deliberately tiny. This matters for every readiness judgement.

| Layer | What is implemented [IMPL] |
|---|---|
| `Imperium.Core` | Fixed-point `Fixed`/`Money`/`Quantity`, `Apportion`, SplitMix64 `Rng.Derive(seed, systemId, tick, partition)` (`Rng.cs:17`), typed `Id<T>` + `Table<T,Row>`, `EventBus`, `StateHasher`, 12×30 `GameDate`, `Frequency` tiers. No game content, no world assumption. |
| `Imperium.Sim` | One system: daily tax accrual into country treasuries (`Simulation.cs:117-122`). One command: `SetTaxRateCommand`. Deterministic world generator (48×32 cell grid → 24 provinces → 4 countries → 14 settlements → deposits) and `WorldValidator`. State = `Country` table only; provinces/settlements/goods are immutable `WorldInfo` (`WorldInfo.cs`). |
| `Imperium.Api` | Plain records: `Command`/`SetTaxRate`, `Reject`, `CommandResult`, `WorldSnapshot` (+ map/province/settlement/good views), `ISimHost`, `NewWorldOptions(Seed, CountryCount, Players)`. |
| `Imperium.Host` | In-process authoritative host: validate at submit and again at apply, request ids, command log, snapshot build. Single-threaded, synchronous. |
| `Imperium.Headless` | CLI runner for host + hash output. |
| `client/Imperium.Client` | Godot shell: menu, `_Draw`-based province map, inspect panel, `HostBridge`, speed control. Reads only `Imperium.Api` (enforced). |
| Tests/CI | Layering and API-purity tests, banned-API analyzers (no float/`DateTime`/`System.Random` in Sim), 3-OS determinism comparison, mutation harness, Godot smoke job. |

**Not implemented [IMPL absent]:** economy beyond tax accrual, population, companies, markets, scheduler/`ISimSystem`, policy/stats views, modifiers, content loader, JSON schemas, persistence/save container, scripted AI controller, networking, technology, religion/culture, warfare, diplomacy, scenarios, presentation profiles in the main client.

Consequence: **there is no world-specific *behaviour* to unpick yet**, only world-specific *data and constants* (goods, terrain, names, limits) and *contract shapes*. That is the best moment to fix seams — and also means readiness scores below measure *foundations*, not capability.

## 3. Findings by area

IDs `F-nn` are referenced from the matrix, roadmap and ADRs.

### A. Core simulation

| ID | Finding | Evidence | Class |
|---|---|---|---|
| F-01 | **Kernel is world-agnostic.** Numerics, RNG, ids, tables, events, hashing contain no notion of humans, countries, goods, or a historical period. This is the strongest asset: it is enforced by tests and analyzers and is the part that is genuinely expensive to change. | `src/Imperium.Core/**`; `LayeringTests.cs` (`Sim_ReferencesOnlyCoreAndTheBaseClassLibrary`), `BannedSymbols.Simulation.txt` | keep (A, done) |
| F-02 | **Layering is enforced**, including "no Godot/network in Sim/Api" and "Client never references Sim". This is what makes presentation swappable. | `LayeringTests.cs:56-125`, `ArchitectureBoundaryTests.cs` | keep (A, done) |
| F-03 | **Calendar fixed at 12×30 in Core and `StartDate = Year 1` in Sim.** Frequency tiers are defined on it. Different *names*/eras are presentation; a different *structure* would touch tiers. Acceptable. | `GameDate.cs:9-12`, `Frequency.cs`, `Simulation.cs:21` | C (do not generalize); start date → ruleset parameter (A, trivial) |
| F-04 | **RNG system ids are numeric constants in one static class and "part of the save and replay format".** Expansion modules cannot allocate ids without editing that file; collisions would silently correlate streams. | `SystemIds.cs:6-7`; ADR-0014 §5 | B → needs a rule before the second module (derive from stable module key, collision test) |
| F-05 | **No scheduler / system registry.** `RunTick` is a hand-written sequence (commands → tax accrual → tick++). ADR-0003/TECHNICAL_ARCHITECTURE §5 describe `ISimSystem` + phases, but nothing implements it. Whether a world can enable/disable/replace a system is therefore undecided in code. | `Simulation.cs:109-128` vs `TECHNICAL_ARCHITECTURE.md` §5; `M1_IMPLEMENTATION_PLAN.md` M1.A lists `Scheduler` that is absent | B (design now, build with the first system that is world-optional) |
| F-06 | **Country row is world-1-shaped but minimal:** `Name`, `Controller`, `TaxBasisPoints`, `TaxBase`, `Treasury`. "Country" is a hard-coded entity kind; "tax" is hard-coded rule. Fine for M1; the risk is copying the pattern for every M1.C/M1.D concept. | `CountryTypes.cs:7-14` | C for the entity kind "state-like polity"; the *rules* on it must stay behind the ruleset seam (see F-08) |

### B. World model and content definitions

| ID | Finding | Evidence | Class |
|---|---|---|---|
| F-07 | **Content is C# static state inside `Imperium.Sim`.** Goods are `public const int Grain = 1…` plus `Goods.All`; terrains are `WorldGenerator.Terrains`; terrain→deposit tables, name syllables, settlement kinds ("city"/"town"/"village") and populations are literals inside the generator. | `World/Goods.cs:8-27`, `WorldGenerator.cs:24-38,96-97`, `WorldValidator.cs:68` | **A** — the M1 plan says tables are "shaped like future JSON definitions", but the *consumers* (generator, soon economy systems) bind to the constants, not to definitions. Every M1.C system will copy `Goods.Grain`. |
| F-08 | **No `Ruleset`/content object is passed to the simulation.** `Simulation.Create(WorldParams(Seed, CountryCount, Players))` is the whole world definition. Generator and rules are `static`. A second world cannot be supplied without editing Sim. | `Simulation.cs:42-73`, `WorldParams.cs:6` | **A** |
| F-09 | **Rule parameters live as constants in two assemblies.** `MaxTaxBasisPoints = 4000` is in `Simulation` *and* `Api.Limits` (duplicated by hand); `InitialTaxBasisPoints`, start date, tax base range are literals. A world with different limits needs two edits and the API leaks a sim rule. | `Simulation.cs:19-21,67-68`; `Commands.cs:9-12` | A (parameters from ruleset; API exposes them via snapshot, not constants) |
| F-10 | **Display strings are produced in Sim.** `"Country N"`, good names (`"Grain"`), generated settlement/province names, kinds. ADR-0012 states "No user-visible string exists in `Sim`"; the code contradicts it. For multiple worlds, names must come from culture/world-specific generators and localized resources. | `Simulation.cs:64`, `Goods.cs`, `WorldGenerator.cs:29-30,367`, `GoodView.Name` in `Snapshots`/`World.cs` | A for goods/country labels (key + loc), B for generated proper names (name generators in data) |
| F-11 | **Terrain/kind/deposit are open-ish strings in the API ("content key such as plains"), which is good**, but their *vocabulary* is validated against a closed C# list. `ProvinceView.Coastal/HasRiver/Deposits` are first-world geography concepts baked into the view shape. | `World.cs` (`ProvinceView`), `WorldValidator.cs:68` | B — keys are the right instinct; do not add generic property bags yet |
| F-12 | **Map = single planar grid of cells, province graph derived from it.** The sim-facing structure should be the province graph (`Neighbours`), with cells as presentation. Today both are in `WorldInfo`; nothing in Sim logic yet depends on cells beyond the hash and validator. A crater under a dome, an outside world, vertical air traffic (flying ships) or Earth hex maps are *topology* variations. | `WorldInfo.cs:25-35`, `WorldGenerator.cs:15-22` | B; **C** for generalized topology now. Guard: keep economy/war logic on the province graph, never on cells. |
| F-13 | **Scenarios/start conditions: absent.** `WorldGenerator.Generate(seed, countryCount)` is the only start. The docs define scenario = map + initial-state generator + era pack + rule options [DOC: `WORLD_MODEL.md` §12] — a good shape that has no code anchor. | `WorldGenerator.cs:44` | B |

### C. Systems and extensibility

| ID | Finding | Evidence | Class |
|---|---|---|---|
| F-14 | **Module layer table is a closed list** (L0–L7: Population, Production, Religion, Technology…). Magic, spirit-possessed machines, species physiology, rune engineering are not representable as "a module added by a world" in the written architecture; they would be edits to the central tick. Design says "no fake systems", which is right; it does not say how a world *adds* a real one. | `TECHNICAL_ARCHITECTURE.md` §3, §5; F-05 | B — define the *registration seam* (system key → factory, enabled by ruleset), not a plugin framework |
| F-15 | **"Era pack" ≠ "world".** Docs treat variation as era packs selecting tech baseline, goods, buildings, institutions, needs, events [DOC `WORLD_MODEL.md` §12]. That covers World One across time. Worlds Two–Four also change *mechanisms* (non-material actors, species needs, identity dimensions), which no document assigns to any owner. A missing concept: a ruleset that selects *systems* as well as data. | `WORLD_MODEL.md` §12; `GAME_DESIGN_DOCUMENT.md` "era-fluid play" | A (as a vocabulary/ADR decision — ADR-0017), implementation B |
| F-16 | **Command surface is a closed typed hierarchy translated in three places** (`Api.Command` → `Host.Translate` → `Sim.SimCommand`, `SimReject`→`Reject` mapping, `Validate`+`Apply` switches). Safe and testable; adding a command touches ~6 sites. | `Commands.cs`, `SimHost.cs:85-98`, `Simulation.cs:90-107,149-158` | **C** — typed closed commands are a feature (validation, replay, AI parity). Do not replace with open payloads. Revisit only if per-world command counts hurt. |
| F-17 | **Docs' modifier model `(scope, parameter id, op, value, source, expiry)` is the right mechanism for rune tech, magic buffs, species traits** — as data on top of ordinary systems. | `TECHNICAL_ARCHITECTURE.md` §3 | B, [DOC only] |

### D. Multiplayer and AI

| ID | Finding | Evidence | Class |
|---|---|---|---|
| F-18 | **Human and scripted entities share the command path** (`ISimHost.Submit`), validated twice, applied in Input phase, logged; `seed + log ⇒ hash` is tested. This is the correct multiplayer-first spine and is world-independent. | `SimHost.cs:44-77`, `HeadlessRunnerTests`, `SimHostTests` | keep (A, done) |
| F-19 | **AI has no identity in the command path.** `PlayerId` 0 = "no player (AI-controlled)" (`Ids.cs`), yet `Validate` rejects `Issuer <= 0` and requires `Controller == Issuer`. A country with `Controller = 0` can therefore never be commanded by *anyone*, including AI. M1.D's "ScriptedController in Host issuing the same command" has no legal issuer. Treat "uncontrolled" and "AI-controlled" as different states with different controller ids. | `Ids.cs:3`, `Simulation.cs:65,99` | **A** — it changes `Command.Issuer` semantics and the log format |
| F-20 | **Snapshot is global: `ISimHost.Snapshot` has no viewer.** ADR-0015 itself rejects lockstep because of hidden-information leaks, yet the contract returns the same full world to every consumer. Fog of war is standard in grand strategy; *The Rise of Nexara* (formerly *Beyond the Walls*) is built on controlled knowledge ("secretive cult", knowledge as power). Retrofitting a viewer parameter later breaks Api, Host, Client and every test. | `Api/SimHost.cs:14`, `Snapshots.cs` | **A** (signature only; M1 may return the same data for every viewer) |
| F-21 | **Per-world AI behaviour is naturally outside Sim** (a controller reading snapshots and submitting commands) and therefore cannot bypass rules. Good. What is missing is *selection*: nothing says a ruleset names its AI profile(s). | `M1_IMPLEMENTATION_PLAN.md` M1.D [DOC] | B |
| F-22 | **No world/content identity anywhere in the multiplayer contract.** `NewWorldOptions` has seed, country count, players — no ruleset, content version, sim version, enabled modules. `WorldSnapshot` carries no identity; `LoggedCommand`/command log carries none; there is no join handshake. TECHNICAL_ARCHITECTURE §10 promises `seed + content version + command log` — the *content version* is not in the code. | `Api/SimHost.cs:7`, `Snapshots.cs:9-20`, `Host/SimHost.cs:11-13`; `TECHNICAL_ARCHITECTURE.md` §10 | **A** (top finding — ADR-0016) |
| F-23 | **State hash does not cover content or ruleset.** `HashWorld` mixes the map, provinces and settlements, but **not `world.Goods`** (only deposit good ids) nor any ruleset/parameter identity. Two hosts with different goods tables (or different tax cap) and the same seed produce the same hash today, so a desync-by-content cannot be detected by the very mechanism ADR-0015 relies on. Hash version 1 is "frozen" (ADR-0014) but M1 golden hashes explicitly do not exist yet (ADR-0014 §6) — the window to include a manifest hash is open now and closes at M1.H. | `Simulation.cs:160-195`, ADR-0014 §4,§6 | **A** |

### E. Save/load and compatibility

| ID | Finding | Evidence | Class |
|---|---|---|---|
| F-24 | **No persistence exists**; ADR-0009 is a design. It already lists "game version, content-schema version, mod list, seed" in the header and a content-key table [DOC] — strong. Missing from the header design: **ruleset id+version, enabled module keys, per-pack content hash, sim version, hash/RNG version (ADR-0014 mentions the last two), world-options hash**, and the policy for a mismatch. M1.G is the milestone that freezes the format. | `ADR-0009`; `M1_IMPLEMENTATION_PLAN.md` M1.G | **A** (header fields and mismatch policy), B (migrations) |
| F-25 | **Id stability across content change is designed** (string keys → dense ids; keys stored in the save) [DOC ADR-0005/0009] but **not implemented**: M1 goods are `int` constants and ids appear raw in the snapshot (`GoodId(int)`), in deposits and in the hash. Without interning-by-key at the Sim boundary the first content edit renumbers ids. | `Goods.cs`, `Snapshots`/`World.cs`, `Simulation.cs:176-182` | A (part of ADR-0017: resolve keys → dense ids per ruleset load) |

### F. Presentation and art direction

| ID | Finding | Evidence | Class |
|---|---|---|---|
| F-26 | **The client/sim boundary is the right one for multiple looks** (client sees only `Imperium.Api`, never `Sim`; enforced). Visual identity is therefore free to vary per world as long as the snapshot carries *content keys*, not visual hints. | `ADR-0011`, `LayeringTests` | keep |
| F-27 | **Visual choices are static C# in the client.** `Palette` is a static class (owner colours, parchment, terrain tints keyed by the strings "plains", "hills"…); `MapCanvas` branches on `s.Kind == "city"`. No notion of an active presentation profile, asset catalogue keyed by content key, or UI theme per world. | `Palette.cs`, `MapCanvas.cs:242,247,263`, `InspectPanel.cs:101` | B (introduce a `PresentationProfile` lookup when the second profile is built; avoid new `switch (key)` sites meanwhile) |
| F-28 | **`art/visual-foundation` (unmerged) has a data-only `VisualProfile` resource** (palette, sun, sky, fog, post, architecture colour arrays) and two `.tres` instances — `historical` and `beyond_the_walls_probe` — rendered from the same scene. This is concrete evidence that *mood* can be swapped by data. It covers palette/light/atmosphere only; **geometry, architecture styles, species/character models, animation sets, UI theme and audio are not covered** ("Geometry comes from asset libraries, not from this resource", `VisualProfile.cs` doc comment) and no asset-library mechanism exists. The prototype is deliberately outside `Imperium.sln` and "not part of M1". | `git show art/visual-foundation:client/prototypes/historical-diorama/VisualProfile.cs`, `profiles/*.tres`, `README.md` | B — adopt `VisualProfile` as the *first layer* of a presentation pack; do not claim it proves W3/W4 |
| F-29 | **Localization is designed (keys + typed args, `.po`)** but the code path is not there; Sim/Api currently return English strings (F-10). Multi-world makes this more acute: each world has its own vocabulary and name languages. | `ADR-0012` vs F-10 | A (stop adding Sim strings), B (loc pipeline) |

### G. Cross-cutting: design documents carry single-world assumptions

| ID | Finding | Evidence | Class |
|---|---|---|---|
| F-30 | **Population identity is a fixed pair `culture: CultureId, religion: ReligionId`.** World Three requires ancestry, language, culture, religion, institutions and political identity as distinct, interacting dimensions. Nothing is built (M1 population is one `int` per settlement and 3 classes later), so this is a *schema decision* not a refactor — but it must be taken before the M2 cohort tables and the save sections exist. | `WORLD_MODEL.md` §8.1 | A (decision: identity = declared dimensions), B (implementation) |
| F-31 | **"Human" is implicit.** Needs per era pack, `Person.sex-as-biological-for-lineage`, "births/deaths driven by food satisfaction", cohorts with age bands. Species with different physiology, non-biological populations (spirit-inhabited machines) or species that do not eat grain cannot be expressed unless *needs, lifecycle and reproduction are properties of a population kind defined by the ruleset*. | `WORLD_MODEL.md` §8; `POLITICAL_MODEL.md` §8; `M1_IMPLEMENTATION_PLAN.md` §1 | B for species; **C** for generic "agent" abstraction. Constraint to apply now: population *classes/kinds* come from the ruleset (3 entries in M1), never an enum. |
| F-32 | **Single unit of account and ledger** (ADR-0007). Multi-currency is "designed in". Non-monetary value (mana, knowledge, favour) is not addressed. | `ECONOMY_MODEL.md` §1; ADR-0007 | C — model non-monetary resources as goods/stocks first; do not generalize the ledger. |
| F-33 | **Institutions/government are explicitly emergent and label-derived** ("monarchy… are derived labels") and laws are data (`LawDef`) compiled into policy tables — compatible with cult-run, tribal, or reptilian polities. | `WORLD_MODEL.md` §5; `POLITICAL_MODEL.md` §4,§5 | keep [DOC] |

## 4. Hardcoded-assumption inventory (code, HEAD)

| Assumption | Where | Why it matters for other worlds |
|---|---|---|
| Six raw and six made goods named grain/fish/wood/stone/ore/wool/bread/cloth/iron/tools/furniture/wine, as `const int` | `Goods.cs` | Dragon fauna, magical coal, spirit-iron are different content; ids tied to C# position |
| Terrains `plains/hills/forest/mountains/steppe` + deposit-by-terrain table | `WorldGenerator.cs:24-38` | Crater, dome-edge, reef, underground need different geography rules |
| Settlement kinds city/town/village with population ranges | `WorldGenerator.cs:96-97` | Hives, nests, floating docks, forts |
| Name syllables `Ald/Bren…mark/wick…` (pseudo-Germanic) | `WorldGenerator.cs:29-30` | Each world/culture needs its own phonology; World Four must be IP-original |
| `"Country N"` country naming; countries = the only polity kind | `Simulation.cs:64` | Cults, tribes, hives as polity kinds |
| Fixed 48×32 grid, 6×4 site lattice, snake-order country dealing | `WorldGenerator.cs:15-22` | Alternative geographies/topologies |
| Tax cap 4000 bp (twice), initial rate 1000 bp, tax base 1000–1999 | `Simulation.cs:19-20,67-68`, `Commands.cs:11` | Rule parameters, should be ruleset data |
| Calendar 12×30 and start year 1 | `GameDate.cs`, `Simulation.cs:21` | Acceptable (C) |
| Player controller model: positive `PlayerId`, `0` = AI | `Ids.cs`, `Simulation.cs:65,99` | F-19 |
| `HostBridge.Player = new(1)` | `HostBridge.cs:25` | Single-player placeholder, fine for M1 |

## 5. Risks of future expansion (summary; ranked list in the final report)

1. Silent incompatibility: no identity in snapshot/log/hash/save → host and participants (or save and build) can disagree about *content* undetectably (F-22, F-23, F-24).
2. Content consts hardening inside M1.C systems (F-07, F-08, F-25) — the cost grows with each system written.
3. Save format frozen at M1.G without ruleset/module/content fields (F-24).
4. Information leak and API break for any fog-of-war/secret-knowledge design (F-20).
5. AI/scripted controllers improvised around the missing identity (F-19).
6. Population identity schema chosen too narrowly before M2 (F-30, F-31).
7. No way for a world to add or drop a system without editing the central tick (F-05, F-14, F-15).
8. Presentation hard-wired in static C# in the client (F-27) — mild now, grows with UI work.
9. Rule-parameter duplication across Api/Sim (F-09); string literals in Sim vs ADR-0012 (F-10).
10. Topology assumption leaking from cells into logic (F-12).

## 6. Readiness assessment

**What the score measures:** *retrofit-risk-adjusted foundation coverage* — for ten foundations, how complete the **implemented and test-enforced** state is (0 = absent, 1 = design/docs only or partial constants, 2 = partial implementation, 3 = implemented, 4 = implemented and enforced by tests/CI), weighted by how expensive the foundation is to add after the first playable release. It does **not** measure feature completeness, art, or content volume. Documentation-only designs score at most 1.

| Foundation | Weight | Score 0–4 | Points | Basis |
|---|---|---|---|---|
| Determinism kernel (numerics, RNG, ids, hash) | 10 | 4 | 40/40 | F-01 |
| Layering and engine independence | 8 | 4 | 32/32 | F-02 |
| Validated command path (human = AI = replay) | 12 | 3 | 36/48 | F-18; minus F-19 |
| World/ruleset identity and compatibility validation | 15 | 0 | 0/60 | F-22, F-23 |
| Content/rules separation (Sim consumes a ruleset, ids by key) | 15 | 1 | 15/60 | F-07–F-10, F-25 |
| Save/load identity and versioning | 10 | 1 | 10/40 | F-24 (design only) |
| System composability (world selects mechanisms) | 8 | 1 | 8/32 | F-05, F-14, F-15 |
| Population/identity model extensibility | 8 | 1 | 8/32 | F-30, F-31 (design only) |
| Presentation separability (profiles, assets, theme) | 8 | 2 | 16/32 | F-26–F-28 |
| API extensibility and visibility (viewer, snapshot growth policy) | 6 | 1 | 6/24 | F-20, F-11 |
| **Total** | **100** | | **171/400 = 43 % (4.3 / 10)** | |

Reading: the 43 % is *not* "the game is 43 % ready for expansions". It says: the two foundations that cost the most to retrofit (identity/compatibility and content boundary) are essentially absent, while the kernel is excellent. With the five changes listed in the final report (all small, none implemented here) the same method projects to roughly **280/400 = 70 %** before any expansion feature exists — i.e. the remaining gap would be *design-for-later* work, not retrofit risk.

**Is the architecture ready? No. Is it on a path that does not need a rewrite? Yes.** The reasons it is not ready are all absences, not wrong turns; the one place where a *wrong* turn exists is F-19/F-20 (controller identity and global snapshot), and the one place where a wrong turn is about to be *repeated at scale* is F-07 (content constants in systems).

## 7. What this audit did not verify

- Godot client was not built or run; client conclusions are from source.
- `art/visual-foundation` screenshots and performance numbers were not reviewed; only source and `.tres`.
- Nothing about performance at scale (the DeterminismProbe is a synthetic scenario, not the future economy).
- No legal review of "original IP" for World Four; this is a content-process matter (see architecture doc §9).
- `main` and the other branches were checked for relevant differences only; M0.1 code was not re-audited (its independent audit exists: `docs/implementation/M0.1_INDEPENDENT_AUDIT.md`).
