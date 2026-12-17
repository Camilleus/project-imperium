# The Eons of Nations — Intelligence Architecture

Status: Proposed architecture proposal. Date: 2026-12-12.

Companion documents:

- [M1 implementation plan](M1_IMPLEMENTATION_PLAN.md)
- [M1 repository state](M1_REPOSITORY_STATE.md)
- [Simulation design](../SIMULATION_DESIGN.md)
- [Economy model](../ECONOMY_MODEL.md)
- [Political model](../POLITICAL_MODEL.md)
- [Authoritative host ADR](../ARCHITECTURE_DECISIONS/0015-authoritative-host-and-command-log.md)
- [Product identity](../product/PRODUCT_IDENTITY.md)
- [Expansion catalogue](../product/EXPANSIONS.md)

This proposal describes the AI architecture for The Eons of Nations and its future ruleset-driven settings. It does not alter the current M1 implementation. “Eons of Nexara” is retained only as a historical former title; Nexara is now the setting identity of The Rise of Nexara.

---

## 1. Executive finding

The project currently has a deterministic, engine-independent simulation core and an authoritative command host. It does **not** yet have a complete economy or an AI system.

The current implementation is suitable as a foundation for AI, because:

- `Imperium.Sim` contains the authoritative state.
- `Imperium.Host` validates commands and applies them during a deterministic Input phase.
- `Imperium.Api` exposes immutable snapshots and command contracts.
- state hashes and command-log replay already exist.
- cross-OS determinism and architecture boundaries are enforced.

The following are blocking gaps:

- M1.C production, labour, markets, consumption and demography are not implemented.
- M1.D public finance is incomplete: tax is now withheld from wages and the treasury is also drained by public spending; budgets and debt are still missing.
- M1.G save/load is not implemented.
- C0 provides positive `ControllerId` values for human and AI controllers; the remaining gap is AI decision-making, not controller identity.
- there is no general AI decision scheduler, strategic planner, personality, memory or provider abstraction; the first deterministic policy slice is now implemented outside the simulation.
- diplomacy, military, most politics and trade do not yet exist.

No LLM is required for M1. A deterministic controller can and should be the first implementation.

## 2. Repository audit

### 2.1 Implemented

| Area | State | Evidence |
|---|---|---|
| Deterministic core primitives | Implemented | Fixed-point, Money, Quantity, typed IDs, tables, RNG, state hashing |
| Determinism verification | Implemented | cross-platform reference/probe tests and architecture scans |
| World generator | Implemented | 4 countries demo, 24 provinces, 14 settlements, 12 goods |
| Map and world views | Implemented | immutable `WorldSnapshot` plus map/province/settlement/good views |
| Authoritative host | Implemented | submit, validate, Input-phase apply, command results and log |
| Human command path | Implemented | `SetTaxRate` validation and replay |
| Host/snapshot/client layering | Implemented | architecture tests enforce assembly boundaries |
| Headless runner | Implemented | deterministic text and 20-year CI scenarios |
| Godot client shell | Implemented | menu, map, panel, speed controls and smoke mode |
| AI controller infrastructure | Implemented | C0 registers positive AI controllers, grants country control and routes AI commands through the normal host path; decision policies are a separate layer |
| Command replay | Implemented | seed plus `CommandLog` reproduces state hash |

### 2.2 Partially implemented

| Area | Current implementation | Missing work |
|---|---|---|
| Economy | placeholder daily treasury accrual | production, labour, consumption, markets, ledgers |
| Public finance | one tax rate and treasury amount | budgets, taxes from economic bases, spending, debt |
| Population | one settlement population integer | cohorts, classes, births/deaths, migration |
| Country/controller identity | Implemented | dedicated positive `ControllerId`, controller kind, grants and viewer-scoped identity; personality and decision quality remain future AI layers |
| Save/load | command log in memory | binary sections, restore, migrations, snapshot persistence |
| LOD | world static data only | per-state/market/entity tiers |
| Multiplayer | in-process authoritative host | networking, reconnect, server authority, desynchronization handling |

### 2.3 Documented but not implemented

Production chains, enterprises, labour, markets, trade, logistics, real demography, law, legitimacy, groups, dynasties, diplomacy, warfare, technology, religion, cities and full save/migration architecture are primarily design documents. They must not be treated as operational systems.

### 2.4 Experimental or unvalidated

- 1000-seed world generation sweeps were used to repair world validator defects.
- the economy prototype/trade behavior in `Imperium.DeterminismProbe` remains separate and must not be used as the M1 economy implementation.
- cross-OS `Godot` smoke was not the core determinism proof.
- public finance, politics, war and diplomacy have no measured implementation quality yet.

## 3. Verified C0 boundary and first-controller correction

The earlier proposal's statements that AI countries use `null/0` controllers and that AI command issuance is unavailable are stale. C0 now supplies:

- positive, stable `ControllerId` values;
- `ControllerKind.Human` and `ControllerKind.Ai`;
- host-owned controller registration and country grants;
- `ISimHost.SnapshotFor(viewer)` as the viewer boundary;
- `ISimHost.Submit(ControllerCommand)` for both human and AI issuers;
- host validation, Input-phase execution, command logging and command replay.

The current boundary was verified in `Imperium.Host.SimHost`, `Imperium.Api.ISimHost`, `Commands.cs`, `Snapshots.cs` and the controller host tests. AI can therefore use the same authenticated command path as a human. It cannot call `SubmitSystem`, receive `ServerSnapshot`, or mutate `Imperium.Sim.Simulation` through the public controller contract.

The distinction is important:

| Layer | Status after this milestone |
|---|---|
| AI controller identity and grants | Existing C0 infrastructure |
| AI observation and proposal contracts | Implemented in `Imperium.Host.AI` |
| Deterministic tax decisions | `TaxPolicyAI` (fixed target) and `AdaptiveTaxPolicyAI` (reads own `CountryEconomyView`) |
| Strategic scheduling and long-term planning | Not implemented; future work |
| Economic, political, diplomatic and military domain AI | Not implemented |
| Personality, competence and persistent memory | Design only |
| LLM/provider integration | Design candidates only; no dependency or runtime calls |

## 4. Minimal implemented AI contracts

`AIController` obtains a `WorldSnapshot` only through `SnapshotFor(ControllerId)`, selects the assigned country's `CountryView`, and passes an immutable `AIObservation` to an `IAIDecisionPolicy`. The observation contains the controller, country, tick, state hash, world identity and own-country view and, when the host provides it, the own-country `CountryEconomyView`; it does not contain a server snapshot or another controller's grant data.

The policy returns an `AIDecision`: an explainable rationale plus an optional `ControllerCommand`. `AIController` checks the decision identity and command issuer before calling the ordinary `ISimHost.Submit` method. `TaxPolicyAI` is deterministic, uses an explicit basis-point target, validates the existing tax limit and returns a no-op when the rate is already correct. It has no Godot, LLM or simulation-state dependency. `AdaptiveTaxPolicyAI` observes need satisfaction, treasury and last-tick wage flow, moves tax in bounded monthly steps inside a soft band and holds inside a hysteresis band; see `TEON-0033-W_AI_COMPAT_REVIEW.md`.

Replay consumes the recorded accepted command log. It does not construct an AI controller or invoke policy code, so replay remains a deterministic simulation operation rather than a model rerun.

## 5. Future separation of AI concerns

Future personality, competence and memory must remain separate from authoritative simulation state:

- personality defines goals, preferences, risk appetite and behavior style;
- competence defines planning horizon, forecasting, evaluation, adaptation, diplomacy and risk-management quality;
- memory stores historical events, relationships, agreements, strategies and lessons learned.

None of these may reveal information outside the controller's authorized observation. Difficulty should primarily alter decision quality, not grant hidden economic or military bonuses. Any future provider, including the candidate Qwen, Phi or MiniCPM families, is advisory and optional: it may analyze observations or propose structured actions, but it must never mutate state, bypass validation, run during replay, or be required for baseline AI.

The next AI milestone should add deterministic scheduling and additional bounded domain policies only after the relevant authoritative simulation inputs exist. This milestone deliberately does not implement a strategic planner, full economy AI, memory, personality, networking or LLM integration.
