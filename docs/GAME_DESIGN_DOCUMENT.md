# Game Design Document — The Eons of Nations

Status: Draft v1 (design phase). Detailed mechanics: WORLD_MODEL, ECONOMY_MODEL, POLITICAL_MODEL, SIMULATION_DESIGN.

*Build a living world, not just a strategy game.*

## 1. Vision

The Eons of Nations is a grand strategy / 4X / civilization simulation in which the player guides a society from prehistoric communities to advanced futuristic civilizations. The world evolves independently of the player: states, cities, economies, religions, dynasties and technologies emerge from interacting systems. **There is no scripted history.** Rome need not emerge; the Renaissance need not occur; industrialization may arrive in an unexpected region, at an unexpected time, or never.

### 1.1 Pillars

1. **A living world.** Everything important happens whether or not the player acts. The player is a force in the world, not the world's only engine.
2. **Society, not statistics.** Groups with interests, wealth and power shape what is possible; the player governs *through* them.
3. **Indirect mastery.** The player sets conditions (law, infrastructure, incentives, institutions, diplomacy) and watches consequences unfold; micromanagement is optional and delegable.
4. **Emergent history.** Crises, revolutions, dynasties, wars, booms and collapses arise from systemic tensions and leave a persistent, readable chronicle.
5. **Readable complexity.** Depth is layered: summaries first, explanations on demand ("why?"), full detail for those who want it.
6. **Era-fluid play.** The same game spans very different societies via data-driven era content, not different games.

### 1.2 Inspirations and identity
Europa Universalis (geopolitics, institutions), Civilization (tech and eras), Humankind (evolving civilizations), Cities: Skylines (urban planning), The Settlers (production chains), Crusader Kings (dynasties). The Eons of Nations' identity: **a plural-ownership, group-driven, emergent-institution simulation where economy and politics are one system** — the player cultivates conditions rather than picks a fixed ideology.

### 1.3 Target audience and platforms
Players of deep strategy and simulation games (PC). Linux, Windows, macOS desktop; mouse + keyboard; Polish and English at launch (localization-ready).

## 2. Core gameplay loop

Moment-to-moment (seconds–minutes): observe map and key indicators → notice an emerging situation (alert, trend, event) → inspect "why" → choose an intervention (policy, investment, diplomacy, mission, command) → watch effects propagate.

Session-level (tens of minutes): pursue 2–4 concurrent objectives at different horizons (short: stabilize prices; medium: found a port city; long: reform succession), respond to events and crises, expand capability (institutions, tech, infrastructure).

Campaign-level (many hours): rise, transformation and possible collapse/rebirth of societies; era transitions; dynastic arcs; accumulated chronicle as the "story".

**"One more turn" mechanism** (in a real-time-with-pause game): overlapping horizons guarantee something is *about to finish* and something *just started*; every resolved crisis opens a new strategic opportunity; the timeline UI always shows upcoming milestones (harvests, successions, treaty expiries, construction, research, elections, debt maturities). Auto-pause rules and a decision queue keep the player engaged without constant interruption. Tuned by playtests; defined as an Objectives system (SIMULATION_DESIGN §14).

## 3. Time and control

- Hybrid simulation: continuous world, pause + speed control (1–5), internal discrete ticks (1 day).
- Decisions and major events are event-driven; decisions have defaults and deadlines so the world never blocks on the player.
- Player commands are issued at any time (including paused) and applied at the next tick boundary.

## 4. World

- Hex-based geography → provinces → regions; states own provinces; settlements/cities are located in provinces (WORLD_MODEL).
- Supports **historical Earth maps** (as initial conditions) and **procedurally generated worlds**.
- Multiple **starting periods** via era packs (prehistoric, ancient, medieval, early modern, industrial, modern, future); each pack = tech baseline, goods, buildings, institutions, needs, events.
- Dozens to hundreds of political entities with **hierarchical fidelity** (major states detailed; minor states simplified; distant settlements aggregate).

## 5. Systems overview (player-facing)

### 5.1 Cities and urban development
- Organic growth driven by geography, population, economy, trade, infrastructure, security, politics, migration.
- Player guides through planning, zoning, investment, infrastructure.
- Four management modes: **Direct**, **Delegated** (governor with objectives), **Autonomous** (local needs), **Special** (strategic mission, e.g., fortress, port, capital relocation, colony).
- Important cities get **detailed spatial mode**; others use simplified economic/population models. The detailed view is a refinement of the same model (conservation of totals), not a separate game.
- Urbanism differs per era (road types, building sets, density, services).

### 5.2 Society
Dynamic social interest groups (aristocracy, clergy, merchants, peasants, workers, bureaucrats, officers, industrialists, intellectuals, urban communities, regional elites…) that form, split, merge, disappear. Each has population share, wealth, influence, loyalty, satisfaction, aspirations, sources of power, objectives, and alliances/rivalries.

### 5.3 Government, law and administration
- Government = parameter combination: head of state, legitimacy, centralization, federalism, representation, administration, law. Labels (monarchy, oligarchic republic, theocracy, federation, military republic, empire…) are derived, not chosen.
- Player influence is direct *and* indirect; its extent depends on the government's rules.
- **Modular law** across constitutional, civil, criminal, economic, labor, land, religious, administrative domains; national or regional with exceptions.
- **Implementation is earned**: laws take effect according to administrative capacity, resources, local compliance and institutions.
- **Regional autonomy** is a competency matrix (taxation, education, courts, police, infrastructure, language, local law, military organization…).
- **Dynasties and families** exist in all systems; succession rules are institutional (hereditary, elective, appointed, rotational…).
- **Revolutions and crises emerge** from tension, organization, demands and confrontation; political history persists.

### 5.4 Economy
- **Production**: physical goods/chains where meaningful; abstract elsewhere. **Enterprises** of many forms (private, family, guild, cooperative, state, corporation, financial) emerge, compete, grow, merge, fail; the player can found, finance, regulate, nationalize, privatize.
- **Trade**: local to international, physical logistics on key routes, infrastructure (roads, rivers, ports, canals, rail), tariffs, embargoes, dependencies.
- **Labor**: employment, wages, skills, productivity, shortages, migration, urbanization, conditions.
- **Consumption & living standards**: era-evolving needs shape satisfaction, growth, migration, demand and stability.
- **Ownership plurality**: private, family, communal, cooperative, guild, state, mixed. Markets, state planning, regional planning and regulation coexist in any mix — there is **no capitalism/socialism slider**.
- **Public finance**: hybrid taxation, treasury, central/regional/local budgets, public investment, debt (private and public creditors), banking, money, inflation, crises and default.

### 5.5 Technology, religion, diplomacy, war
- **Technology**: progress emerges from education, literacy, trade contact, institutions, wealth, urban density and deliberate investment; diffuses spatially and through contacts; unlocks recipes, buildings, institutions, laws. No fixed tech tree path forced by history (a *graph with prerequisites*, not a ladder; some branches may never be found).
- **Religion/culture**: identity, legitimacy, group bases, conflict and syncretism.
- **Diplomacy**: relations, treaties, alliances, vassalage, trade deals, marriage ties, dependencies, claims.
- **Warfare**: strategic-scale wars with logistics, manpower, economy and exhaustion; rule-based resolution, not tactical combat.

## 6. Presentation and UX

- Strategic world map with **map modes**: political borders, territorial/administrative layers, economy/resources, population/demography, infrastructure/trade, technology/institutions, culture/religion, unrest, war.
- **Detailed city mode**; **political and financial interfaces** (budget Sankey, law browser with de jure/de facto, group dashboard, institution view); **Chronicle and timeline**; **event/decision inbox**.
- Information management: summary-first panels, expandable details, contextual tooltips with **modifier breakdowns**, charts and trends, search/filters, alert prioritization. "Why?" is a first-class interaction (causal chains from the event provenance log).
- The world should *feel alive*: visible borders shifting, caravans/ships on key routes, cities growing, ambient indicators; not a spreadsheet UI.
- Accessibility: colorblind-safe palettes, scalable UI, rebindable controls, readable fonts, tooltips for jargon (glossary).
- Localization-ready (Polish, English): all text keys; plural forms; no hard-coded strings.

## 7. Content structure

- **Era packs** (data): goods, recipes, buildings, institutions, laws, needs, tech nodes, event pools, culture/religion archetypes, name generators, building art sets.
- **Scenarios**: map + generator/authored initial state + era pack + options (difficulty, AI aggression, rules toggles).
- **Mod layers**: base → era/DLC → mods. Data-only mods first.

## 8. Requirements review: challenges and recommendations

Per the design brief ("challenge unrealistic requirements"), the following are the places where the vision is at risk, with the position taken in this design.

| # | Requirement | Concern | Position |
|---|---|---|---|
| 1 | Prehistory → futuristic in one simulation | Content volume explodes: each era needs goods, buildings, institutions, laws, events, art, balance; mechanics (e.g., money, banking, urbanism) differ by era | Era packs are data; **build the engine on one era (agrarian/early-pre-industrial) first**; add eras only after a stable content pipeline. Expect eras to be the dominant content cost. Prehistoric/futuristic extremes last |
| 2 | Real-time continuous sim over ~10,000 simulated years | At fine tick granularity prehistoric/ancient years are slow to traverse | Per-era time scales (`dt` aware systems), fast-forward modes, tier-staggered updates. Variable tick length is designed for but postponed |
| 3 | No historical determinism + Earth maps | Without guard rails, simulation may produce implausible worlds; players also expect historical flavor | Earth map = initial *conditions* only; plausibility via calibrated systems and balance tooling (K-seed sweeps). Provide scenario "history strength" options later (e.g., soft nudges), never scripted |
| 4 | Fully emergent government & modular law | Combinatorial space is huge → hard to test/balance; the UI must make it legible | Parameter-based government, data-driven law with compilation to tables; **property-based tests** and sweep tooling; limited initial catalog; descriptive labels derived automatically |
| 5 | Dynamic groups (form/split/merge) | Hard to keep stable and understandable; risk of group explosion | Groups bounded in number; formation rules with hysteresis and minimum durations; archetype-based naming; MVP uses a fixed initial set with dynamic influence |
| 6 | Hundreds of political entities | CPU and attention cost | Hierarchical fidelity; Tier-C states are cheap. Realistic upper design target: 80+ Tier A/B and 100–300 tier C |
| 7 | Organic cities + detailed city mode that is the *same* model | Two representations must stay consistent | Aggregates defined as sums over buildings; conservation tests; conversion tests; limit detailed cities concurrently |
| 8 | Physical logistics + goods chains + abstract elsewhere | Hybrid fidelity multiplies code paths | Single accounting model; abstract recipes share the same ledger; detail is a LOD property of markets/recipes |
| 9 | Deterministic simulation | Cross-platform floating point differs | Fixed-point numerics in sim; analyzers ban `float`; cross-OS CI |
| 10 | Rich enterprises (guilds, cooperatives, corporations, finance) | Each form can become a code island | One enterprise model with **behavior profiles** and ownership structures (data), not subclasses |
| 11 | Modding | Determinism and API stability conflict with deep code-level mods | Data-first modding; scripting deferred until the API is stable; sandboxed deterministic scripting if later added |
| 12 | "One more turn" in a pausable real-time game | Real-time sims lack natural turn boundaries | Objectives/timeline system with overlapping horizons; auto-pause rules; decision queue; playtest early |
| 13 | Scale (many thousands of settlements, large chronicles) | Memory and CPU | Struct-of-arrays, aggregate tiers, compact structured chronicle, validation by scale generator at M3 |
| 14 | UI that handles huge information without overwhelming | A UI toolkit and design cost center | Dedicated UI toolkit milestone; UX prototyping early; progressive disclosure; "why?" tooling |
| 15 | Small team + very large vision | Realistically a multi-year effort | Phased roadmap, vertical-slice mindset, strict scope control; ~5–6 years to a content-rich 1.0 for a core team of 6–8; MVP in ~12–14 months for a team of 3–4 (ROADMAP §8) |

## 9. MVP summary

A closed small world to prove that economy and society evolve without constant player action: 4 political entities, 6 regions, ~24 provinces, ~14 settlements (3 cities), 12 goods, 3 production chains, markets, enterprises, labor market, public budget, taxes, minimal politics, save/load, working clock. Measurable acceptance criteria: ROADMAP §4. Specifications: SIMULATION_DESIGN §11, ECONOMY_MODEL §11, POLITICAL_MODEL §12.

## 10. Out of scope (for the foreseeable roadmap)

- Individual-agent simulation of the population.
- Tactical real-time battles.
- Multiplayer in M1 (the architecture is multiplayer-ready: authoritative host, validated commands, player count as data — ADR-0015; networking itself is a later milestone).
- Console ports.
- Code-level mod scripting (until post-1.0 API stabilization).
- Dedicated server/database back end (M1 ships the in-process host only; ADR-0015).

## 11. Glossary

- **Cohort**: aggregate population unit (location × occupation × culture × religion × age band).
- **Group**: interest group of cohorts with shared basis, influence and demands.
- **LOD (simulation)**: level of detail applied to simulation fidelity per entity.
- **Policy view / Stats view**: read-only compiled parameter tables / aggregate statistics exchanged between layers.
- **Era pack**: data bundle defining an era's content.
- **De jure / de facto**: law as written vs as implemented.
