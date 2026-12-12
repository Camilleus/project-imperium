# RNG versioning requirements

Applies to `Imperium.Core.Random.Rng` (SplitMix64 + `Derive`). Related: ADR-0004, ADR-0009.

## Frozen behavior (algorithm version 1)

Any change to the following outputs is a **breaking change to save/replay compatibility**:

| Element | Contract |
|---|---|
| `NextUInt64` | SplitMix64: `state += 0x9E3779B97F4A7C15; mix(state)`. Verified against published vectors (seed 0 → `e220a8397b1dcdaf, 6e789e6aa1b965f4, …`). |
| `Derive(seed, system, tick, partition)` | `h = mix(seed ^ GAMMA); h = mix(h ^ system); h = mix(h ^ (ulong)tick); h = mix(h ^ partition)`. Negative ticks are reinterpreted as `ulong`. |
| `NextInt(bound)` | Rejection sampling with limit `2^64-1 - ((2^64-1) mod bound) - 1`, result `value mod bound`. The number of draws consumed depends on rejection. |
| `NextFixed01` | `NextUInt64() >> 32` as raw Q32.32 (range `[0, 1)`). |
| `Chance(n, d)` | `n <= 0` → false and `n >= d` → true, **both without consuming a draw**; otherwise `NextInt(d) < n`. |

Reference vectors live in `tests/Imperium.Core.Tests/Random/RngTests.cs` and were produced by the
independent implementation `tools/reference/rng_reference.py`. Changing a vector requires the process below.

## Rules

1. The number of draws a system consumes is part of its determinism contract: adding, removing or reordering a draw changes every later value of that stream.
2. Streams must be obtained through `Derive` per (system, tick, partition); a stream must never be shared between systems or carried across ticks.
3. `Rng` is a mutable struct: pass by `ref`; copying forks the stream.
4. A save file must record the RNG algorithm version (integer, currently `1`). Loading a save with a different version must be refused or routed to a migration, never silently accepted.
5. Changing the algorithm, a constant, the draw-consumption behavior of any method, or the `Derive` mixing order = new algorithm version (`2`):
   - needs an ADR amending ADR-0004;
   - old versions stay selectable for replay of old saves, or the save-format version is bumped with a migration;
   - the reference vectors for the old version stay in the test suite.
6. New methods are additive and must ship with reference vectors from the independent implementation before use in simulation code.

## Open item

The save format does not yet carry an RNG algorithm version (ADR-0009 is not implemented). Tracked in M0_1_PROGRESS.md.
