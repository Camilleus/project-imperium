# M1 — Agent workstreams, contracts, ownership

Rules: the **main agent** owns contracts, integration, `.github/`, `Imperium.sln`, `tools/ci/expected_tests.json`, docs and acceptance. Worker agents work on their own branch `m1/<stream>-<topic>` off the integration branch, touch only files they own, and report diff + test output. Nobody edits another stream's files; a needed change is requested from the owner/main agent.

## 1. Workstreams and file ownership

| Stream | Starts | Owns (write) | Reads (read-only) |
|---|---|---|---|
| **MAIN** (integration) | now | `docs/`, `.github/`, `Imperium.sln`, `Directory.Build.props`, `src/Imperium.Api/**` (contract), `tools/ci/**`, `tests/Imperium.Architecture.Tests/**` | all |
| **S — Sim kernel/world** | M1.A freeze | `src/Imperium.Sim/{Kernel,World,Gen}/**`, `tests/Imperium.Sim.Tests/{Kernel,World}/**` | Core, Api |
| **E — Economy** | after B tables merged | `src/Imperium.Sim/{Economy,Demography,Finance}/**`, `tests/Imperium.Sim.Tests/{Economy,Demography,Finance}/**` | Sim/World tables (no edits) |
| **H — Host/Headless/AI-script** | M1.A freeze | `src/Imperium.Host/**` (except `Persistence/`), `src/Imperium.Headless/**`, `tests/Imperium.Host.Tests/**` | Api, Sim |
| **C — Godot client** | M1.A freeze | `client/**` (+ `tests/Imperium.Client.Tests/**` for Godot-free view-models) | Api only; never `Imperium.Sim` |
| **P — Persistence** | after C starts landing tables | `src/Imperium.Core/Entities/Table.Snapshot.cs` (additive; after M1.0), `src/Imperium.Sim/**/Save/**`, `src/Imperium.Host/Persistence/**`, tests under `tests/*/Persistence/**` | all |
| **T — Test/integration** | continuous | `tests/Imperium.Sim.Scenarios/**` (multi-year invariants, E2E), CI sweep scripts under `tools/sweep/**` | all |

Shared hotspots and how they are handled:
- `expected_tests.json`: workers do not edit it; MAIN regenerates with `tools/ci/write_manifest.py` after each merge (CI otherwise fails on unlisted classes).
- `Imperium.sln` / csproj: MAIN creates every project in M1.A so streams never add projects.
- `SimState` aggregate: only S edits `Kernel/SimState.cs`; module state lives in each module's own `XxxState` class that S wires in at freeze (empty classes created by MAIN), so E and P edit their own files.
- Phase list and system order: `Kernel/PhaseOrder.cs`, S-owned, changed only by request (change-controlled per ADR-0003).

## 2. What may run in parallel

- After **M1.A freeze**: C (client shell + view-models against fixture snapshots), H (host loop, command queue, headless CLI), S (world gen).
- After **M1.B tables merged**: E (economy) and C (panels/map) in parallel; P writes section writers for finished modules.
- Economy sub-split inside E is **not** parallel until the goods/money ledger contract (§3.4) is merged; afterwards Production+Labor and Market+Consumption can be two agents only if they own disjoint files.
- Not parallel: M1.0 decisions, contract freeze, ADR changes, anything touching `Imperium.Core` semantics.

## 3. Contracts (frozen at end of M1.A; sketches, exact types set in M1.A)

### 3.1 Api — identifiers and commands (`Imperium.Api`, plain records, no logic)
```csharp
public readonly record struct PlayerId(int Value);
public abstract record Command(PlayerId Issuer);
public sealed record SetTaxRate(PlayerId Issuer, int CountryId, int Class, int BasisPoints) : Command(Issuer);
public enum Reject { None, NotController, OutOfRange, Cooldown, UnknownTarget }
public readonly record struct CommandResult(long RequestId, Reject Reason, long AppliedTick);
```
IDs cross the boundary as plain ints (client never sees `Imperium.Core` `Id<T>` generics). Controllers: `Dictionary<PlayerId, CountryId>` lives in Sim state; **no limit on player count** (collections, not fixed arrays); AI-controlled countries have no `PlayerId` and are driven by `ScriptedController` through the same `Submit`.

### 3.2 Api — host interface
```csharp
public interface ISimHost {
    long Tick { get; }
    long Submit(Command command);                  // returns RequestId; validated and applied at next Input phase
    void Advance(int maxTicks);                    // deterministic; no wall-clock inside
    WorldSnapshot Snapshot { get; }                // immutable; replaced after Advance
    IReadOnlyList<CommandResult> DrainResults();
    void Save(Stream destination);
    void Load(Stream source);                      // throws SaveException with reason code
}
```
Wall-clock/speed handling lives in the client (`HostBridge` accumulates delta × speed and calls `Advance`). Time control is **not** a sim command in M1; in multiplayer it becomes a host-level vote later, outside this contract.

### 3.3 Api — snapshot (immutable records/arrays, built by Host from Sim state)
`WorldSnapshot { Tick, Date(Y,M,D), CellsWide, CellsHigh, int[] CellProvince, ProvinceView[] Provinces, SettlementView[] Settlements, CountryView[] Countries, MarketView[] Markets, GoodDef[] Goods, EventView[] Events, SeriesView[] History }`
- `ProvinceView { Id, Name, OwnerCountryId, Population, Neighbours[], SettlementIds[] }`
- `SettlementView { Id, Name, ProvinceId, PopulationByClass[3], Employed, Jobs, Companies[], Stocks[good], Wage, FoodSatisfaction }`
- `CountryView { Id, Name, ControllerPlayerId?, Treasury, IncomeLines[], SpendLines[], TaxRates[class] }`
- `MarketView { Id, CountryId, PerGood[ Price, Supply, Demand, LastTraded ] }`
Money/quantity cross as raw milli-units (`long`) with a documented scale; the client formats. No `Fixed` in Api.

### 3.4 Sim — economy ledger contract (E-internal, frozen before E splits)
- All money moves through `Ledger.Transfer(from, to, amount, reason)`; accounts: household pool (per settlement×class), company, country treasury, `Sink` (none in M1 — total must stay constant).
- All goods moves through `StockLedger.{Produce, Consume, Move}`; `Produce/Consume` are the only changes to total quantity and are counted per tick.
- Invariant checker `SimInvariants.Check(SimState)` (S-owned shell, E registers checks) is called by Headless and tests after every tick.

### 3.5 Sim — persistence contract
```csharp
public interface ISaveSection { int SectionId { get; } int Version { get; }
    void Write(ISaveWriter w); void Read(ISaveReader r, int version); void Rebuild(); }
```
`ISaveWriter/Reader` are Sim-side abstractions over primitives (`WriteInt/Long/Money/Quantity/Fixed`, arrays); Host implements them (the only place with I/O). Each module registers exactly one section.

### 3.6 Determinism rules every agent follows
Rng only via `Rng.Derive(seed, systemId, tick, partition)` with a registered `systemId` constant; iteration only over `Table.AliveIds()` or sorted arrays; no `Dictionary` iteration for anything order-sensitive; no I/O, time, threads, float in `Imperium.Sim` (analyzers enforce; do not suppress). Any new state field must be (a) in the hash, (b) in its save section — the hash-coverage and round-trip tests fail otherwise.

## 4. Task cards (bounded, independently verifiable)

Each card: *goal → files → done when*. Agents must run `dotnet build Imperium.sln -c Release` and `dotnet test` before reporting.

| ID | Stream | Task | Done when |
|---|---|---|---|
| A1 | MAIN | Create Sim/Api/Host/Headless projects, props, layering tests, empty module states, freeze Api | build+tests green; Api types match §3 |
| A2 | H | `SimHost` (Advance, queue, results), `Headless run --ticks --seed --hash` | two runs equal hash; unit tests |
| A3 | C | Godot project, menu, world scene, `HostBridge`, clock UI, smoke script | smoke prints tick 30 headlessly |
| A4 | MAIN | CI job `client-smoke` (pinned Godot download + checksum) | job green on ubuntu |
| B1 | S | Tables + generator (cells→provinces→countries→settlements→companies) | §M1.B tests |
| B2 | H | `Headless new --dump`, fixture snapshot export for client | JSON/binary fixture committed under `client/fixtures/` |
| C1 | E | Production + Labor | conservation tests |
| C2 | E | Market + Consumption + Demography | 10-year stability tests |
| C3 | T | Sweep tool: N seeds × years, report collapses/oscillation | report committed per tuning round |
| D1 | E | Finance + `SetTaxRate` validation | command tests, replay equality |
| D2 | H | `ScriptedController` | AI changes rates via `Submit` only (test asserts no direct state access) |
| E1 | C | Map view + selection | all 24 provinces selectable (headless test) |
| E2 | C | Panels (province/settlement/country) from snapshot | fixture-driven checks |
| F1 | C | Time controls, economy window, charts, event feed | manual checklist |
| G1 | P | `Table` snapshot API + section writers for each module | round-trip tests |
| G2 | P | Container, versions, error handling, UI hooks | corrupt-file tests, save/load timings |
| H1 | T | E2E scripted scenario + manual checklist doc | `M1_ACCEPTANCE.md` |

## 5. Integration sequence (main agent)

1. M1.0 decisions → merge base.
2. A1 (alone) → freeze Api → tag `m1-contracts-v1`.
3. Fan out A2/A3/B1; merge in order A1, B1, A2, A3, A4; regenerate manifest after each.
4. Fan out C1/C2 (after ledger contract commit), E1/E2, B2; weekly sweep (C3) gates merging economy changes.
5. D1/D2, F1, G1/G2 as modules stabilise; G1 sections added module by module, hash-coverage test grows with them.
6. H1; fix list; acceptance report; owner decides merge.

Merge gate per branch: CI green (3 OS), architecture tests green, new tests listed in manifest, diff reviewed by main agent (files only within the stream's ownership), no analyzer suppressions, invariants clean in sweep for economy changes. Contract change requests go to MAIN, which bumps `m1-contracts-vN` and notifies affected streams.

## 6. Escalate to the owner only for
Product direction changes, persistence/format compatibility commitments, security-relevant decisions (none expected in M1), or changing M0.1 numeric/RNG semantics beyond ADR-0014.
