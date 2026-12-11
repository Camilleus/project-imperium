# ADR-0009: Sectioned binary save container with per-section versions and explicit migrations

- Status: Accepted
- Date: 2026-12-11

## Context
Saves must be fast, compact, versionable for years, resilient to content/mod changes, and verifiable.

## Decision
- Container: header (game version, content-schema version, mod list, seed, calendar, thumbnail), content-key table, then **one section per module**, each with `Version`, compressed (zstd or Brotli) and checksummed.
- Modules implement explicit `ISaveSection` read/write of columnar arrays. **No reflection-based object-graph serialization.**
- Migrations are per-section pure functions `vN → vN+1`; a fixture save per released version is migrated in CI.
- Derived data is not saved; rebuilt in `Rebuild()`; debug mode asserts rebuilt == original.
- Autosave: snapshot at tick boundary (copy-on-write or brief pause) then background write.
- Debug: headless tool dumps any save to JSON for diffing.
- No database engine; single-file saves.

## Consequences
+ Fast load/save, small files, controlled evolution, diffable debug exports.
− Hand-written serializers (boilerplate; mitigated by source generators later if justified by measurement).
