# ADR-0006: Inter-system communication via state reads, policy/stats views, commands and typed events

- Status: Accepted
- Date: 2026-12-11

## Context
Systems are tightly coupled in reality (economy ↔ politics) but must remain loosely coupled in code, acyclic, testable and deterministic.

## Decision
Five mechanisms, each with one purpose:
1. **Read-only state/Stats views** for facts flowing upward (lower-layer aggregates).
2. **Policy views and resolved modifier tables** for rules flowing downward; compiled once per change/period into dense tables; lower layers never evaluate laws or political rules.
3. **Typed events** (struct, ring-buffered) for "something happened"; delivered at phase boundaries in publication order; carry cause/provenance IDs; never carry mutable references.
4. **Commands** (the same type for player, AI and internal requests) for changing state; validated and applied at defined points in the Input phase.
5. **Condition/Effect interpreter** for data-defined reactions (content events), not a general scripting engine.

Forbidden: same-layer direct dependencies, service locators/reflection, shared mutable singletons, events with side-effecting callbacks.

## Consequences
+ Dependency graph stays acyclic; cause-and-effect is traceable (provenance → "why?" tooling); AI and player use identical rules; replay = seed + command log.
− Indirection; one-tick latency for some reactions (accepted, documented per system).
