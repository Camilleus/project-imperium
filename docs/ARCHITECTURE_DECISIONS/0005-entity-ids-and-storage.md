# ADR-0005: Typed dense entity IDs, never reused; struct-of-arrays tables; interned content keys

- Status: Accepted
- Date: 2026-12-11

## Context
We need a world-wide identification strategy that is compact, cache-friendly, safe at compile time, stable across saves, and works for 10⁵–10⁶ entities.

## Decision
- One **typed ID struct per entity kind** (`ProvinceId`, `StateId`, …) wrapping an `int`. IDs are allocated monotonically, **never reused** within a save.
- Storage per kind: `Table<T>` (struct-of-arrays columns) indexed by ID with an alive bitset; tombstones for removed entities; optional compaction with remap at defined points.
- References between entities are IDs, never object references, so state serializes as arrays and snapshots are cheap.
- Content definitions are addressed by stable string keys (`good.iron_ore`) in data and interned to dense `DefId<T>` at load; saves store the key table so content reordering/mods do not corrupt saves.
- Hex coordinates: axial packed `int`; hex→province→region→owner as dense int arrays.
- Persons are individual entities; population is cohorts (not persons).

## Consequences
+ Compile-time kind safety; fast iteration; trivial serialization; stale refs detectable; chronicle may reference dead entities safely.
− Tombstones grow tables over very long games (mitigated by compaction passes and cohort merging).
− Cross-save entity identity not preserved (not required).
