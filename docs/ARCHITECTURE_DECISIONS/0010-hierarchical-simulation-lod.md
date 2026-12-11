# ADR-0010: Hierarchical simulation level-of-detail (Tier A/B/C) by importance, with conservation on transitions

- Status: Accepted
- Date: 2026-12-11

## Context
80+ political entities, 10⁴ settlements and thousands of enterprises cannot all be simulated in detail; yet distant regions must stay coherent and promotable.

## Decision
- Entities (states, cities, markets, cohorts, enterprises) have a **simulation tier**: A detailed, B standard, C aggregate. The tier is a deterministic function of an **importance score** (player focus/pin, strategic relevance, size, proximity to events), re-evaluated at T4/T5 or on events.
- LOD changes **resolution, never rules**. Aggregate models are calibrated against detailed ones by calibration scenarios with documented tolerances.
- Demotion aggregates with conservation of population, money and stocks; promotion refines with seeded deterministic sampling consistent with aggregates. Both tested for conservation and bounded round-trip drift.
- Players may pin regions at higher tier within a performance budget.
- Detailed-city mode count capped (default 3–5).

## Consequences
+ Scales cost with relevance; keeps world coherent.
− Calibration effort and complexity at tier boundaries; mitigated by deferring B/C until MVP proves A.
