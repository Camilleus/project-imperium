# World Model

Status: Draft v1. Related: TECHNICAL_ARCHITECTURE §4, SIMULATION_DESIGN §5, §10.

## 1. Spatial hierarchy

```
World
 └─ Hex grid (terrain, rivers, coast, resources)         ← physical truth
     └─ Province  (set of contiguous hexes; the atom of ownership, population, infrastructure aggregates)
         └─ Region (set of provinces; geographic/cultural/administrative grouping)
             └─ State (political owner of provinces; may own provinces across many regions)
 Settlements / Cities: located on a hex inside a province; belong to province.
```
Two parallel hierarchies are kept **separate**:
- **Geographic/cultural**: hex → province → region (stable, mostly static; regions can be redefined by history rarely).
- **Political/administrative**: province → state, plus **administrative divisions** inside a state (a state's own subdivisions, with their own autonomy/competencies; see POLITICAL_MODEL §6). A province's owner and its administrative division can change independently of its region.

## 2. Hex grid

- Axial coordinates, pointy-top hexes. Packed `int` key; chunked storage (32×32 chunks).
- Hex scale is a map parameter. Reference for Earth: ~50 km flat-to-flat ⇒ ≈ 60–70k land hexes (design cap for Earth map: 100k hexes). Procedural worlds: 5k–60k hexes depending on size preset. MVP: ≈ 1,500 hexes.
- **Per-hex data (SoA arrays)**: terrain type, elevation band, climate/biome params (temperature band, rainfall band), fertility base, river flags (edge-based flow direction and size), coast flags, hex resource deposit refs, province id, infrastructure level references (road/rail by edge in sparse structure), feature flags (forest, marsh, mountain pass).
- **Edges** carry: river crossings, roads, canals, borders (derived), mountain barriers. Stored sparsely keyed by `(hexKey, direction)`.
- Terrain drives movement cost, build cost, fertility, defense, visibility. Climate and fertility may change slowly (climate events, soil exhaustion, deforestation) — updated at T4/T5 on dirty chunks only.
- Dynamic world generation (procedural): tectonic-lite heightmap → rainfall (prevailing wind + orographic) → rivers by flow accumulation → biomes → resources by geology tables → province partition by weighted Voronoi/hex-growing respecting rivers and mountains → region clustering → starting cultures/tribes. Deterministic from seed; implemented as an offline-capable `WorldGenerator` library in `Imperium.Sim` (no engine).
- Earth maps: produced by the `tools/mapbake` pipeline from open datasets (elevation, land cover, rivers, coasts; **licenses reviewed per dataset**), baked into the same map file format as procedural maps. Historical *starting conditions* (borders, cultures, cities) are scenario data layered on top; **the simulation does not enforce historical outcomes**.

## 3. Provinces

- Province: contiguous hex set, typical size 15–60 hexes (design range), one **capital hex** (main settlement site), terrain profile, fertility summary, climate summary, resource summary.
- Province is the unit for: ownership, supply/occupation in war, local market membership (a province belongs to exactly one *market catchment*), infrastructure aggregates, aggregate demography when not simulated at settlement detail.
- State: `owner: StateId`, `controller: StateId` (differs under occupation), `core claims` (set of StateIds), `autonomy profile ref` (see Political Model), `administrative division id`.
- Boundaries (hexes ↔ province) are static except via rare scripted/historical events (province split/merge by player or catastrophe). Because hex→province is a dense array, reassigning is cheap, but derived data (adjacency, border meshes, catchments) rebuild on a dirty-flag path and tests cover it.

## 4. Regions

- A region groups provinces by geography/culture/administrative tradition; it is **the unit for**: climate zones, regional identity, rebellion/secession clustering, regional budgets/laws (as a *scope*), regional markets in aggregate view, UI navigation.
- A *state-level* "region" notion (a state's administrative region with autonomy rights) is modeled as an **AdministrativeDivision** that references provinces; it may coincide with a geographic region or not.

## 5. States (political entities)

- `State` is a first-class entity with **tier** (A/B/C simulation detail, see SIMULATION_DESIGN §5), government state (POLITICAL_MODEL), treasury accounts, laws, groups, diplomatic relations, dynasties, technologies, religion/culture composition and the set of provinces it owns/controls.
- Types are **not** hardcoded categories: "tribe", "kingdom", "republic", "empire" are *derived labels* from government parameters + size + institutions (for display and for content conditions).
- Dynamics: formation (from settlements/tribes reaching organizational thresholds or via player action), fragmentation (secession, civil war, partition), union (personal union, annexation, federation), dissolution (collapse to local elites). All via explicit **StateTransition** events with provenance and chronicle entries; persistent political memory (claims, grievances, former borders) survives regime change.
- A **polity set** is dense `StateId` table with tombstones for dissolved states. Dissolved states remain in the chronicle with their final snapshot summary.

## 6. Settlements and cities

Settlement lifecycle: **emergence → growth → (specialization) → stagnation/decline → abandonment**, all organic.

### 6.1 Settlement entity (aggregate level)
`Settlement { id, province, hex, population (by cohort links), size class, functions bitmask (farm village, port, market town, mining camp, fortress, religious center, administrative seat…), buildings aggregated by type, infrastructure capacities (water, storage, roads), local budget, autonomy, development level, simulation tier }`

### 6.2 Emergence
Evaluated at T4 per province on the **site-suitability map** (precomputed per hex: water, fertility, defensibility, trade node potential, resource access, travel hubs). A new settlement is founded when (a) surplus population/migration pressure exists, (b) a site's suitability exceeds the threshold given era tech, (c) security allows, (d) funding/organization exists (by the state, an enterprise, a group, or spontaneously for tribes). Randomness is seeded and only chooses among qualifying sites.

### 6.3 Growth and city promotion
- Settlements grow with: food supply surplus, employment opportunities, trade access, infrastructure capacity (water, sanitation, housing), security, migration attractiveness, political decisions.
- **Size classes** from hamlet to metropolis are *derived* from population and functions, with era-relative thresholds (a "city" in 1000 BC differs from one in 1900).
- A settlement is a **City** when it passes the size/function threshold *and* has urban institutions (market charter or equivalent, local administration). Cities get a local budget and administrative competencies by law.
- **Detail promotion** (spatial city mode, tier A) only for a bounded number of cities (player-focused and strategic). See §7.

### 6.4 Migration
Gravity-style flows at T4 between settlements (and province aggregates): attractiveness = expected wage/income, food security, housing capacity, security, cultural/religious affinity, minus distance/transport cost and legal barriers. Aggregated per origin-destination pair at province level and distributed to settlements. Migration conserves population; war and famine create refugee waves via the same mechanism with modified push terms.

## 7. Detailed city mode

The detailed city is **a spatial refinement of the same aggregate model**, not a separate simulation.

- Same state: city population cohorts, building counts, budget, infrastructure. The spatial layer adds a **plot grid** (sub-hex lattice, e.g., 12×12 plots per hex footprint; city footprint = connected set of hexes) where buildings, roads, districts and zoning are placed.
- Each placed building contributes to the *same aggregate fields* the standard model uses (capacity, jobs, production slots, housing, services coverage). The aggregate model is defined as `Σ over buildings`; in standard mode, the "buildings" are counted types with an average footprint; in detailed mode, they are individual placed buildings. Switching modes preserves totals (conservation tests).
- **Urban modes** (Direct, Delegated, Autonomous, Special): implemented as who *issues the city's commands* — player, governor-AI with objectives, local-needs AI, or mission-AI. All use the same command interface.
- **Growth organic by default**: zoning/planning sets *permissions, incentives and constraints* (district types, density caps, heritage protection); private actors (cohorts, enterprises) fill lots in response to demand and rents; the player funds infrastructure (roads, aqueducts, harbors, walls, sewers, markets, schools, hospitals, …).
- **Era-dependent urbanism** is data: era packs define available building types, road types, density limits, service needs and street-grid generators (organic medieval, planned Roman grid, industrial rail-oriented, modern zoning…). Presentation (3D/isometric) is separate from simulation.
- Rendering: instanced meshes/sprites per chunk, level-of-detail by camera distance; city sim itself runs at T1–T4 on plot occupancy and flows, not per-frame physics. **No per-citizen agents**; traffic and crowds are visual only, driven by aggregate flows.
- Performance guard: at most K (default 3–5) cities in detailed mode simultaneously, tier-A budget enforced by the LOD controller.

## 8. Population model

Population is represented as **cohorts**, never individuals (except named *Persons*, see POLITICAL_MODEL §8).

### 8.1 Cohort definition
```
PopCohort {
  id, location: ProvinceId (+ optional SettlementId), 
  occupation/stratum: OccupationId (e.g., subsistence farmer, tenant farmer, laborer, artisan, merchant, soldier, clerk, priest, landowner, ...),
  culture: CultureId, religion: ReligionId,
  size: Quantity (fixed-point head count ×1000? use whole persons for size ≥ 1; fractions retained as residual),
  age structure: 4–6 age bands (child, youth, adult, elder…) as fractions or counts,
  skill level: 0..N bucketed,
  wealth: per-capita Money (stock), income: per-capita flow (rolling),
  needs satisfaction: per need category (rolling 0..1),
  literacy/education, health index, 
  group memberships (link weights to SocialGroups; derived),
}
```
- **Granularity limits**: number of cohorts per province is bounded by a cap (e.g., ≤ 40 in tier A, ≤ 12 in tier B, ≤ 4 in tier C). Cohorts under a minimum size merge into the nearest "compatible" cohort (same location/occupation, nearest culture/religion by similarity) at T4. Cohorts exceeding a size can split by attribute when relevant (e.g., minority emerges).
- **Transitions** (T4, plus continuous drift): birth/death (rates from age structure, food/health/security), aging (band transitions), **occupation mobility** (to better-paid occupations subject to skills, capital, law, class barriers), **assimilation/conversion** (culture/religion drift by pressure and policy), migration (§6.4), urbanization (flow from rural to urban cohorts), enslavement/emancipation (if legal system permits—see Law module), military conscription (cohort → military manpower pool with return flows).
- **Needs**: need categories (subsistence food, shelter, clothing, fuel, staple goods, comfort goods, luxury, services such as security/education/healthcare/religion/entertainment) defined per **era pack**; each need has candidate goods (substitutable sets with preference weights) and a priority level. Consumption settles at T2 by priority. Spending sources: wages/profits/rents/subsidies/savings.
- **Aggregation**: pop totals per province/region/state are maintained incrementally; interest groups aggregate over cohorts through membership weights (see POLITICAL_MODEL §3).

### 8.2 Why not agents
Agent-based modeling of 10⁸–10⁹ people (or even 10⁶) is both computationally impossible and unnecessary for the gameplay questions we model: class/occupational structure, prices, wages, migration flows. Cohorts provide emergent macro behavior with controllable cost.

## 9. Resources and the natural economy

- **Deposits** (minerals, stone, salt, clay, fossil fuels…) are hex-attached with *quantity* and *grade*; extraction depletes (optionally), discovery is tech/exploration-gated. **Renewables** (soil fertility, forests, fisheries, pastures, water) are *stocks with regeneration* per hex or province with overuse consequences (soil exhaustion, deforestation, overfishing).
- Climate effects: baseline climate per hex band; yield multipliers by crop/biome; slow-moving events (drought cycles, cold periods) as modifiers; no full climate simulation.
- Natural hazards (flood, plague, volcanic winter, earthquakes) via data-driven events with regional modifiers; plague/epidemic as a first-class system in later milestones (spread over trade graph, cohort health).

## 10. Map layers and views (data inventory for the renderer)

Each layer is a **dense array or texture feed** published by the sim in snapshots.

| Layer | Source | Granularity |
|---|---|---|
| Terrain/biome/rivers | Static map data | hex |
| Political ownership/control/claims | Province owner/controller | province |
| Administrative / autonomy | Divisions | province |
| Culture / religion / language | Pop aggregates | province |
| Population density, growth, urbanization | Pop aggregates | province / settlement |
| Resources / deposits / fertility | Resource module | hex |
| Production by sector, prices by good | Economy aggregates | province / market |
| Trade flows, routes, infrastructure | Trade/Logistics | edges / routes |
| Satisfaction, unrest, stability | Society | province / region |
| Tech / institution diffusion | Tech/Institution | state / province |
| Supply, war zones, occupation | Warfare | province |
| Fog / knowledge (optional) | Exploration | hex |

Overlays can be combined with map-mode palettes (colorblind-safe options). A generic "scalar-per-province → color ramp" path serves most overlays without new code.

## 11. Core data model (summary)

| Entity | Key fields | Cardinality (long-term) |
|---|---|---|
| Hex (SoA) | terrain, elevation, climate, river flags, province | 10⁴–10⁵ |
| Province | hexes, owner, controller, region, market, aggregates | 10³–2·10³ |
| Region | provinces, culture tags | 10²–3·10² |
| State | government, finance, laws, relations, groups | 10²–3·10² (80+ active) |
| AdministrativeDivision | province set, competencies | 10³ |
| Settlement | province, hex, population links, buildings, budget | 10⁴ |
| City (settlement subtype) | + institutions, plots (detailed) | 10²–10³ |
| PopCohort | location, occupation, culture, religion, size, wealth | 10⁵–10⁶ |
| Enterprise | owner(s), sector, location(s), capital, workers, finances | 10³–10⁴ |
| Person | role, family, traits, offices, age | 10⁴–10⁵ over history |
| Dynasty / Family | members, holdings, claims | 10²–10³ |
| SocialGroup | members (weights), influence, demands | 10³ |
| Law | scope, text-def ref, status | 10⁴ |
| Market | members, goods price/stock, catchment | 10²–10³ |
| Good / Building / Tech / Institution (defs) | content | 10²–10³ per type |

## 12. World lifecycle and scenarios

- **Start scenarios** are data: map + initial state generator + era pack + rule options. Starting periods (prehistoric, ancient, medieval, early modern, industrial, modern, future) are **era packs** selecting tech baseline, goods, buildings, institutions, needs and event pools. The MVP ships exactly one era pack. A scenario can be **procedurally seeded** (generate tribes/states from the geography) or **authored** (historical Earth start).
- **No hardcoded outcomes**: "Rome" is a possible *name* given by the cultural-name generator to a polity under certain conditions; authored scenarios may seed historical *initial conditions* (states, rulers, institutions), never scripted events.

## 13. World invariants (checked in debug/nightly)

1. Every hex belongs to ≤ 1 province; every province to exactly 1 region; owner is a live state or `None` (unclaimed).
2. Σ cohort sizes by province equals province population cache.
3. Every settlement lies on a hex of its province.
4. Each province belongs to exactly one market catchment.
5. No dangling IDs (all references alive, or explicitly tombstoned with chronicle record).
6. Conservation across LOD changes (population, money, stocks).
