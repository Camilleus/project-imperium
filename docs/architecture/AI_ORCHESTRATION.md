# AI orchestration (TEON-0161)

Decision record: [ADR-0021](../ARCHITECTURE_DECISIONS/0021-ai-orchestration-and-persisted-ai-configuration.md).

## Which AI exists

One policy: **`adaptive-tax` v1** (`AdaptiveTaxPolicyAI`). Every `cooldown` (30) ticks it looks at its own country's economy view only and may move the wage tax by one step (2.5 points) inside [`min`, `max`] = [5 %, 20 %]: lower when needs are met below 65 %, higher while needs are at least 80 % and the treasury is under three ticks of wages, and back into the band if outside it. That is the whole of the AI. It does not set public spending or government purchases, and nothing else (war, diplomacy, reforms, rulers, religion, culture) has an AI because those mechanics do not exist. `TaxPolicyAI` (fixed target) is a helper and is not selectable from a save.

## Who is evaluated

| Controller | Evaluated by AI? |
|---|---|
| Human with a Sovereign grant | never; a country any human rules is skipped even if an AI also holds a grant on it |
| AI controller with a Sovereign grant | yes, once per tick per country, if the configuration is on and the tick is a multiple of the interval |
| Observer | never (no grants) |

Eligibility is recomputed every pass, so a country handed to a human mid-game stops being evaluated that tick.

## One tick

1. (`AIOrchestrator.Advance` only) the pass: each eligible country, ascending, decides from `SnapshotFor(its controller)`; a proposal is submitted through `ISimHost.Submit`.
2. `SimHost.Advance(1)` runs the tick: queued commands (human and AI, in request order) are validated again and applied in the Input phase, then production, markets, consumption, monthly steps.
3. Results are drained; AI results are tallied, refusals recorded, others returned to the caller.

Because the pass lives inside `Advance`, pausing stops decisions; because `SimHost.Advance`, `Replay`, `SaveGame.Load` and the history browser do not reference the orchestrator, nothing replays AI.

## Configuration and saves

`AIConfiguration` (policy id, version, parameters, interval, or `off`) is validated on creation and on load, serialised canonically (sorted keys), and saved on the `ai` line of save format 3. See [WORLD_IDENTITY_AND_SAVE_COMPATIBILITY](../implementation/WORLD_IDENTITY_AND_SAVE_COMPATIBILITY.md).

## Limits

One configuration for all AI countries; no per-country or per-controller overrides; no way to change the configuration from the UI after the game starts (only the new-game checkbox); policies must be stateless or their state would have to be saved.
