# ADR-0004: Deterministic simulation via fixed-point numerics, counter-based RNG and ordered iteration

- Status: Accepted
- Date: 2026-12-11

## Context
Reproducible bugs, regression baselines, replays and balance sweeps require determinism. IEEE-754 results of transcendental functions and JIT/compiler differences can differ across OS/CPU (x86_64 vs arm64), and thread scheduling can reorder reductions.

## Decision
1. State and decision logic use **integer/fixed-point**: `Fixed` (Q32.32 in `long`), `Money`/`Quantity` (scaled `long`), permille ints. `float`/`double` banned in `Imperium.Sim` by analyzer; allowed in presentation and offline tools.
2. Needed non-linear functions (log, exp, sqrt, fixed-exponent pow) are implemented in Core with integer/table methods.
3. RNG: single splittable counter-based generator; streams derived from `(worldSeed, systemId, tick, partitionId)`; no global/shared RNG.
4. All iteration by ascending ID or sorted order; no dictionary/hash-set iteration order dependence; tie-breaks by ID.
5. Parallel work writes to partition-local buffers merged in partition order (ADR-0013).
6. CI compares per-module state hashes across Linux/Windows/macOS and 1 vs N threads.

## Consequences
+ Bit-exact reproducibility, cross-platform replays, replay and regression baselines (multiplayer architecture: ADR-0015, authoritative host; lockstep not pursued).
− Developer friction (fixed-point ergonomics, overflow care → checked arithmetic in debug), some modelling formulas need re-expression.
− Overflow risk: ranges documented per type (Money max ≈ 9.2e15 units at 1e-3 scale); checked in debug/tests.
Fallback if too costly: "deterministic per platform" requires an amendment ADR.
