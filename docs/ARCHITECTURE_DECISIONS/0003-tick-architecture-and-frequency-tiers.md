# ADR-0003: Fixed-day tick with frequency tiers, staggered buckets, and phase ordering

- Status: Accepted
- Date: 2026-12-11

## Context
The game is a continuous simulation with pause/speed. Systems have very different natural frequencies. Doing everything every tick is infeasible at scale; doing it in monthly bursts causes spikes.

## Decision
- Base tick = **1 game day**; calendar of **12 × 30 = 360 days** internally (display layer maps to real calendars).
- Tiers: T0 daily, T1 weekly, T2 monthly, T3 quarterly, T4 yearly, T5 decadal/on-demand.
- Tiered work is **staggered**: entities are assigned to buckets (`id % K`), one bucket per tick, each bucket tracking its own elapsed `dt`.
- Systems receive `dt` (days); rates in data are per-year. Variable tick length per era is a future option (no rewrite needed).
- Each tick runs ordered **phases** (Input → Policy → Demography → RealEconomy → Finance → Society/State → External → Integration → PostTick). Order is documented per system and change-controlled.
- Wall-clock decoupling: host accumulates real time × speed; renderer never drives ticks.

## Consequences
+ Flat CPU profile; fast-forward is just more ticks; deterministic order.
− Staggering introduces within-month time skew between entities; acceptable, bounded by bucket count, tested for aggregate consistency.
− A 360-day year ≠ historical calendars; mapping is presentation-only.

## Alternatives
Pure event-queue simulation (rejected: hard to reason about for aggregate economics); monthly turn (rejected: contradicts hybrid real-time vision); variable fixed-step per era now (deferred).
