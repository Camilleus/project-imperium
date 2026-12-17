# Spectator mode (TEON-0160)

A spectator session watches the **same** simulation a player would rule. There is no second engine and no second world: the observer is one more controller of the existing model, and the countries are run by the AI that already exists.

## 1. Player Mode and Spectator Mode

| | Player | Spectator |
|---|---|---|
| Created with | `NewWorldOptions(seed, n, players)` | `NewWorldOptions(seed, n, [])` with `Spectator = true` |
| Controllers | one Human per player (country *i+1*), AI for the rest | AI for every country, plus one **Observer** with no grants |
| Who may command | the grant holder of each country | nobody from outside; only the AI, through `Submit` |
| Who drives the AI | `AIOrchestrator` (since TEON-0161), unless the player switched AI off: then AI countries keep their starting policy | `AIOrchestrator`, one pass per tick |
| View | `SnapshotFor(human)`: own country in full | `SnapshotFor(observer)`: every country's economy; no `Self` relation |
| History | public events + own country's policies | all events |

The observer is a controller *kind* (`ControllerKind.Observer`), not a country with zero rights. It is registered at world creation (after every AI id, so it costs no tick and is part of the state hash). It holds no grants and `GrantControl` to it is refused. Every command it submits fails in the host's ordinary authorization (`Reject.NotAuthorized`) before it can be queued or logged. Nothing in the client's UI is relied on: the spectator panel has no command control, and the smoke test submits a command anyway to prove the host refuses it.

Saves record the mode (`players spectator`); loading rebuilds the observer by constructing the same world. Old saves are unaffected.

> TEON-0161: the orchestrator is now shared by both modes and its configuration is saved; see [AI_ORCHESTRATION](AI_ORCHESTRATION.md). Sections below that say player-mode AI is inert describe TEON-0160.

## 2. Autonomy: what actually runs

Two different things, kept apart:

1. **Mechanics that run without commands.** Production, wages, markets, consumption, public payout, demography, dividends. They need no controller, never did, and run identically with zero humans (tested: a spectator world runs for 50 years).
2. **Decisions.** The only existing decision-maker is `AdaptiveTaxPolicyAI`: every 30 ticks it may lower or raise the wage tax by 2.5 points inside 5–20 % from the country's own economy view. Spending, government purchases, wars, diplomacy, reforms, succession, religion and culture have **no AI** because the mechanics do not exist (or, for spending and purchases, no policy has been written). Those countries keep the starting values. The observer panel states this on screen.

### AIOrchestrator

`Host/AI/AIOrchestrator.cs` finds each AI controller and its Sovereign grant (ascending controller id, then country), builds one policy per country, and per tick does `Decide()` then `Advance(1)`:

- a policy sees only its own `SnapshotFor(controller)`; it returns a command or nothing;
- a command is submitted with the same `Submit` a human uses: validated, queued in request order, applied at the Input phase, logged;
- no decision is not an error and no world progress is invented; there are no random choices anywhere;
- a policy that throws is recorded as an `AIFault` (counted, kept) and skipped; the world continues; the client pauses and shows the fault;
- the result depends only on the number of ticks, not on how calls are split (tested);
- **replay and load never call a policy**: `SaveGame.Load` replays logged commands through `Replay`; the orchestrator is built afterwards for the future.

Not saved: which policy set drove the game. Loading with a different set changes only the future (TEON-0057-W).

## 3. Time

One deterministic tick engine. The clock (`SimClock`) turns wall time into a whole number of ticks per frame; speeds 1–5 are 1, 2, 5, 15 and 60 days per second; at most 8 ticks per frame, so if the machine cannot keep up the surplus is dropped, never queued or rendered frame by frame. Speed changes keep the fractional carry, pause clears it. Ticks are executed synchronously on the main thread in `HostBridge.Step`, so they cannot overlap. Separate buttons advance the paused world by a day, a month or a year. "Pause when something is recorded" stops after the first recorded event of the span just run.

Any exception during a tick, and any AI fault, pauses the clock and puts the message in the top bar instead of continuing silently.

## 4. Spectator and the historical atlas

The timeline bar, history tab and past political map from TEON-0159 are unchanged and work in both modes; the observer reads all events through the same `IHistoryBrowser`. Browsing never changes the world, and Play while looking at the past first returns to the present. Depends on PR #25 (TEON-0159); nothing was copied.

## 5. Not here

Strategic AI, wars, diplomacy, rulers, religion, culture, random events, narrative, multiplayer spectating, per-country policy selection. Observed autonomy results and what they imply are in [TEON-0160_REPORT](../implementation/TEON-0160_REPORT.md).
