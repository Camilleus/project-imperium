# TEON-0159 — World history, chronicle and bidirectional atlas: report

Status: **SUBSTANTIAL PROGRESS — MORE WORK REQUIRED.** The history foundations are implemented and verified for the mechanics that exist (policies, country founding) and for territory through a unit-tested projection. This is not a full Historical Atlas: there is one map layer, and wars, rulers, religion, culture and border changes do not exist in the simulation.

Branch `feat/teon-0159-world-history`, stacked on PR #24 (`docs/teon-0158-economy-audit`, `05fc484`). PR number, head SHA and CI status are in the PR itself and in the hand-over message; a report cannot contain its own commit id.

## 1. Repository state before the work

- Main checkout `project-imperium` on `docs/multi-world-audit` with uncommitted docs (left untouched); 16 other worktrees.
- Open PRs: #13, #14, #17, #18 (to `main`) and a stack #19/#20 → #18, #21 → #18, #22 → #21, #23 → #22, #24 → #23, all draft or open, none merged. `origin/main` = `371cfe2` (ticket system merged, PR #15/#16).
- The simulation that matters for history (economy, demography, government purchases, contiguity fix) exists only in that unmerged stack, so work was based on its tip `05fc484` in a new worktree `project-imperium-history`. Nothing was merged and `main` is unchanged.
- Baseline on that tip: ticket registry valid (49 tasks); Core 278, Client 47, Architecture 358 tests green. The Sim and Host baseline counts were not captured before editing; after the change they pass in full (below).

## 2. Audit

See the table in [HISTORICAL_SYSTEM §1](../architecture/HISTORICAL_SYSTEM.md). Short form: the only recordable past facts are country foundation and three numeric policies; province owner is immutable genesis data; population, production, prices and flows exist only as current values; religion, culture, rulers, wars, diplomacy and administrative reform do not exist.

## 3. Architecture chosen

[ADR-0020](../ARCHITECTURE_DECISIONS/0020-history-register-and-historical-projections.md). In one paragraph: facts are appended by the simulation at the point where it applies a change, into an append-only register that is hashed, rebuilt by replay (so saves need no history section), and read through a read-only browser. Territory is a projection (genesis + territorial events + checkpoints); economic and demographic layers are deferred to periodic keyframes plus replay, because rebuilding from tick 0 costs about 0.35 s per game year. Events inside the command log, snapshot diffing and per-tick snapshots were rejected with reasons in the ADR.

## 4. Implemented

- `HistoryEvent`, `HistoryEventType` (stable codes), `HistoryCatalog` (category, visibility, schema version, emitted flag), `HistoryArchive` (dense ids, indexes by country/province/ruler, filtered paging, in the state hash).
- Emission: `CountryFounded` for every country at tick 0; `TaxRateChanged`, `PublicSpendingChanged`, `GovernmentPurchasesChanged` with old and new values when an applied command actually changes the value.
- `TerritorialTimeline`: owner, controller and integration as separate facts; occupied / liberated / transferred / integrated semantics; checkpoints; per-province change list. Territorial event types are in the catalog marked **not emitted**.
- API: `IHistoryBrowser` on `ISimHost` (events with filters and paging, single event, political map at tick, province history, bucketed markers); viewer-scoped; all immutable records.
- Host: `HistoryBrowser`; `SimHost.History`.
- Client: `HistoryTimeline` logic, `HistoryFormat`, `TimelineBar`, `HistoryPanel`, `MapCanvas.ShowHistory`, smoke extended with a history check. Screenshots: [present](teon0159-screens/present.png), [past (tick 95 of 400)](teon0159-screens/past.png).
- Docs: ADR-0020, HISTORICAL_SYSTEM, HISTORICAL_ATLAS, this report; `docs/README.md` index.

Not done: wars, rulers, biographies, dynasties, religion, culture, any layer other than political, economic or demographic history, from–to range and exact-tick input widgets, combined layers, region/era summaries, UI tests of the Godot scenes beyond the headless smoke and two manual screenshots.

## 5. Tickets (CLI, registry validates: 54 tasks, 28 features)

New feature `POST-M1.HISTORY` (added to the registry by hand because the CLI has no feature command; no status was touched).

| Ticket | Subject | Readiness |
|---|---|---|
| TEON-0050-W | This work: register, timeline, browser, first atlas slice | SPECIFIED (could not be claimed: the CLI claims only READY tickets and READY is set by the steward on `main`) |
| TEON-0051-W | Economy and demography keyframes (requires TEON-0017-W, TEON-0040-A) | DEFERRED |
| TEON-0052-W | Country and ruler chronicles, biographies, dynasties | DEFERRED |
| TEON-0053-W | Atlas layers and layer registry (requires TEON-0046-W) | DEFERRED |
| TEON-0054-W | Emitters for territorial, war and reform events | DEFERRED |

Related existing tickets, not duplicated: TEON-0020-W (economic history and observability, F: M1.F), TEON-0040-A (save snapshots). Ids are advisory until the steward assigns them. Note: the requested stage names M1.E–M1.H collide with existing features of those names, so stages are called HIST.1–HIST.4.

## 6. Files changed

New: `src/Imperium.Sim/History/{HistoryEvent,HistoryArchive,TerritorialTimeline}.cs`, `src/Imperium.Api/History.cs`, `src/Imperium.Host/HistoryBrowser.cs`, `client/Imperium.Client/{TimelineBar,HistoryPanel}.cs`, `client/Imperium.Client/Logic/{HistoryTimeline,HistoryFormat}.cs`, `tests/Imperium.Sim.Tests/{HistoryTests,HistoryBenchmarkTests}.cs`, `tests/Imperium.Host.Tests/{HistoryHostTests,HistoryHostBenchmarkTests}.cs`, `tests/Imperium.Client.Tests/HistoryTimelineTests.cs`, ADR-0020, two architecture docs, this report, two screenshots.
Modified: `Simulation.cs` (history appends, hash), `Imperium.Sim.csproj` (InternalsVisibleTo the Sim tests), `Imperium.Api/SimHost.cs` (`History` member), `Imperium.Host/SimHost.cs`, `MapCanvas.cs`, `WorldScreen.cs`, `HostBridge.cs`, `Main.cs`, `Smoke.cs`, ticket registry and its generated dashboard, `docs/README.md`.

## 7. Tests (Linux, release, .NET 10.0.405)

`dotnet test Imperium.sln -c Release`: Core 278, Client 58, Architecture 358, Sim 653, Host 125 — **1472 passed, 0 failed**. New tests: Sim 18 + 2 benchmarks, Host 9 + 1 benchmark, Client 11.

| Requirement | Test |
|---|---|
| Same seed and commands give the same register | `SameSeedAndCommandsGiveTheSameRegisterAndHash` |
| Replay gives identical history, no duplicates, stable order | `ReplayingTheCommandLogReproducesTheSameRegisterWithoutDuplicates`, `RegisterIsAppendOnlyOrderedByTickAndId` |
| Save/load keeps history and continues identically | `HistorySurvivesSaveAndLoadAndKeepsGrowingIdentically` |
| Hash covers history | `ChangingTheHistoryChangesTheStateHash` |
| Rejected and no-op commands leave no event | `RejectedAndUnchangedCommandsLeaveNoTrace` |
| Past borders correct, rewind equals replay forward | `CheckpointedLookupEqualsReplayFromGenesisForEveryTick` (intervals 1, 3, 64, 256; every tick 0–600; compared with an uncheckpointed replay) |
| Change visible at the right tick | `ChangeAtTickTIsVisibleOnlyFromSnapshotTPlusOne` |
| Occupation ≠ transfer ≠ integration | `OccupationIsNotOwnershipAndIntegrationIsNotOccupation`, `LiberationEndsOccupationWithoutChangingTheOwner`, `ProvinceChangesListEveryHolderInOrder` |
| Browsing never changes the game | `BrowsingTheHistoryNeverChangesTheRunningGame` (hash, command log, queue, and continuation against a never-browsed twin); `ScrubbingTheTimelineAgainstARealHostLeavesTheGameUntouched` |
| Viewer scoping | `ViewersSeeOnlyPublicFactsAndTheirOwnCountrysPolicies` |
| Timeline UI logic: both directions, year, zoom, range, playback, stop at event, markers | `HistoryTimelineTests` |
| Headless client contract | `IMPERIUM_SMOKE OK tick=30 … hash=893d8f3cf3aa07d9 … history=5` under Godot 4.7.2 mono; equals `Imperium.Headless run --seed 42 --ticks 30 --set-tax 0:1:2500` |

Not covered by an automated test: the territorial path end to end through a real `SimHost` (no mechanic can create a territorial event, and the register is deliberately closed to everything outside the simulation); the Godot widgets beyond the smoke and two manually inspected screenshots; Windows and macOS runs (CI matrix covers them; see the PR).

## 8. Benchmarks (Linux, release; `HistoryBenchmarkTests`, `HistoryHostBenchmarkTests`)

Synthetic scale far beyond M1: 500 game years, 2000 provinces, 40 countries, 1 000 000 events (80 % territorial).

| Measurement | Result |
|---|---|
| Build the register | 390 ms; about 182 bytes per event (173 MiB for 1 M) |
| Past political map, checkpoint every 64 / 256 / 1024 / 4096 / none | 0.028 / 0.016 / 0.030 / 0.063 / 5.58 ms; checkpoint memory 286 / 72 / 18 / 4.5 / 0 MiB. Default 1024 |
| Adjacent-tick scrub at 1024 | 0.023 ms |
| Query: one country, 5-year window | 1.09 ms |
| Query: one province | 0.07 ms |
| Query: world, one year, territory, notable and up | 0.02 ms |
| Count one country's events (44 234) | 7.0 ms |
| Real game: 5 years, 8 countries, 30 policy changes | simulation 1774 ms (0.35 s per game year); 247 events visible to the player; **save 7 583 characters** with history; load plus replay 1322 ms; `PoliticalMapAt` 0.005 ms; event page 0.051 ms; marker buckets 0.41 ms |

Snapshot cost of the unbuilt layers is the open question: nothing was measured for economy keyframes because none exist (TEON-0051-W).

## 9. Limits of the current simulation

No wars, diplomacy, rulers, dynasties, succession, religion, culture, reforms, revolutions, epidemics, migration or territorial change. Provinces never change owner, so every past political map equals the live one today and every province "has never changed hands". Economy and population have no history except by replay. Government purchases are the closest thing to a reform; they are recorded as a policy change, nothing more.

## 10. Open problems and dependencies

- **Replay cost grows linearly with game age** (0.35 s per game year, 8 countries). Loading a 200-year game by replay would take over a minute; TEON-0040-A (verified snapshots) is the existing answer and now also gates economic history.
- **Ids are stable only within one world identity.** A ruleset or build change re-derives the register on load, so external references to event ids (for example a future LLM-written chronicle) must carry the manifest hash.
- **Event schema changes** need a bump of that type's `SchemaVersion` and a rule for readers; none exists yet because nothing has changed.
- The register is unbounded memory in the sim. At 180 bytes per event this is irrelevant for realistic games, but TEON-0020-W says "bounded"; its meaning for facts, as opposed to transient buffers, needs a decision.
- Policy changes are `Minor` and visible only to the owner; whether rivals learn about them is an intelligence design question (ADR-0018 direction).
- Calendar: year 1 starts at tick 0. A scenario starting in year 1200 needs a start-date parameter in the ruleset; `HistoryTimeline` already isolates the year mapping in two functions.
- The GUI layout was checked at 1600×900 only.

## 11. Next stages

1. TEON-0017-W then TEON-0051-W (economy snapshots and keyframes); decide TEON-0040-A.
2. First border or war mechanic, with TEON-0054-W emitting `Occupied/Liberated/Transferred/Integrated`; then end-to-end host tests of the political map.
3. TEON-0053-W layer registry; population and resources first (data exists), economic and production after keyframes.
4. Ruler and succession mechanics, then TEON-0052-W biographies and reign summaries.
5. Range and exact-date inputs, marker pins on the map, province-click-to-history, localisation of chronicle text (ADR-0012).
