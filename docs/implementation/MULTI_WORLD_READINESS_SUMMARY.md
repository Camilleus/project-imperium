# Multi-World Readiness Summary

Date: 2026-12-12. Purpose: the A/B/C classification the M1.C plan relies on. The full audit (findings F-01…F-29, target architecture, compatibility matrix, roadmap) was written by another session in `docs/architecture/multi-world/` and, at review time, existed **only as uncommitted files in the shared checkout**; this summary neither copies nor overwrites it. I re-checked its code-level claims F-05–F-10, F-16, F-18–F-23 against `15348b7` and found them accurate (e.g. goods are `public const int`, `HashWorld` omits goods, `Simulation.Create` takes only seed/count/players, no scheduler exists, `Issuer <= 0` is rejected). Where this summary and that audit differ in emphasis, the audit's detail wins.

Classification: **A** must support now · **B** design for later · **C** keep world-specific. Nothing here implements an expansion mechanic.

## Result

The kernel (`Imperium.Core`) and layering are world-agnostic and enforced by tests. Above it the simulation is tiny, so little is locked in. What is missing are four seams; three are cheap now and costly after M1.C/M1.G: world/ruleset identity, a ruleset (rule + content) object passed to the simulation, controller identity, viewer-scoped snapshots.

## Classification

| Area | Universal (kernel/platform) | Configurable (ruleset data) | World-specific (stays out of shared code) | Class |
|---|---|---|---|---|
| **Species & population** | Population as counted *cohorts* with a money pool and need satisfaction; births/deaths from need satisfaction | Cohort *kinds* (M1: Laborers/Artisans/Elite), need tiers, growth parameters | Species physiology, lifespans, magical/non-biological populations | **A**: define cohort kind and need tiers as ruleset data in M1.C, not enums. **C**: species mechanics |
| **Cultures & religions** | Identity dimensions as ids on cohorts/provinces (later) | Name generators, culture/religion tables | Mythology, dragon cults, spirit religion, alternative-history content | **B**; M1 has none. Do not add enums for them |
| **Governments & institutions** | Controller/grant model; command validation; treasury account | Which commands/permissions exist; tax limits | Dome councils, rune guilds, mythic rulers | **A** (controller identity, C0), **B** (institution data), **C** (specific institutions) |
| **Resources & economy** | Money/goods ledgers, conservation, deterministic clearing, accounts, `Apportion` | Goods, recipes, need tiers, base prices, price rules' parameters | Non-material "goods" (mana, knowledge, rune charge) | **A**: goods, recipes and economic parameters as data tables owned by a ruleset object, not `const` ids. **B**: non-material inputs (the ledger already models any quantity-with-key). **C**: the specific magic economies |
| **Technology** | Modifier/unlock mechanism `(scope, parameter, op, value, source, expiry)` | Tech trees as data | Rune technology, steam engineering, machine intelligence | **B** (documented, not coded); **C** content |
| **World generation** | Deterministic seeded generation, validator, province *graph* as the sim-facing structure | Generator parameters, terrain/deposit tables, name tables | Crater/dome/ocean/island topologies, vertical layers | **A**: stop treating the grid as simulation structure (provinces + neighbours are); put terrain/deposit/name tables behind the ruleset. **B**: generator selected by scenario. **C**: topology generators |
| **Supernatural mechanics** | Systems register through the same tick phases and modifier mechanism | — | Magic, dragons, possession | **C**; need a "world-optional system" slot (B) only when the first one exists |
| **AI behaviours** | Controller model; AI uses `Submit` and snapshots only | Which AI profile a ruleset names | Behaviour of dragons, rune guilds | **A** (identity), **B** (profile selection), **C** (strategies) |
| **Visual content profiles** | One renderer, snapshot-only input, content *keys* not visual hints | Visual profile data (palette, light, fog, material params) | Assets, geometry, architecture, creatures, vegetation, animation; presentation text/audio | See art ADR status in the integration review §6 |

## Action list for M1 (only the A items)

1. C0: controller identity, viewer-scoped snapshot signature, manifest hash covering goods and parameters.
2. M1.C: economic content (goods, recipes, needs, base prices, price/wage parameters) as tables in one `Ruleset`-shaped object created by a built-in `HistoricalRuleset`; simulation systems read from it. Do **not** add an interface hierarchy; one concrete record is enough until a second ruleset exists.
3. Cohort kinds and need tiers as data keyed by string; no `enum PopClass` in Sim state.
4. No new user-visible strings in Sim (review D4).
5. Keep rule limits in one place (the `MaxTaxBasisPoints` duplication in `Api.Limits` and `Simulation` is the first example).
