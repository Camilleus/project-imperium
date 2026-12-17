# ADR-0021: One AI orchestrator for every session, and a persisted AI configuration

Status: accepted (TEON-0161).

## Context

TEON-0160 made the AI run, but only in spectator sessions, with parameters baked into the client. A player session left every AI country static, and a loaded game could not know which policy had produced its future.

## Decision

1. **One orchestrator, both modes.** `AIOrchestrator` is the only code that calls policies. Player and spectator sessions differ only in who holds grants. A country is eligible when an AI controller holds a Sovereign grant on it and no human controller does; eligibility is recomputed every pass; each country is evaluated at most once per tick, in ascending country then controller order. Observers hold no grants and cannot be eligible.
2. **Lifecycle.** Decisions happen before a tick's Input phase and only inside `Advance`. Paused time decides nothing; `SimHost.Advance`, `Replay`, `SaveGame.Load` and the history browser never reference the orchestrator. The result depends only on the tick count.
3. **Same pipeline.** Proposals go through `Submit`: authorization, validation, request-ordered queue, command log. Refusals are kept as `AIRejection` (tick, controller, country, policy, reason); a policy that throws or speaks for another controller is an `AIFault`. Neither mutates anything.
4. **Configuration is host state, saved, not hashed.** `AIConfiguration` = policy id, policy version, named integer parameters, decision interval, or `off`. It lives on `SimHost`, applies to all AI-governed countries, and is not in the state hash because everything it already caused is in the command log and hash; it matters only for the future.
5. **Save format 3** adds one line, `ai <configuration>`, after `hash`. Version 2 saves still load with a documented meaning: a player save loads with AI `off` (that is what ran), a spectator save loads with the default adaptive tax (that is what ran). An unknown policy, an unsupported version, missing or extra parameters, or out-of-range values make the load fail with a message; nothing is substituted. Versions 1 and 4+ are refused.
6. **Defaults.** `NewWorldOptions` worlds start with AI `off` in player sessions and adaptive tax in spectator sessions (API behaviour unchanged for existing callers). The client sets adaptive tax for new player games unless the player unticks "AI governs the other countries".
7. **Country choice** is a logged setup step (`PlayerSetup.ChooseCountry`): the human takes the chosen country and the AI controller that governed it takes the human's original one, so no country is left ungoverned.

## Consequences

- Command order inside a tick is part of the record (request and event ids), so the order is fixed; commands to different countries commute, so a different order gives the same world but a different hash.
- Policy state would have to be saved if a future policy had memory; today's policy is a pure function of the observation and the tick.
- The ai line is not covered by the save checksum (which protects the command list); it is validated on load instead.
