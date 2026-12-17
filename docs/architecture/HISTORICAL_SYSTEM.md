# Historical system (TEON-0159)

World history, national chronicles, ruler biographies and province histories are four views of one thing: the **history register**, an append-only list of facts the simulation itself established. Decision record: [ADR-0020](../ARCHITECTURE_DECISIONS/0020-history-register-and-historical-projections.md). The map and time-travel side is in [HISTORICAL_ATLAS](HISTORICAL_ATLAS.md).

## 1. What the simulation can actually remember (audit of the code at `05fc484`)

"Exists" means present in the current state. "Recorded" means a past value can be read without re-running the game. "Reconstructable" means a past value can be recovered by deterministic replay of the command log from tick 0 (always possible, but costs the whole game).

| Data | Exists? | Past changes recorded? | Past state reconstructable? |
|---|---|---|---|
| Calendar | Yes: 1 tick = 1 day, 12 × 30-day months, tick 0 = year 1, month 1, day 1 | n/a | n/a |
| Country borders / province owner | Yes: `ProvinceInfo.Owner`, immutable in `WorldInfo`, hashed once at creation | No change mechanic exists, so there is nothing to record; genesis holdings are the whole history | Yes, trivially (it never changes). Territorial projection ready for when it does |
| Province control vs ownership vs integration | No | No | n/a |
| Religion, culture | No | No | n/a |
| Rulers, dynasties, succession | No | No | n/a |
| Wars, alliances, treaties, vassalage | No | No | n/a |
| Administrative reforms, government form, laws | No (only three numeric policies) | **Now yes** (this work): tax rate, public spending share, government purchases | Register + replay |
| Country founding | Yes (countries exist from tick 0) | **Now yes**: `CountryFounded` at tick 0 | Register |
| Population and social groups | Yes: cohorts per settlement, monthly births and deaths | No. Only the current value; the client keeps 24 monthly samples that are neither saved nor authoritative | Replay only |
| Production, employment, prices, resources | Yes: companies, labour, market per country | No. `EconomyFlows` holds the last tick only | Replay only |
| Treasury and taxes | Yes: ledger accounts, `TaxBasisPoints` | Policy changes now recorded; balances are not | Replay only |
| Command log and replay | Yes: `SimHost.CommandLog` (ADR-0015), applied commands with tick and request id | n/a | Yes |
| Save / load | Yes: text format v2 = world options + command log + queued commands + state hash; load replays and refuses a mismatching hash | History is rebuilt by the replay, adds zero bytes | Yes |
| State hash | Yes: seed, tick, world, manifest, controllers, grants, country policy, ledger, economy | **Now includes the history register** | n/a |
| Snapshots | Immutable `WorldSnapshot` per tick for the live state | There is no restore-from-snapshot; periodic snapshots are the deferred TEON-0040-A design | Replay only |

Consequence: with the code as it is, the only past facts worth a register are policy changes and country foundation. Territory is modelled so that the first mechanic that moves a border needs no new history code. Everything else (wars, rulers, religion, culture, reforms, epidemics …) is a catalog of reserved names, not features.

## 2. Event model

`HistoryEvent` (src/Imperium.Sim/History/HistoryEvent.cs): `Id`, `Tick`, `Type`, `Importance`, `PrimaryCountryId`, `SecondaryCountryIds`, `ProvinceIds`, `RulerIds`, `RelatedWarId`, `CauseEventId`, typed `Data` (key and integer value pairs, keys fixed per type and schema version), `SchemaVersion`.

- **One fact, one event.** A multi-country fact is a single event; secondary countries see it through an index, not a copy. "Province lost" is the same event as "province transferred" read from the loser's side.
- **Ids** are dense and 1-based in publication order, never reused or edited; `HistoryArchive.Find(id)` is a direct lookup. They are stable while the world identity is unchanged (see ADR-0020 §3).
- **Versioning.** Numeric type codes never change meaning. Adding a field means bumping that type's `SchemaVersion`.
- **Importance** (`Minor`…`Epochal`) is assigned from the catalog at emission, never from text.
- **Visibility.** `Public` events go to every viewer; `Owner` events (policy) only to controllers of the primary country.
- **Emission contract.** Exactly where the simulation applies a change and only if it changed the value: a rejected command or a command that sets the current value leaves no event. No host, client, AI or LLM path can append.

Catalog today:

| Type | Code | Category | Emitted | Data |
|---|---|---|---|---|
| CountryFounded | 1 | Country | yes, at tick 0 | none |
| TaxRateChanged | 100 | Policy | yes | old, new (basis points) |
| PublicSpendingChanged | 101 | Policy | yes | old, new (permille) |
| GovernmentPurchasesChanged | 102 | Policy | yes | oldBudget, newBudget, oldGoods, newGoods |
| ProvinceOccupied | 200 | Territory | **no mechanic** | controller = primary country |
| ProvinceLiberated | 201 | Territory | **no mechanic** | controller returns to owner |
| ProvinceTransferred | 202 | Territory | **no mechanic** | new owner = primary, previous = secondary[0] |
| ProvinceIntegrated | 203 | Territory | **no mechanic** | integration flag set |

Not in the catalog because nothing could emit them: wars, battles, sieges, treaties, alliances, coronations, successions, reforms, revolutions, bankruptcies, famines, epidemics, religion or culture changes. They are added when their mechanic is.

## 3. Determinism and replay

The register is written by the simulation at the apply point, so it is a pure function of seed, ruleset and applied commands. `StateHash()` folds in the event count and every field of every event. Tests: same seed and commands produce the same register and hash; replaying `CommandLog` on a fresh host produces an identical list with no duplicate ids; save then load reproduces it and keeps growing identically; a run that was browsed heavily ends with the same hash as one that was not.

Alternatives rejected: events inside the command log (inputs and consequences would be stored twice and could drift); events derived by diffing snapshots (loses causes and cancelling changes).

## 4. Storage strategy (A, B, C compared)

| | A. Full snapshots every N ticks + replay between | B. Event log, rebuild from zero | C. Snapshots + event log (chosen) |
|---|---|---|---|
| Territory (event-sourced, cheap) | Overkill | Fine for the register, but a scrub rebuilds the map from genesis | Register + checkpoints every 1024 territorial events: a past map costs 0.03 ms at 800 000 territorial events, 2000 provinces |
| Economy and demography (state-sourced, expensive) | Needs a restorable snapshot format that does not exist (TEON-0040-A deferred) | Replay costs about 0.35 s per game year (8 countries), minutes for centuries | Compact periodic keyframes of derived series, replay only to fill a gap (TEON-0051-W) |
| Save size | Grows with snapshots | None | None for the register; keyframes optional |
| Back-compat of saves | Snapshot schema coupling | None (replay) | None for the register |

Measured (Linux, release, see the report): register 1 000 000 events = about 180 bytes per event, 390 ms to build; queries over it take 0.02–1.1 ms; five game years of play for 8 countries save as 7.6 kB. Checkpoint interval trade-off at 800 000 territorial events and 2000 provinces: every 64 → 286 MiB; 256 → 72 MiB; 1024 → 18 MiB (0.03 ms lookup); 4096 → 4.5 MiB (0.06 ms); none → 5.6 ms. Default 1024.

## 5. The four perspectives

| View | Query | Today |
|---|---|---|
| World | `Events(filter)` with period, category, importance | Works; list and timeline markers in the client |
| Country | `Events(country = id)` (primary or secondary) | Works ("My country" scope) |
| Ruler | `Events(ruler = id)` | Index and API exist; no rulers, so always empty. Biography needs a ruler mechanic (TEON-0052-W) |
| Province | `Events(province = id)` and `ProvinceHistory(id)` (holdings periods) | Works; always "never changed" until a border mechanic exists |

Chronicle text is generated by `HistoryFormat` from recorded fields only. AI may later write prose from these facts; it can never write the facts.

## 6. Read-only guarantee

`IHistoryBrowser` has no mutating member; every return value is an immutable record. The browser keeps a derived cache (checkpoints) that is outside the hash and the save. Tests assert that after dozens of browse calls the state hash, command log and pending queue are unchanged and that continuing the game gives the same hash and register as a never-browsed twin. Browsing consumes no random numbers (none are used).

## 7. Staged plan

Names HIST.1–HIST.4 are used because the repository already uses M1.E–M1.H for other work (map and economy inspection, time controls, save/load, acceptance).

- **HIST.1 Foundations — this PR:** register, ids, hash, replay and save tests, territorial timeline, browser API, chronicle list, province history, past political map, bidirectional timeline.
- **HIST.2 Snapshots and filters:** keyframes of economy and demography (TEON-0051-W), richer filters, event-to-map highlighting for multi-province events.
- **HIST.3 Layers:** layer registry and thematic layers (TEON-0053-W); religion and culture only after their mechanics exist.
- **HIST.4 Dynasties and world chronicle:** rulers, reigns, biographies, era summaries (TEON-0052-W). Emitters for each new mechanic: TEON-0054-W.
