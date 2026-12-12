# Multi-World Architecture Readiness

| Document | Purpose |
|---|---|
| [Product identity](../../product/PRODUCT_IDENTITY.md) | Official base-game name and naming layers |
| [Expansion catalogue](../../product/EXPANSIONS.md) | Canonical future expansions and archived working titles |
| [MULTI_WORLD_ARCHITECTURE_AUDIT](MULTI_WORLD_ARCHITECTURE_AUDIT.md) | Evidence-based audit of the repository (findings F-01…F-33, hardcoded assumptions, score) |
| [MULTI_WORLD_ARCHITECTURE](MULTI_WORLD_ARCHITECTURE.md) | Target architecture: ruleset boundary, identity, compatibility, presentation |
| [EXPANSION_COMPATIBILITY_MATRIX](EXPANSION_COMPATIBILITY_MATRIX.md) | System × world readiness (R / P / N / –) with reasons |
| [MULTI_WORLD_ROADMAP](MULTI_WORLD_ROADMAP.md) | Phase 0 (before M1.C) → Phase 3 (long-term) with triggers |
| ADRs | [0016 identity](../../ARCHITECTURE_DECISIONS/0016-world-identity-and-compatibility-manifest.md), [0017 ruleset boundary](../../ARCHITECTURE_DECISIONS/0017-ruleset-boundary-and-world-composition.md), [0018 controllers and viewers](../../ARCHITECTURE_DECISIONS/0018-controller-identity-and-viewer-scoped-snapshots.md), [0019 presentation](../../ARCHITECTURE_DECISIONS/0019-world-visual-profiles-and-presentation-tiers.md), [0020 product identity and expansion canon](../../ARCHITECTURE_DECISIONS/0020-product-identity-and-expansion-canon.md) |

## Final report

### 1. Readiness score
**43 % (4.3 / 10)** — *retrofit-risk-adjusted foundation coverage*: ten foundations scored 0–4 by what is implemented and test-enforced (design-only counts ≤ 1), weighted by cost of adding them after the first playable release. It does not measure features or content. With the five changes in §3 the same method projects to ≈ 70 %. Breakdown: audit §6.

### 2. Ten most important risks
1. No world/ruleset identity in options, snapshot, command log, hash or save design — content divergence is undetectable (F-22, F-23, F-24).
2. Content constants inside `Imperium.Sim` about to be copied into every M1.C system (F-07, F-08, F-25).
3. Save format frozen in M1.G without ruleset, module, pack-hash and sim-version fields (F-24).
4. Global snapshot with no viewer: fog of war and secret knowledge become an API break (F-20).
5. AI controllers have no legal issuer (`Issuer <= 0` rejected) — M1.D will improvise (F-19).
6. Population identity designed as one culture + one religion; no species concept (F-30, F-31).
7. No scheduler/system registry: a world cannot add or drop a mechanism without editing the central tick (F-05, F-14, F-15).
8. Display strings and name tables produced inside Sim, contradicting ADR-0012 (F-10, F-29).
9. Rule limits duplicated between `Sim` and `Api` (F-09); RNG stream ids as central numeric constants (F-04).
10. Client visual choices are static C#; the only profile mechanism is an unmerged prototype covering mood, not geometry/species/UI (F-27, F-28).

### 3. Five most valuable changes before M1 progresses
1. `WorldIdentity`/`ManifestHash` into state hash, snapshot, command-log header, headless output; save header follows in M1.G (ADR-0016).
2. `Ruleset` passed to `Simulation.Create`; content resolved by key to dense ids; rule parameters out of constants (ADR-0017).
3. Controller identity incl. AI as a legal issuer, and `Snapshot(viewer)` (ADR-0018).
4. Architecture tests + canary ruleset that keep (2) honest (roadmap 0.5, 0.6).
5. Population classes as a ruleset list and a decision note on identity dimensions before any cohort table (roadmap 1.1, 1.8).

### 4. Do not implement now
Species, magic, runes, spirits, fantasy content; plugin framework or reflection discovery; scripting; open property bags; generalized topology or "agent" abstraction; non-monetary ledger; migration infrastructure; per-world assemblies; JSON pipeline before M2 (only the seam).

### 5. Can M1 proceed safely?
Yes. The kernel is world-agnostic and tested; nothing needs a rewrite; M1.B–M1.E can continue. Do Phase 0 **before M1.C starts** and carry identity into M1.G's design. The unsafe path is not "continue M1" but "continue M1.C/M1.G without the seams".

### 6. Sequence
Phase 0 (before M1.C) → Phase 1 (during M1/to 1.0: key-resolved systems, save identity, scheduler, name/loc cleanup, presentation lookup, identity decision) → Phase 2 (per committed expansion: packs, two-tier compatibility, save lineages, module seam, visibility, population kinds, presentation packs) → Phase 3 (mods, scripting, transport, generalizations only on triggers). Details: roadmap.

### 7. Implemented vs planned vs assumed
- **Implemented:** world-agnostic kernel and determinism tooling; enforced layering; validated command path with log/replay; in-process host; immutable snapshots; one-look Godot shell; 1160 passing tests.
- **Planned (documents/ADRs only):** scheduler/phases, modifiers, policy/stats views, JSON content and pack layering, save container, localization, cohorts, laws/institutions, AI controllers, client map shader approach.
- **Assumed / proposed here:** everything in the architecture document and ADRs 0016–0018; the 70 % projection; the two-tier compatibility policy; that W2–W4 mechanics are expressible as ruleset data plus first-party modules (untested until a second world exists — the canary ruleset tests only the seam, not that claim).
