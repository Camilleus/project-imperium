# TEON-0160 — Spectator mode, autonomous world and historical observation: report

Status: **SPECTATOR MODE FOUNDATION IMPLEMENTED.** The world runs unattended on the real engine with the real (and only) AI, an observer cannot change it, and the atlas works for the observer. It is not a full Observer Mode in the Europa Universalis sense: the AI decides one thing (the wage tax), and 8–10 decisions are taken in the first months, after which every country idles. `AUTONOMOUS SIMULATION VALIDATED` is deliberately not claimed: the runs show the world is stable, not that it is healthy (§9).

Branch `feat/teon-0160-spectator-mode`, stacked on PR #25 (TEON-0159). Design: [SPECTATOR_MODE](../architecture/SPECTATOR_MODE.md).

## 1. Repository state before the work

- Main checkout `project-imperium` on `docs/multi-world-audit` with uncommitted docs: untouched. New worktree `project-imperium-history` reused (clean), new branch from PR #25's head.
- Open PRs: #13, #14, #17, #18 to `main`; #19/#20/#21 to #18; #22 → #21 → … → #24; #25 → #24. None merged, `main` = `371cfe2`.

## 2. PR #25

Open, draft, base `docs/teon-0158-economy-audit`, head `802e9ee48c0fa43be0827d647de6c96a2a058317` (unchanged since the report), mergeable. CI on that head: ubuntu, windows, macos, client-smoke, ticket-registry, probe-compare all success; one duplicate pull_request-event macOS job shows CANCELLED while its push-event twin succeeded. TEON-0160 depends on #25 and is stacked on it; nothing from it was copied.

## 3. Audit of controllers and AI

| Question | Answer (code at `802e9ee`) |
|---|---|
| Can every country have an AI controller? | Yes. `Simulation.Create` already gives every non-player country an AI controller with a Sovereign grant. |
| Can it run with no Human? | Yes. `Players = []` was already legal; nothing in Sim or Host needs a human. The client assumed `ControllerId(1)`. |
| Is AI run automatically each tick? | **No.** `AIController`/policies are a library; nothing in Host, Headless or Client called them. AI countries only held their starting policy. This is the central finding. |
| Does AI use the player's pipeline? | Yes by design: `AIController.SubmitDecision` calls `ISimHost.Submit`; authorization and validation are shared. |
| Deterministic? | Policies are pure functions of a viewer-scoped observation; no RNG, no wall-clock. |
| No available decision? | A policy returns a null command ("hold"); nothing happens. |
| Does the economy run without commands? | Yes (50-year runs). |
| Hidden dependence on the chosen country or player? | Client only: `Player = ControllerId(1)`, `Countries[0]` taken as "own" economy, economy view limited to `Self` countries. Fixed. |

Real AI scope: `AdaptiveTaxPolicyAI`, every 30 ticks, tax ±2.5 points inside 5–20 %. `TaxPolicyAI` is a fixed-target helper. Nothing else decides.

## 4. Architecture chosen

An Observer is a **controller kind** with no grants (not a country with zero rights, not a separate session object): authorization already denies everything to a controller without grants, so the host enforces it. One `AIOrchestrator` is the only caller of policies. Details and rejected options in the design doc.

## 5. Implemented

- `ControllerKind.Observer` (Sim and Api); `WorldParams.Spectator` / `NewWorldOptions.Spectator`; observer registered at creation; granting to an observer refused; `SimHost.ObserverController`.
- Observer view: economy of all countries in `SnapshotFor(observer)`; history visibility all events.
- Save/load: `players spectator`.
- `AIOrchestrator` (stable order, faults reported, results tallied, split-invariant) and `OrchestrationStats`.
- Host performance: state hash and economy snapshot cached per tick (they only change inside `RunTick`).
- Client: main menu mode choice; Spectator badge; `ObserverPanel` (country picker, figures, AI decision log, honest scope text, pause-on-event); speeds 1–5 (1, 2, 5, 15, 60 days/s); +1 day / month / year buttons for the paused world; Play returns to the present first; faults and tick errors pause the clock and show the message; `EventPause`; top bar wraps instead of overflowing.
- Smoke: `--smoke-spectator` (also a CI step) drives the real screen headless. [Screenshot](teon0160-screens/spectator.png): year 3, viewing year 1 month 7 in the past.

Not done: AI for anything but tax; player-mode AI opponents (TEON-0057-W); policy identity in saves; range/exact-date inputs (from TEON-0159); localisation; UI tests beyond the smoke; "Pause on importance ≥ Major" selector (the API takes a level; the UI exposes any-event only, and today no event above Minor exists apart from foundation).

## 6. Files

New: `Host/AI/AIOrchestrator.cs`, `client/ObserverPanel.cs`, `client/Logic/EventPause.cs`, `tests/Host.Tests/{SpectatorTests,AutonomyTests}.cs`, `tests/Client.Tests/SpectatorClientTests.cs`, `docs/architecture/SPECTATOR_MODE.md`, this report, screenshot.
Modified: `Sim/Commands.cs`, `Sim/WorldParams.cs`, `Sim/Simulation.cs`, `Api/Commands.cs`, `Api/SimHost.cs`, `Host/SimHost.cs`, `Host/HistoryBrowser.cs`, `Host/SaveGame.cs`, `client/{HostBridge,WorldScreen,MainMenu,Main}.cs`, `client/Logic/SimClock.cs`, `tests/Client.Tests/ClientLogicTests.cs`, `.github/workflows/ci.yml`, ticket registry and dashboard, `docs/README.md`.

## 7. Tickets

New feature `POST-M1.SPECTATOR` (hand-added; CLI cannot). TEON-0055-W (this work, SPECIFIED), TEON-0056-H (autonomy findings, deferred, requires TEON-0033-W), TEON-0057-W (AI opponents in player sessions and policy identity in saves, deferred). Existing TEON-0033-W (economic policy AI) and TEON-0013-W (tax AI) were reused, not duplicated; TEON-0050-W is the TEON-0159 ticket. Registry validates: 57 tasks, 29 features. The requested "Observer Time Controls", "Historical Atlas Integration" and "Long-running Validation" are covered by TEON-0055-W and TEON-0056-H rather than split further.

## 8. Tests (Linux, release)

`dotnet test Imperium.sln -c Release`: Core 278, Client 64, Architecture 358, Host 146, Sim 653 = **1499 passed, 0 failed** (new: Host 21, Client 6). Windows and macOS: CI matrix (see the PR). Godot headless: `--smoke-spectator` → `IMPERIUM_SPECTATOR_SMOKE OK mode=True unauthorised=True time=True ticks=61 observed=True past=True back=True`; the player smoke hash is unchanged (`893d8f3cf3aa07d9`).

| Requirement | Test |
|---|---|
| Session has observer, no human, no controlled country | `SpectatorSessionHasAnObserverAndNoHumanAndNoControlledCountry` |
| Observer commands refused, nothing changes, grant refused | `ObserverCommandsAreRefusedByAuthorizationAndChangeNothing` |
| All countries have AI; no human does not block | same + `SpectatorWorldRunsOnItsOwnThroughTheExistingAi` |
| Same seed, same result; split invariance | `AutonomousWorldsAreReproducibleAcrossRuns`, `SplittingTheTicksDifferentlyGivesTheSameWorld`, `TheNumberOfTicksFedToTheHostDecidesTheWorldNotHowTheyAreSliced` (random speeds and pauses) |
| Stable decision order | `DecisionsAreVisitedInStableControllerOrder` |
| Replay/load does not call AI; continuation identical | `LoadingReplaysTheLogAndNeverCallsAPolicyThenContinuesIdentically` |
| Faults reported, world runs; no decision is fine | `AFaultyPolicyIsReported…`, `AnAiThatHasNothingToDo…` |
| Time: no loss on speed change, pause, cap | `ChangingSpeedLosesNoTime…`, SimClock tests (5 speeds) |
| History: observer reads all, browsing changes nothing, return identical | `ObserverReadsHistoryInFullAnd…`, `SpectatorBrowsesThePastAndComesBackToTheSameWorld` |
| Session mode survives save/load | the load test asserts `Spectator` and the observer |
| UI: pause/play, speed, change watched country, atlas | `--smoke-spectator` on the real screen (not xunit) |

Not tested automatically: the chronicle jump from the observer panel (covered by TEON-0159 logic tests and the screen smoke's past/present), Windows/macOS Godot.

## 9. Autonomous runs (4 countries, adaptive tax AI, no input; Linux release)

Short sweep runs in the suite; 10/20/50 years with `IMPERIUM_LONG=1`. No faults, no rejects, no exceptions, in any run; the 10-year run of seed 1 and the 3-year run of seed 4 reproduce bit-identically.

| Seed | Years | Time | AI decisions asked | Commands (all accepted) | Population | Needs met | Treasuries (sum) | Mean tax | Troubled |
|---|---|---|---|---|---|---|---|---|---|
| 1 | 1 / 10 / 20 / 50 | 0.2 / 2.6 / 4.7 / 10.9 s | 1 440 / 14 400 / 28 800 / 72 000 | 8 | 21 456 → 20 986 / 19 870 / 19 582 / 19 192 | 70 / 78 / 80 / 81 % | 1 255 → 29 918 / 32 615 / 32 972 / 33 115 | 5.0 % | 0 |
| 2 | same | 0.5 / 2.2 / 4.6 / 12.5 s | same | 10 | 25 617 → 24 881 / 21 654 / 20 296 / 18 014 | 60 / 72 / 72 / 77 % | 927 → 36 315 / 38 864 / 37 783 / 38 279 | 5.0 % | 0 (1 at 2 y, transient) |
| 3 | same | 0.2 / 2.7 / 7.5 / 13.9 s | same | 8 | 19 635 → 19 331 / 18 002 / 16 953 / 16 093 | 71 / 74 / 76 / 77 % | 1 247 → 28 968 / 25 725 / 23 165 / 24 739 | 7.5 % | 0 |

"Troubled" = needs met < 50 % or treasury ≤ 0. Findings, reported and not tuned: (a) **all AI commands happen in the first months** (tax cuts toward the 5 % floor, then the policy holds forever); (b) **population falls** 7–30 % over 10–50 years in every seed; (c) **employment stays at 33–41 % of the workforce** (the start reading of 0 % is the state before the first tick); (d) **treasuries grow to 23–39 thousand and are never spent** because no AI sets spending or purchases; (e) needs satisfaction rises from the first year's dip. None of this is a defect of the orchestrator; it is what M1 economics plus a tax-only AI do. TEON-0056-H asks the owner to decide which are intended.

## 10. Benchmarks

8 countries, 360 ticks: 0.2–0.3 s plain, 0.6 s with every AI asked every tick (about 0.13 ms per decision); unattended speed about 1 600–1 900 ticks per second for 4 countries with the AI, so speed 5 (60/s) uses roughly 3–4 % of one core. Caching the hash and economy snapshot per tick removed the repeated copies each AI snapshot used to make. The clock caps at 8 ticks per frame; a dropped surplus is the intended "do not render every intermediate frame".

## 11. Limits

The AI is tax-only. Player sessions still have inert AI countries. The observer sees everything (full information) which is a product choice, not a security boundary: multiplayer spectating needs its own scoping (ADR-0018 direction). Policy configuration is not in saves. Speeds above 5 are not offered; the engine does about 1 700 ticks/s so a speed 6 (for example 300/s) would be feasible if wanted. The orchestrator runs on the main thread; at very high speeds the frame time rises.

## 12. Open problems

- Autonomy findings above need an owner decision (TEON-0056-H).
- A save made by a spectator session cannot be loaded by earlier builds ("players spectator" is not a number); that is intended but undocumented in the save format ADR.
- The UI was checked at 1600×900 only.
- `GrantControl` to an observer is refused with `NotAuthorized` rather than a dedicated reason.

## 13. Next loop

1. Owner decision on the findings; TEON-0033-W (economic policy AI: spending and purchases) so countries do something after month three.
2. TEON-0057-W: AI opponents in player mode, policy identity in saves.
3. Importance selector and range input in the UI; migrate event vocabulary when the first territorial mechanic lands (TEON-0054-W) so "pause on important event" has something to stop on.
