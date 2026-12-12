# ADR-0017: Ruleset boundary — the simulation consumes content, parameters and enabled systems; it does not contain them

- Status: Accepted as direction
- Date: 2026-12-12
- Evidence: `architecture/multi-world/MULTI_WORLD_ARCHITECTURE_AUDIT.md` F-05, F-07–F-10, F-14, F-15, F-25, F-29

## Context
`Imperium.Sim` currently holds world-one content as C# statics: `Goods.Grain = 1…`, terrain and settlement-kind literals, name syllables, tax limits (duplicated in `Api.Limits`), and English display strings. `Simulation.Create` takes `(seed, countryCount, players)`. The M1 plan keeps content in "C# tables shaped like future JSON" — fine — but the generator and the upcoming M1.C systems would bind to the constants rather than to definitions, so each system written multiplies the later cost of introducing a second world. Design documents define *era packs* (data) but nothing owns *which mechanisms* a world runs.

## Decision
1. `Simulation.Create` takes an immutable **`Ruleset`**: content tables, typed rule parameters, an ordered list of enabled **system keys**, generator parameters, and a presentation key. The single M1 ruleset is built from today's C# tables behind this type. The JSON pipeline of ADR-0008 stays deferred; only the seam moves forward.
2. Sim code never names content. Systems and the generator resolve keys (`"good.grain"`) at ruleset load into dense ids (ADR-0005) and use the handles. The ordered key table is what saves store.
3. Rule numbers (limits, initial rates, start date) are ruleset parameters. `Api` exposes them through the snapshot; it does not redeclare them as constants.
4. Systems are registered **in code by key** in a static registry; a ruleset enables a subset. Unknown keys fail the load. There is no discovery, reflection, scripting or plugin loading. World-specific mechanisms are first-party modules (namespaces in `Imperium.Sim`) that the ruleset enables.
5. Sim emits keys and typed arguments, not display text (ADR-0012 stands); generated proper names come from a name-generator definition in the ruleset.
6. A **canary ruleset** (test fixture, never shipped) with different keys, parameters and terrain list must keep generating, replaying and hashing correctly, enforced by tests; architecture tests forbid content-constant references in systems and rule constants in `Api`.
7. Vocabulary: *era pack* = content subset; *ruleset* = content + parameters + systems; *world* = ruleset + scenarios + presentation + AI profiles + localization.

## Consequences
+ A second world is a second `Ruleset` (plus modules if mechanisms differ), not an edit of the first world's code.
+ Content ids survive content edits (key table), enabling save compatibility (ADR-0016).
+ The "magic/runes/spirits" class of mechanics has an owner and an insertion point without a plugin framework.
− A mechanical refactor of the generator, goods, validator and tests now (about a medium task) in exchange for avoiding the same refactor across every M1.C system.
− Content authors reference keys, not constants, so typos become load-time errors rather than compile errors (mitigated by validation tests).

## Alternatives
Leave constants until the JSON pipeline (rejected: M1.C systems cement them). Full plugin/assembly-per-world architecture (rejected: no demonstrated need, contradicts ADR-0002's "modules are namespaces"). Open property bags for entities (rejected: loses type safety and determinism review).

## Status amendment (2026-12-12)
Accepted by the product owner on 2026-12-12 as the direction for world rulesets only. It does not approve a generic plugin framework, plugin discovery, reflection, scripting or open property bags. The `Ruleset` seam is introduced as far as C0/M1.C need it (economic parameters); no further code before a second ruleset exists.
