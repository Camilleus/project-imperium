# TEON-0161 — AI opponents, player-mode orchestration and persisted AI configuration: report

Status: **PLAYER AND SPECTATOR AI ORCHESTRATION VALIDATED** within the narrow scope of the one existing policy (wage tax). This is not strategic AI and does not validate the economy.

Branch `feat/teon-0161-ai-opponents`, worktree `project-imperium-history` (reused; the original `project-imperium` checkout, which holds uncommitted docs on `docs/multi-world-audit`, was never entered for writing). Design: [ADR-0021](../ARCHITECTURE_DECISIONS/0021-ai-orchestration-and-persisted-ai-configuration.md), [AI_ORCHESTRATION](../architecture/AI_ORCHESTRATION.md).

## 1. Starting state (verified, not assumed)

- `main` = `371cfe246f8515ea7c2f5eaee59e24f695f23289`, unchanged.
- PR #25 (base `docs/teon-0158-economy-audit`): head `802e9ee48c0fa43be0827d647de6c96a2a058317`, open, mergeable.
- PR #26 (base `feat/teon-0159-world-history`, so still stacked on #25): head `b5cc48b83a7c774a2bd94815fd421095967fcbb7`, open, mergeable; CI success for that exact SHA in both the push and pull_request runs. Its diff against #25 is 27 files, all TEON-0160.
- Base of this work: that SHA `b5cc48b`.
- TEON-0057-W: OPEN, DEFERRED, requires TEON-0050-W (OPEN). Not partially implemented before this loop. TEON-0033-W (economic policy AI) is not a dependency: nothing here needed new policies.

## 2. Controller semantics

| | Before (TEON-0160) | After |
|---|---|---|
| Spectator | AI driven by a client-created orchestrator with built-in parameters | same orchestrator class, configuration read from the host |
| Player session | AI controllers existed, nobody called them | AI countries decided by the same orchestrator; opt-out checkbox |
| Eligibility | AI controllers found once at construction | recomputed every pass: AI grant holder and no human holder; once per country per tick; stable order |
| Country choice in the client | a revoke/grant sequence that left the human's original country with no governor | `PlayerSetup.ChooseCountry` swaps: the displaced AI controller takes the human's old country |
| Failures | faults only | faults and refusals, each with tick, controller, country and policy |
| Save | no AI information | `ai` line (format 3) |

## 3. Implemented

`AIConfiguration` (validated, canonical text), `AIOrchestrator` (rewritten around eligibility, rejection records, optional custom order), `SimHost.AiConfiguration` / `SetAiConfiguration`, `SaveGame` v3 with v2 compatibility, `PlayerSetup`, client menu checkbox, bridge changes (one orchestrator for all sessions, fault text names country and policy), headless `--smoke-ai` plus a CI step, ADR-0021, AI_ORCHESTRATION, save-compatibility section, SPECTATOR_MODE note. Reused the TEON-0160 per-tick hash and economy caches; both are keyed on the tick and a loaded game is a new host, so there is no carry-over (verified by the load-continuation tests).

AI behaviour is exactly: wage tax, adaptive, every 30 ticks, 5–20 %. Not done and not claimed: spending/purchase AI (TEON-0033-W), per-country configuration, UI to change the configuration mid-game.

## 4. Save format

Version 3 adds `ai <configuration>`; version 2 loads (player → off, spectator → default adaptive tax, because that is what those builds ran); versions 1 and 4+ and every invalid configuration are refused with the reason; nothing is substituted. The line is validated rather than checksummed. Older builds refuse v3. One existing test that forged a v1 save was updated to match the new current version.

## 5. Tests (Linux, release)

`dotnet test Imperium.sln -c Release`: Core 278, Client 64, Architecture 358, Host 175, Sim 653 = **1528 passed, 0 failed** (Host +29). Windows and macOS: CI matrix (see PR).

| Requirement | Test |
|---|---|
| One human + AI: human never gets AI commands, issuers and targets match | `HumanCountryNeverReceivesAiCommandsAndAiCountriesDo` |
| Several humans | `SeveralHumansAreAllExcluded` |
| Observer never issues or is evaluated | `ObserverIsNeverAnIssuerOrEvaluated` |
| No duplicate evaluation; paused = no decisions | `EachCountryIsEvaluatedAtMostOncePerTick`, `PausedTimeMakesNoDecisions…` |
| Human takes a country (setup, mid-game) | `ChoosingAnotherCountry…`, `ARulerWhoTakesACountryMidGame…` |
| Determinism; N ticks = N×1 tick incl. decision sequence | `SameSeedAnd…`, `AdvancingNTicksEqualsNSingleTicks…` |
| Iteration order | `CountryIterationOrderChangesOnlyTheOrderOfRecordsNotTheWorld`: a reversed order gives the same world but a different hash (request and event ids are part of the record), which is why the order is fixed |
| Save/load continuation equals uninterrupted run | `ALoadedGameContinuesExactlyLikeTheUninterruptedOne` (command logs and hashes), `ConfigurationIsSavedAndRestored…` (custom parameters) |
| No AI on load, replay or history | `LoadingAndReplayRunNoPolicyAnd…`, `LoadingReplaysTheLog…` |
| Config persistence, unknown id/version, bad parameters, missing line, old saves | `AnUnsupportedOrInvalidConfiguration…` (6 cases), `ASaveWithoutAnAiLine…`, `VersionTwoSaves…`, `ConfigurationParsing…` |
| Host authorization | `AiCommandsOutsideItsGrants…` (refused, recorded, state unchanged), `AnOutOfRangeAiCommand…`, `APolicyThatSpeaksForAnotherController…`, `HumanAndAiCommandsKeepTheirOwnIssuers…` |

Headless Godot (4.7.2 mono), run locally and added to CI:
- `IMPERIUM_AI_SMOKE OK setup=True aiActed=True humanUntouched=True loadQuiet=True continued=True ticks=123 commands=9 ai="adaptive-tax 1 …"`: human rules country 3, countries 1, 2, 4 are AI; 61 ticks; AI changed taxes; human's untouched and no AI-issued command is attributed to the human; save then load changed nothing and made no decision; 61 more ticks equals an independent twin that never saved (same tick and hash).
- `IMPERIUM_SPECTATOR_SMOKE OK`, `IMPERIUM_SMOKE OK … hash=893d8f3cf3aa07d9` unchanged.
- Not verified by any test: the new menu checkbox (smoke bypasses the menu), Windows/macOS Godot.

"Verify AI-controlled countries can change taxation": in 61 ticks at least one did (the policy acts at ticks divisible by 30; not every country has reason to move that early), so the smoke asserts "at least one", not "all".

## 6. Benchmarks

Machine was heavily loaded (load average above 250 from unrelated processes), so absolute numbers are inflated and noisy; relative ones are indicative. 720 ticks, 4 countries: player 1 human + 3 AI **560 ms** vs AI off 479 ms (+17 %); spectator 4 AI **500 ms** vs raw advance 440 ms (+14 %); allocations 1151 MiB vs 1064 MiB (+8 %). The earlier quiet-machine figure was about 0.13 ms per decision. No change to tick rate or clock.

## 7. Tickets

TEON-0057-W: progress note added through the CLI with the evidence above. **Status unchanged (OPEN, DEFERRED)**: it requires TEON-0050-W, which is not DONE, so the tool cannot claim it, and moving it to IN_REVIEW would need a claim and a PR from a different reviewer's point of view. TEON-0033-W untouched. No new tickets (the work belongs to TEON-0057-W). The registry validates (57 tasks).

## 8. Limits and open items

- Single configuration for all countries, no mid-game change from the UI.
- Policies must stay stateless; a stateful one needs its state in the save.
- AI behaviour remains the TEON-0160 finding: acts in the first months, then idles; spending and purchases need TEON-0033-W and an owner decision.
- The `ai` line is not checksummed.
- Benchmarks should be re-taken on an idle machine.
- Stack: #25 → #26 → this PR; none merged.
