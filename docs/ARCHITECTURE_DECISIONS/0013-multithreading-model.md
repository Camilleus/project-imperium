# ADR-0013: Sim thread + fork-join worker partitions with deterministic merge

- Status: Accepted
- Date: 2026-12-11

## Context
Parts of the simulation parallelize naturally (per province, market, state). Determinism (ADR-0004) forbids data races and order-dependent reductions. Godot's scene tree is main-thread-only.

## Decision
- Threads: **main** (Godot/UI), **sim** (owns `SimState`, runs the tick), **workers** (pool, default `min(physicalCores−2, 8)`), **I/O** (saves/logging).
- Parallel systems follow **fork-join per phase**: partition by a documented key; workers read frozen state and write only to partition-local delta buffers; the sim thread merges buffers in partition-ID order and applies.
- No locks in hot paths; no shared mutable state during a parallel region; RNG streams per partition.
- Single-thread mode is always available and must produce identical hashes (CI-tested).
- Snapshots are built on workers and swapped atomically for the client.
- Use plain `Task`/custom lightweight pool initially; no engine job system dependency.

## Consequences
+ Scales with cores, deterministic, simple mental model.
− Delta-buffer design adds code; systems with cross-partition interactions stay serial (cheap ones) or use two-phase protocols.
