# ADR-0008: JSON, schema-validated content definitions; declarative conditions/effects; data-first modding

- Status: Accepted
- Date: 2026-12-11

## Context
Content volume (eras, goods, laws, events) dominates cost. Mods are desired. Determinism and API stability limit code-level mods.

## Decision
- Definitions (goods, recipes, buildings, techs, institutions, laws, needs, events, eras, name generators, scenarios) are **JSON** files with **JSON Schemas** validated in CI and at load; loader emits immutable `Def` tables with interned keys (ADR-0005).
- **Conditions and effects** are typed expression trees interpreted deterministically by the sim; not a general scripting language.
- **Layering**: base → era/DLC packs → mods, with explicit `replace / merge / patch` operations and conflict reports. Content declares the content-schema version it targets.
- Code-level scripting is **deferred** until post-1.0 API stabilization; if added, a sandboxed deterministic interpreter with execution budgets.
- Localization strings are separate `.po` files keyed by content keys.

## Consequences
+ Designers iterate without recompiling; modders have a real surface; content validated early.
− Data-model changes require migration tooling for content; expression language must be designed carefully (kept minimal, extended by need).
