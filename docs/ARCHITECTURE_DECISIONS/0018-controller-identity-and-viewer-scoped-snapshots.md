# ADR-0018: Controller identity for every actor and viewer-scoped snapshots

- Status: Accepted (amended)
- Date: 2026-12-12
- Evidence: `architecture/multi-world/MULTI_WORLD_ARCHITECTURE_AUDIT.md` F-19, F-20, F-21

## Context
ADR-0015 requires humans and AI to use the same validated command path and rejects lockstep partly because full-state clients leak hidden information. In code (`Api/Ids.cs`, `Simulation.cs:65,99`): `PlayerId` 0 means "AI-controlled / no player", but `Validate` rejects `Issuer <= 0` and requires `Controller == Issuer`, so a country with controller 0 can never be commanded — including by the scripted AI planned for M1.D. `ISimHost.Snapshot` has no viewer: every consumer receives the whole world. Fog of war is standard in the genre, and the planned fantasy expansion **The Rise of Nexara** (formerly Beyond the Walls) is built on controlled knowledge. Both points change `Command.Issuer`, the command-log format and the `ISimHost` signature — contract-level changes that get more expensive with every command, client screen and test added.

## Decision
1. Every actor that can issue commands has a **`ControllerId`** (positive) and a **kind**: human, AI, or (later) other world-defined kinds. "Uncontrolled" is a separate state with no controller. Validation checks that the issuer *controls the target*, never that the issuer is a human.
2. Scripted and world-specific AI are controllers of kind AI that call `Submit` and read snapshots like any client; they have no privileged access. Per-ruleset AI profile *selection* is data (ruleset); strategies are host-side code.
3. `ISimHost` exposes `Snapshot(viewer)`. In M1 the content is identical for every viewer (full information) and the host contains the single filtering point. Hidden-information categories are added later by filling the viewer-scoped snapshot differently, not by changing the contract.
4. The command log records issuer `ControllerId` (already recorded as `PlayerId`); the log format is unchanged apart from the identity header of ADR-0016.

## Consequences
+ AI is a first-class, rule-bound, replayable controller; M1.D does not have to invent an issuer.
+ Secret-knowledge and fog-of-war designs need no API break.
+ World-specific actors (e.g. a spirit controller) fit the same model.
− One-time churn in `Api` (Issuer type/semantics, `Snapshot(viewer)`), `Host`, client bridge and tests; small at current size.
− Risk of over-design if viewer scoping grows speculative filters: M1 implements none.

## Alternatives
Keep `PlayerId` 0 as "AI" and special-case it in `Validate` (rejected: weakens the "issuer controls target" rule exactly where AI is most numerous). Global snapshot plus later client-side hiding (rejected: information leak, contradicts ADR-0015 rationale). Separate API for AI (rejected: breaks parity and replay).

## Status amendment (2026-12-12)
Accepted by the product owner on 2026-12-12 with the model of `implementation/M1B_INTEGRATION_REVIEW.md` §3.2: controller identity separate from controller kind (human, AI, system), country ownership and grants; System commands only from the authoritative host; AI enters only through `Submit`; control changes are logged commands; `Snapshot(viewer)` without fog of war in M1.
