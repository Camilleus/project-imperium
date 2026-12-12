# Simulation Design

Status: Draft v1. Related ADRs: 0003 (ticks), 0004 (determinism), 0006 (communication), 0010 (LOD), 0013 (threading).

## 1. Goals

- A continuous world that evolves without the player.
- Pause / speed controls; game feel independent from frame rate.
- Deterministic, testable, profilable.
- Detailed only where it matters (LOD simulation).
- Event-driven decisions: the player is interrupted by *meaningful* events, not by polling.

## 2. Time model

- **Base tick = 1 game day.** The calendar is a simple, fixed calendar (12 months, 30/31/28 days is **not** required): recommended **12 months × 30 days = 360-day year** for simpler periodic math, shown to players as a localized calendar. (Rationale in ADR-0003. Real-date display for Earth scenarios maps linearly.)
- All rates are specified **per year** in data and converted to per-tick values with `dt` in fixed-point. Systems receive `dt` (in days) so that a later *variable tick length* (e.g., 1 tick = 7 or 30 days in prehistoric eras where daily detail is meaningless) needs no rewrite.
- **Frequency tiers** (periods in game time, not frame time):

| Tier | Period | Typical systems |
|---|---|---|
| T0 Every tick | 1 day | Command application, movement, battles/sieges, event firing, scheduled objectives |
| T1 Weekly | 7 days | Market clearing for *detailed* markets, logistics flow settle, enterprise hiring decisions |
| T2 Monthly | 30 days | Production batches, wages, consumption settlement, tax collection, budget execution, group satisfaction, loyalty drift |
| T3 Quarterly | 90 days | Enterprise strategy (invest/expand/close), trade route re-optimization, AI strategic planning, price index updates |
| T4 Yearly | 360 days | Demography (births/deaths/aging, cohort transitions), tech progress step, institution drift, policy compilation of slow parameters, aggregate city growth, yearly budget, chronicle summaries |
| T5 Decadal / on-demand | 3600 days / event | Group formation/split detection, regime-level reclassification, historical era checks, map-wide migration re-calibration |

- **Staggering**: within a tier, entities are split into `K` buckets by `id % K` and a bucket is processed per tick (e.g., 30 buckets for monthly work). This flattens CPU spikes: the cost of "monthly" work appears every day in 1/30th slices. Results are time-consistent because each bucket accumulates its own `elapsed` dt.
- **Pause and speed**: speeds 0 (pause), 1, 2, 3, 4, 5 map to target ticks per wall-second (e.g., 1, 4, 10, 30, max). The host loop: `accumulator += realDt * speed; while accumulator ≥ tickDuration and budget remains: Step()`. If the sim cannot keep up, the effective speed degrades gracefully; it never drops frames of the UI.
- **Fast-forward** modes (headless or "advance until event") run unthrottled.

## 3. Tick structure

Each tick runs the same ordered phases. Systems register for phases and tiers.

```
Tick N
 0. PreTick        : advance calendar, swap event queues, update dt
 1. Input          : apply queued Commands (player + AI) in deterministic order
 2. Policy         : recompute dirty policy/modifier tables (law, tech, institutions, events)
 3. Demography/Resource (L2) tier-gated
 4. RealEconomy    (L3)  Production → Labor → Enterprise decisions → Market clearing → Trade/Logistics → Consumption
 5. Finance        (L4)  Tax → Treasury/Budget → Debt/Monetary
 6. Society/State  (L5)  Group dynamics → Government/Law/Admin → Dynasty (aging, succession checks)
 7. External       (L6)  Diplomacy → Warfare → Technology → Religion
 8. Integration    (L7)  City → Objectives → Chronicle
 9. PostTick       : flush events, evaluate content triggers, invariants (debug), publish snapshot hash/view data
```
The order inside a phase is part of the *design*, documented per system (inputs, outputs, state, tier, dependencies, rules), and covered by tests. Order changes are ADR-worthy because they alter emergent behavior and save compatibility of scenario baselines.

### Per-system contract (required for every module)

Every module's design section must define: **Inputs** (reads), **Outputs** (writes, events), **State** (owned data), **Tier** (frequency), **Dependencies** (lower layers), **Rules** (testable statements), **Failure modes** (what the invariant checker watches). The MVP systems in §11 follow this template.

## 4. Events and decisions

Three kinds of events — deliberately separated:

1. **System events** (internal, deterministic, typed structs): `EnterpriseBankrupt`, `ProvinceOwnerChanged`, `LawEnacted`, `RulerDied`. Delivered at phase boundaries. Consumed by systems, the chronicle and the UI feed. Not authored by designers.
2. **Content events** (data-defined narrative/decision events): triggered by conditions on stats/state (`famine_in_province`, `heir_unfit`), evaluated *event-driven* (subscribed to relevant system events) or via cheap scheduled scans on staggered buckets. Present choices; outcomes are effects. Authored in data.
3. **Notifications** (presentation): filtered and prioritized projections of 1 and 2 for the player (alerts, toasts, inbox). Filtering rules (importance, scope, player-defined mutes) live in the host, not in the sim.

**Decision queue**: the player sees at most N prioritized pending decisions; unattended ones have defined *default outcomes* and deadlines, so the world never blocks on the player. In delegated/autonomous city modes the governor/AI resolves them.

**Provenance**: each event records `cause` (event/command/system id). This powers the "why did this happen?" tool and the chronicle's narrative linkage.

## 5. Level-of-detail (LOD) simulation

(ADR-0010.) LOD is decided per *entity*, by a deterministic **importance score**, not by camera position.

| Entity | Tier A: Detailed | Tier B: Standard | Tier C: Aggregate |
|---|---|---|---|
| State | Player state, neighbors/rivals, great powers: full finance, groups, law, AI planning | Mid states: simplified budget, 3–5 groups, template law set | Minor/tribal: a few scalar stats, drift model, event-driven only |
| City | Player-focused or strategic: spatial plots/zoning, per-building production | Standard: building counts per type, aggregate districts | Settlement: population/capacity/wealth scalars with logistic growth |
| Market | Detailed good-by-good clearing with transport costs | Regional markets with price-index per good | Price-taking: imported from nearest detailed market |
| Pops | Many cohorts (occupation × culture × religion × age-band) | Merged cohorts | A few strata with scalar needs satisfaction |
| Enterprises | Individual firms | Per-sector aggregated firm "pools" | Sector productivity scalars |

Rules:
- **Promotion/demotion** happens at T4/T5 or when events demand it (player focuses a region; war reaches a region). Demotion aggregates state with conservation (population, money, stocks preserved). Promotion *refines* aggregate state into detail with deterministic, seeded sampling consistent with the aggregate (e.g., splitting 12,000 artisans into firms by a size distribution). Both are tested for conservation and round-trip drift bounds.
- LOD never changes *rules*, only resolution. Aggregates must be calibrated so that a region's aggregate behavior approximates its detailed behavior within documented tolerances — measured by a calibration scenario that runs the same region at both tiers and compares key metrics.
- The player can **pin** regions at higher LOD (cost shown as a performance budget in settings).

## 6. Determinism strategy

(ADR-0004.)

1. **Numerics**: all state that influences outcomes uses integer or fixed-point types (`Fixed` = Q32.32 in `long`; `Money`, `Quantity` as scaled `long`; `Ratio`/`Permille` as `int`). `float`/`double` only in presentation and offline tools. No `Math.Pow/Exp/Log/Sin` in sim logic; the Core provides table-based or integer implementations of the few needed functions (log, exp, sqrt, pow with fixed exponent set).
2. **RNG**: one seeded, splittable, counter-based generator (e.g., PCG/xoshiro or SplitMix64 stream) in Core. Each system and each partition derives its stream from `(worldSeed, systemId, tick, partitionId)` so results are independent of execution order and thread count. No global RNG.
3. **Ordering**: iteration is always by ascending ID or over sorted arrays. No iteration over hash-set/dictionary order. Tie-breaks (equal bids, equal scores) by ID.
4. **Threads**: parallel work reads a frozen state and writes to per-partition buffers, merged in partition-ID order. Result must equal single-threaded execution (tested with 1 vs N threads).
5. **No wall-clock, no environment**, no culture-dependent formatting or parsing in sim.
6. **Verification**: state hashes per module/tick; cross-OS CI comparison.

Honest caveat: bit-exact determinism across OS/CPU is a *strong guarantee we pay for* by constraining numerics. It buys reproducible bugs, replays, regression baselines and (potentially later) lock-step multiplayer. If it proves too costly, the fallback is "deterministic per platform" — a decision that would require an ADR amendment.

## 7. Multithreading strategy

(ADR-0013.)

- **Thread roles**: main thread (Godot, UI), **sim thread** (owns `SimState`; runs tick loop), **worker pool** (parallel system partitions), **I/O thread** (saves, autosave, logs).
- **Parallelism model**: *fork-join per phase*. A parallel-capable system declares a partitioning (by market, by state, by province chunk). Workers compute decisions from the frozen read state and emit **deltas** into partition-local buffers; the sim thread merges buffers in partition order and applies them. This yields determinism without locks in hot paths.
- Which systems parallelize well: demography (per province), production (per enterprise batch), consumption (per market), market clearing (per market, independent goods), AI planning (per state), map-layer snapshot building. Poorly parallelizable: command application, diplomacy resolution, war resolution (shared state) — kept single-threaded; their cost is small.
- Worker count: `min(physicalCores − 2, 8)` by default; configurable. Single-thread mode is always supported and bit-identical.
- Snapshots for the client are built on a worker at tick end and handed to the main thread via an atomic reference swap; the client never locks sim state.

## 8. Aggregate calculations

- **Cohort-based demography**: each cohort stores count + age distribution parameters/bands; yearly transitions use binomial approximations in fixed-point (expected value + deterministic seeded residual), not per-person dice.
- **Markets** (see ECONOMY_MODEL) clear via supply/demand curves per good with iterative price adjustment ("tâtonnement" with bounded steps) rather than order books; each market has a bounded number of participants as *groups of buyers/sellers* (cohorts, enterprises, treasury).
- **Trade** uses flow-based allocation over a graph of market nodes with transport costs; detailed physical logistics only for flagged strategic routes (caravans, convoys as discrete objects).
- **Prefix sums / dirty flags**: recompute province → region → state aggregates only for dirty nodes; propagate with a topological order of the hierarchy.
- **Event-driven recomputation**: laws, modifiers and policy tables are recomputed on change events, not every tick.

## 9. Memory management

- Core state in **struct-of-arrays** tables (`int[]`, `Fixed[]`, `Money[]`) per entity kind; hot loops iterate over contiguous spans. Entity "objects" with references are avoided in the hot path.
- **No allocation in the tick loop** after warm-up: pooled buffers (`ArrayPool<T>`, custom arena for per-tick scratch), `Span<T>`, `stackalloc` for small temporaries, struct events in ring buffers. An allocation-tracking test fails CI if a steady-state tick allocates more than a small threshold.
- Strings only in content defs and chronicle text *keys*; chronicle entries are structured records (`type`, `actors`, `loc`, `args`) rendered to text at display time, which keeps long histories compact (target: ≤ 64 bytes average per record, millions of records on disk-backed paging if required).
- **Chronicle storage**: append-only segmented log with an in-memory index (by tick, by entity, by type). Old segments can be paged out of RAM; saves include the chronicle as its own section (compressed).
- Large map data (hex arrays) in typed arrays chunked to ~64×64 hexes for cache locality and partial snapshot uploads.
- GC settings: server-GC off, concurrent GC on; `GCSettings.LatencyMode = SustainedLowLatency` during play [verify per runtime]. Budget: steady-state sim heap target < 2 GB at full-scale design target (to be validated; see §12).

## 10. Spatial partitioning

- Hex grid chunked into fixed-size chunks (e.g., 32×32). Chunks are the unit for dirty tracking, snapshot upload, rendering texture tiles and parallel partitions for geography-dependent systems.
- Province adjacency graph and region/state hierarchy as CSR arrays (offsets + neighbors) for pathfinding and border computation.
- Pathfinding (armies, trade routes): A* over province graph (strategic), over hexes only for local movement, with cached routing tables for static infrastructure invalidated by infrastructure/ownership change events. Hierarchical pathfinding (province-level then hex-level) for cost control.
- Spatial queries ("nearest market", "settlements within radius") use precomputed Voronoi-like assignment (market catchments) updated on infrastructure change, rather than per-query search.

## 11. MVP system specs (summary)

Each below must have its full "inputs/outputs/state/tier/dependencies/rules" table in the module's design document before implementation starts (template in §3).

| System | Tier | Core rule (testable) |
|---|---|---|
| Calendar/Scheduler | T0 | N ticks advance N days; bucket processing covers every entity exactly once per period |
| Population | T4 (+T2 for needs effects) | Births/deaths/aging conserve total; growth depends on food satisfaction and wealth; no negative cohorts |
| Production | T2 | Output = f(inputs consumed, labor, capital, tech); inputs consumed ≥ 0; output conserved into stock |
| Labor | T1/T2 | Employment ≤ workforce; wages clear toward market-clearing; unemployment is residual |
| Enterprise | T3 (+T1 hiring) | Firms enter when expected profit > threshold and capital available; exit after sustained losses; owner wealth conserved |
| Market | T1 | Prices move toward clearing within bounded step; no price ≤ 0; unfilled demand recorded as shortage |
| Trade | T3/T1 | Goods flow from low-price to high-price markets if price gap > transport cost + tariff; tariffs produce revenue |
| Consumption | T2 | Needs satisfied in priority order given income; unmet needs reduce satisfaction/growth |
| Tax/Budget | T2/T4 | Revenue = Σ rate × base; spend ≤ treasury + allowed borrowing; arrears have consequences |
| Society (groups) | T2 | Group satisfaction = f(consumption, policy match, security); influence = f(wealth, size, organization) |
| Government (minimal) | T2/T4 | Legitimacy evolves with satisfaction and succession events; ruler dies and is replaced per rules |
| City (aggregate) | T4 | Growth driven by food, jobs, infrastructure capacity |

## 12. Performance targets and budgets

Targets for the **full-scale long-term vision** (not MVP), on a reference 8-core desktop (to be defined at M0):
- Average simulated cost ≤ **15 ms/day** amortized; worst single tick ≤ **50 ms** (thanks to staggering) at the "Tier-A/B/C" world with 80+ states, ~10⁴ settlements, 5·10³ enterprises, 10⁶ cohorts-equivalents.
- Speed 3 (30 days/s) sustainable on target hardware.
- UI frame time unaffected by sim load (60 fps target; sim thread isolation).
- Save ≤ 3 s autosave stall on target hardware; load ≤ 15 s.
- Heap ≤ 2 GB.

MVP budgets are far smaller and used as early regression thresholds: e.g., 50-year run of the MVP world headless in ≤ 20 s on the reference machine.

**These are hypotheses.** They are validated by synthetic stress worlds produced by a *scale generator* in M3, long before content exists, so scale risks are discovered early. Complexity per system is documented in big-O terms in module docs.

## 13. Profiling and inspection

- Tick profiler with hierarchical scopes (`Tick/Phase/System/Partition`), allocation counters (`GC.GetAllocatedBytesForCurrentThread`), ticks-over-budget log.
- In-game debug overlay (F-key): timeline of tick costs, per-system bars, queue depths.
- Flame-graph export (speedscope JSON) and CSV for CI trend tracking.
- `dotnet-counters` / `dotnet-trace` documented procedures; Godot's own profiler for rendering/UI.
- Performance CI job warns on >10% regression against stored baselines for the scale-generator scenarios.

## 14. Player objectives and the "one more turn" loop in a real-time sim

(Gameplay-facing simulation design.)

- The simulation tracks **objectives** (player-chosen and system-suggested) with progress computed from stats: short-term (≤ 1 year: "stabilize grain price in Region X"), medium (5–20 years: "found three cities on the river"), long-term (era-scale: "unify the coast under one law"). Objectives are data-defined conditions on stats/state with rewards or consequences.
- Natural "one more turn" hooks come from *staggered, overlapping horizons*: there is always something finishing soon (a construction, a harvest, a succession, a treaty expiry, a research step) and something started that pays off later. The Objectives module guarantees the player's timeline UI shows ≥ 3 upcoming milestones at different horizons (design rule; tuned by playtests).
- Auto-pause rules (configurable) fire on decision events, war declarations, crises.

## 15. Open questions (recommendations made; revisit with playtests)

| Question | Recommendation |
|---|---|
| Fixed 360-day year vs real calendar | 360-day year internally; display layer maps to calendars |
| Variable tick length per era | Design for it (`dt`), do not implement before M6 |
| Lock-step multiplayer | Not pursued (ADR-0015: authoritative host + command log; determinism used for replay, reconnect, desync detection) |
| Real-time market order books | No; use bounded tâtonnement/flow clearing |
