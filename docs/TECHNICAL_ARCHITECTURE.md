# Technical Architecture

Status: Draft v1, amended 2026-12-12 for ADR-0014/0015 (authoritative host, client under `client/`). Companion documents: SIMULATION_DESIGN, WORLD_MODEL, ECONOMY_MODEL, POLITICAL_MODEL, ADRs in `ARCHITECTURE_DECISIONS/`.

## 1. Principles

1. **The simulation is a library, not a game object.** It runs without an engine, without a window, in tests and in batch mode.
2. **One-way data flow to presentation.** Client → commands → simulation. Simulation → snapshots/events → client. The renderer never computes economy or politics.
3. **Deterministic by construction.** Same content + seed + command log ⇒ same state hash, on every supported OS and CPU.
4. **Data-driven.** Goods, buildings, technologies, laws, institutions, events, eras live in data files. Code defines *mechanisms*, data defines *content*.
5. **Few assemblies, strict layering.** Modules are namespaces inside a small number of assemblies; layers are enforced by tests, not by dozens of projects.
6. **Aggregate first, detail on demand.** Level-of-detail (LOD) applies to *simulation*, not just rendering.
7. **No fake systems.** A system exists in the build only if it actually simulates something and has tests. Unimplemented concepts are absent, not stubbed.

## 2. Solution layout

```
Imperium.sln
src/
  Imperium.Core/          // foundation: no dependencies
  Imperium.Sim/           // all simulation modules (namespaces), depends on Core
  Imperium.Content/       // definition schemas, loaders, validation, mod merge. Depends on Core
  Imperium.Persistence/   // save container, migrations, snapshot I/O. Depends on Core (+ Sim state types via interfaces)
  Imperium.Api/           // client-facing contract: commands, view-model snapshots, event feed. Depends on Core
  Imperium.Host/          // simulation host: owns sim thread, scheduler, snapshot publisher. Depends on Sim, Api, Content, Persistence
  Imperium.Headless/      // CLI: run N years, metrics, determinism check, balance sweeps. Depends on Host
client/
  Imperium.Client/        // Godot .NET project (scenes, UI, renderer); outside src/ and Imperium.sln. Depends on Api + Host (to launch the in-process host). NOT on Sim
tests/
  Imperium.Core.Tests/
  Imperium.Sim.Tests/          // unit + invariant + property tests
  Imperium.Sim.Scenarios/      // multi-year scenario/regression tests with golden metrics
  Imperium.Architecture.Tests/ // dependency-rule enforcement, determinism hash tests
content/
  base/                    // base game definitions (JSON), localization sources
tools/
  mapbake/                 // offline map data pipeline (Earth/proc maps → map file)
```

Six shipped assemblies plus the Godot client project are enough. **Per-module assemblies are deliberately not created**; if a module later needs build isolation, it can be split along existing namespace boundaries because the architecture tests already enforce them.

### Assembly dependency rules (enforced by `Imperium.Architecture.Tests`)

```
Client ──► Api ◄── Host ──► Sim ──► Core
                      │       ▲
                      ├──► Content ──► Core
                      └──► Persistence ──► Core
```
- `Sim` never references `Host`, `Client`, `Api`, `Persistence`, Godot or any I/O API.
- `Client` never references `Sim`; no Godot reference exists anywhere under `src/`.
- `Host` is authoritative: all state changes enter as validated `Command`s (ADR-0015). `Content` and `Persistence` are not created until needed (M1 ships `Host` with built-in persistence and C# content tables; see `implementation/M1_IMPLEMENTATION_PLAN.md` §3).
- `Api` contains only plain data types (records/structs) and interfaces.

## 3. Layered module model inside `Imperium.Sim`

Conceptual "engines" from the brief become **modules** (namespaces + a state class + a system class). Modules sit in layers. A module may depend on **lower layers only**. Same-layer dependencies are forbidden (communicate via events or the scheduler order).

| Layer | Modules | Owns (state) |
|---|---|---|
| L0 Kernel (in `Core`) | Ids, Fixed-point numerics, RNG, Calendar, Scheduler primitives, Event bus, Ledger primitives, Modifier primitives | none (types only) |
| L1 World | World, Geography, Settlements (identity/placement) | hex grid, provinces, regions, terrain, rivers, settlement registry |
| L2 Demography & Resources | Population, Resource | cohorts, natural deposits, fertility, climate |
| L3 Real economy | Production, Enterprise, Market, Trade, Logistics, Labor, Consumption | goods stocks, enterprises, prices, trade flows, employment |
| L4 Public finance | Tax, Treasury, Budget, Debt, Monetary | accounts, budgets, debt instruments, currencies |
| L5 Society & State | Society (interest groups), Government, Law, Administration, RegionalGovernance, Dynasty | groups, offices, laws, institutions, families |
| L6 External & long-term | Diplomacy, Warfare, Technology, Religion | relations, armies, tech progress, faiths |
| L7 Integration | City (detailed urban layer), Chronicle (history log), Objectives | city plans, chronicle, goals |

### The dependency paradox and how it is solved

Reality is cyclic (taxes affect production, production affects tax revenue, politics shapes both). Code must stay acyclic. The rule:

- **Upward data (facts):** Lower layers publish *facts* — aggregates and statistics — into read-only **Stats views** (`IEconomyStats`, `IPopulationStats`). Higher layers read them.
- **Downward data (policy):** Higher layers publish *effective policy parameters* into read-only **Policy views** (`ITaxPolicyView`, `ITradePolicyView`, `ILaborPolicyView`…), whose *interfaces are defined in lower layers or Core* and implemented by upper layers. Lower layers read them.
- The values are **compiled once per period** ("policy compilation" in the Law/Government modules) into dense tables indexed by region/province/state. Lower layers never evaluate laws or political rules; they read numbers.

Example: `Production` (L3) reads `ILaborPolicyView.MaxWorkHours(region)` and `IModifierView.Productivity(enterprise)`; the `Law` module (L5) implements `ILaborPolicyView`. `Law` reads `IEconomyStats.UnemploymentRate(region)` published by `Labor` (L3). No cycle in assembly or namespace dependencies; the cycle exists only in *data over time*, which is exactly the point.

### Modifiers and effective parameters

Cross-cutting effects (tech, laws, events, institutions, terrain, buildings) are expressed as **modifiers**: `(target scope, parameter id, operation (add/mul), value, source id, expiry)`. Modifiers are collected into **resolved parameter tables** (dense arrays) at defined recompute points (on change, on era step, monthly). Hot loops read the resolved values; they never walk modifier lists. Every number shown in the UI can show its modifier breakdown by querying the same table builder in "explain" mode.

## 4. Identity and storage

(See ADR-0005 for rationale.)

- **Runtime entities** use *typed IDs*: `readonly record struct ProvinceId(int Value)`, `StateId`, `SettlementId`, `EnterpriseId`, `CohortId`, `GroupId`, `PersonId`, `DynastyId`, `LawId`… one type per kind, preventing mix-ups at compile time.
- IDs are **dense, monotonically allocated, and never reused** within a save. Storage per kind is a `Table<T>` of struct rows indexed by ID with a free-flag and an "alive" bitset; removed rows are tombstoned and compacted at defined points with a remap pass (or kept if cheap). Because IDs are never reused, stale references are detectable and the chronicle can safely reference dead entities.
- **Content definitions** (goods, techs, buildings, laws, …) are identified by stable, human-readable string keys (`"good.iron_ore"`) in data files and interned at load into dense `int` `DefId<T>` handles. Saves store the string keys in a header table so reordering content between versions or mods cannot corrupt saves.
- **Hex coordinates**: axial `(q, r)` stored as packed `int`; hex index into chunked arrays. Hex → province, province → region, province → owner state are **dense int arrays**, never object pointers.
- **Persons** (rulers, heirs, governors, notable figures) are individual entities. **Populations are not**; they are cohorts (see WORLD_MODEL).

## 5. State, systems and the tick

(Details in SIMULATION_DESIGN.)

- `SimState` is the **single source of truth**: a plain object graph of tables and arrays, no behaviors. Everything saved is in `SimState`; everything not in it is derived and rebuildable (caches, indices, resolved parameters).
- `ISimSystem` implementations contain behavior. A system declares: name, layer, frequency tier, read set, write set, `Update(ctx, dt)`.
- The **Scheduler** executes systems in a fixed, documented order per tier per tick, in *phases*: `Input → Policy → Production/Demography → Market → Finance → Politics → External → Post`. Within a phase, parallelizable systems partition their work and write via per-partition delta buffers that are merged in ID order (deterministic).
- **Commands** from the player or AI are the only external mutators between ticks. They are validated and applied at the start of the tick in a defined order. AI decisions use the same command path (so AI and player are subject to identical rules, and replays work).
- **Events** are plain structs published on typed channels during a tick and delivered at phase boundaries in publication order. Used for decoupling (e.g., `WarDeclared`, `EnterpriseBankrupt`, `LawEnacted`), for the chronicle, for the UI notification feed, and for triggering content events.

## 6. Communication patterns (decoupling without chaos)

| Need | Mechanism | Example |
|---|---|---|
| Read what is, right now | Direct read of lower-layer state through a read-only interface | Tax module reads wages from Labor stats |
| Lower layer must obey upper-layer rule | Policy/Modifier views (compiled tables) | Market reads tariff table |
| Something happened | Event on typed channel | `EnterpriseBankrupt` → Labor, Society, Chronicle react |
| Ask another module to change something | Internal **command** (same type as external commands) queued for next application point | Government orders `NationalizeEnterprise` |
| UI needs data | Snapshot / view-model query via Api | Province panel |
| Content-defined reactions | Condition/Effect interpreter (data) | "If famine in province then event X" |

Forbidden: module A holding a reference to module B's *concrete* class at the same or higher layer; reflection-based "service locator" calls; events carrying mutable references.

## 7. Data-driven content and modding

(ADR-0008.)

- Definitions are JSON files validated against JSON Schemas in CI. Loader produces immutable `Def` tables.
- **Conditions and effects** are small, typed expression trees in data (e.g., `{ "all": [ { "stat": "unemployment", ">": 0.15 }, … ] }`) executed by a deterministic interpreter inside the sim. This is *not* a general scripting language.
- **Mod layering**: base → DLC/era packs → mods, with explicit replace/merge/patch semantics and conflict reporting. Mods can add goods, buildings, laws, techs, events, maps and localization. Code-level mods (scripting) are **out of scope** until the simulation API stabilizes; if added, the likely route is a sandboxed deterministic scripting layer (e.g., Lua via a managed interpreter) with strict budget limits. This is flagged as a risk, not a promise.
- Content packs carry their own version and declare compatibility with a **content schema version**.

## 8. Persistence

(ADR-0009.)

- A save = container file: header (game version, content schema version, mod list, seed, calendar, thumbnail), table of *content keys*, then **one binary section per module** with an explicit section version, compressed (zstd or Brotli) and checksummed.
- Each module implements `ISaveSection { int Version; Write(BinaryWriter); Read(BinaryReader, int version); }` with explicit field-by-field serialization of column arrays. No reflection-based graph serialization.
- **Migrations** are per-section functions `vN → vN+1`. A migration test with a fixture save per released version is mandatory in CI.
- **Autosave** while the sim runs is done by snapshotting at a tick boundary (copy-on-write for large arrays or short pause), then writing on a background thread.
- Derived data is rebuilt after load by a `Rebuild()` phase; a debug option verifies that `rebuilt == saved-derived`.
- `Imperium.Headless` can export a save to a JSON debug dump for diffing.

## 9. Presentation architecture (Godot client)

(ADR-0011.)

- **Sim host thread** runs ticks at the requested game speed, independent of frame rate.
- After each tick (or each N ticks at high speeds) the host publishes an **immutable snapshot** of "view data" the client subscribed to (map layers as packed arrays, selected-entity panels, top-bar stats, event feed). Double buffering; the client picks the latest snapshot on the main thread.
- The client sends `Command`s (pause, speed, set policy, build, declare war, …) through a thread-safe queue. Commands carry a client-side request ID; results come back through the event feed.
- **Map rendering**: the world is a single large quad (or a few chunk quads) whose fragment shader reads **data textures**: hex-ID / province-ID texture, terrain texture, overlay value textures (RGBA32F/R16 packed), border distance field. Changing an overlay = uploading a texture; selecting a province = a uniform. This keeps draw calls constant regardless of map size, avoids per-hex nodes, and works on every GPU backend. Optional 3D terrain (heightmap mesh) is a later quality tier on top of the same data textures.
- **UI**: Godot Control scenes, a house `Theme`, and a small custom widget library built early: `VirtualTable`, `Sparkline`/`LineChart`, `StackedBar`, `FlowDiagram`, `TooltipRich` (nested tooltips with modifier breakdown), `Tabs/Accordion` for progressive disclosure, and `DataBinding` helpers that diff view-model updates to avoid per-frame rebuilds.
- **Localization**: sim/API exchange `LocKey + typed args`; the client formats through `TranslationServer` with `.po` files (Polish plural forms are required). No user-visible string exists in `Sim`.
- **Input**: a thin action map (rebindable) → UI intents → commands.

## 10. Tooling and diagnostics

Built from M1 onward, not at the end:

1. **Headless runner**: `imperium run --seed 42 --years 200 --metrics out.csv --hash-every 30d`.
2. **State hashing**: per-module 64-bit hash each N ticks; any divergence between two runs points to the first module and tick that differ.
3. **Replay**: `seed + content version + command log` reproduces a run bit-exactly.
4. **Invariant checker** (debug builds and nightly): money conservation, goods conservation, population accounting, no negative stocks, no dangling IDs, no NaN (should be impossible with fixed-point; guard anyway).
5. **Tick profiler**: per system, per tier, per partition timings, allocation counters; exposed in an in-game overlay and exported to JSON for CI regression tracking.
6. **Simulation inspector** (in the client, dev builds): entity browser, modifier explain view, time-series recorder, "why did this happen" causal log for selected events (event provenance chain).
7. **Balance sweep tool**: run K seeds × scenarios, summarize distributions of key metrics (population, GDP proxy, number of states, wars, Gini, inflation).
8. **Chronicle query tool**: filter and export the history log.

## 11. Testing strategy

| Level | What | Tooling |
|---|---|---|
| Unit | Fixed-point math, ledger transfers, modifier stacking, hex math, law compilation | xUnit |
| Property | Invariants over random inputs (conservation, monotonicity, no overflow) | FsCheck or custom generators |
| System | One module with synthetic fixtures (market clearing with N buyers/sellers) | xUnit |
| Integration | Several modules over N ticks on a micro-world | xUnit |
| Scenario/regression | Full MVP world for 50–200 simulated years over many seeds; assert *distributions*, not exact values | `Imperium.Sim.Scenarios`, nightly |
| Determinism | Same seed → same hashes in-process, across processes, across OS (CI matrix) and across thread counts (1 vs N) | CI |
| Save/load | Round-trip hash equality; fixture saves of every released version migrate | CI |
| Architecture | Layer/dependency rules, "no Godot in Sim", no `System.Random`/`DateTime.Now`/`float` in Sim | NetArchTest-like tests / Roslyn analyzers |
| Performance | Tick budgets per scenario; regression thresholds | Headless + benchmark harness |
| UI | Smoke tests launching the client headlessly; screenshot diffs for key screens (later) | Godot headless/test runner |

Banned APIs in `Imperium.Sim` (analyzer-enforced): `System.Random`, `DateTime.Now/UtcNow`, `Guid.NewGuid`, `float`/`double` in state or decision logic, `Dictionary` iteration order dependence (use ordered/sorted structures or explicit sorting), `Parallel.For` without deterministic merge, `GetHashCode()` for ordering.

## 12. Project conventions

- C# `nullable enable`, warnings as errors, `TreatWarningsAsErrors` in Sim/Core. No `any`-equivalent (`object`, `dynamic`) in domain code. Explicit return types where not obvious.
- Comments explain *why* only.
- ADR required for any decision that changes a layer rule, a serialization format, a numeric type, a public Api contract, or a dependency.
- Conventional commits.

## 13. Cross-platform build and distribution

- CI matrix: `ubuntu-latest`, `windows-latest`, `macos-latest` (arm64) + an x64 mac job later. Each job: restore → build → unit tests → determinism hash test → (nightly) scenario tests.
- Determinism across OS is verified by comparing the hash log artifacts from the three jobs.
- Release pipeline: Godot export presets for Linux x86_64, Windows x86_64, macOS (universal or per-arch). Signing/notarization as described in TECHNOLOGY_DECISION §6.
- Dev environment bootstrap script installs pinned .NET SDK and Godot version (the current workstation has neither: M0 task).

## 14. Technical risks (architecture-level)

See ROADMAP §6 for the full risk register. Top architectural risks: (1) layer rule erosion under deadline pressure → mitigated by architecture tests; (2) determinism leaks (floating point, iteration order, threads) → banned-API analyzers + cross-OS hash CI from day one; (3) save-format churn → section versioning from the first save; (4) UI toolkit cost → UI spike at M0/M1; (5) scale of content authoring → tooling and data validation early.
