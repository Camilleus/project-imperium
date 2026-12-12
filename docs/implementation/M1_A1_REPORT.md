# M1.A1 — application skeleton: implementation report

Date: 2026-12-12. Branch `feat/m1a1-app-skeleton`. Basis: M0.1 on `main` (PR #2), ADR-0014/0015 Accepted.

## What exists

| Assembly | References | Role |
|---|---|---|
| `Imperium.Sim` | Core | `Simulation`: private state (`Table<Country,…>`), `Validate`, `RunTick` (Input → Economy → calendar), `StateHash`, immutable `Countries()` copies. No Godot, no I/O (Io + Simulation ban lists). |
| `Imperium.Api` | nothing | Plain records/enums/interfaces: `Command`/`SetTaxRate`, `Reject`, `CommandResult`, `WorldSnapshot`/`CountryView`, `NewWorldOptions`, `ISimHost`, ids. |
| `Imperium.Host` | Api, Sim, Core | `SimHost : ISimHost`: validation at submit, queue, Input-phase application in request order, append-only `CommandLog`, snapshot per `Advance`. Public surface exposes Api types only. |
| `Imperium.Headless` | Host, Api | `run --seed --ticks --countries --set-tax tick:country:bp`; deterministic text report. |
| `client/Imperium.Client` | Host, Api | Godot 4.7.2 smoke project (outside `src/` and `Imperium.sln`). |

The economy is a placeholder with real behaviour (daily tax accrual = base × rate, so a command visibly changes the snapshot); it is deliberately not the M1.C economy.

## Contract v1 (frozen; changes go through the main agent and bump `m1-contracts-vN`)

- Commands: `SetTaxRate(Issuer, CountryId, BasisPoints)`; limit `Limits.MaxTaxBasisPoints = 4000` (test: equals the Sim constant).
- Results: exactly one `CommandResult(RequestId, Reject, Tick)` per request — at submit when rejected, otherwise when applied (or re-rejected) in the Input phase. Reasons: `UnsupportedCommand, NotController, UnknownTarget, OutOfRange`.
- `ISimHost`: `Tick`, `Snapshot` (immutable, replaced after `Advance`), `Submit` → strictly increasing request id, `Advance(ticks ≥ 1)`, `DrainResults`.
- Ordering: commands submitted before a tick are applied at that tick's Input phase in request-id order; `seed + CommandLog ⇒ same hash` is tested.
- Ids: `CountryId`/`PlayerId` are int wrappers; country ids are sequential from 1 and never reused. Money crosses as raw milli-units (`long`).
- Not in v1 (deliberately): save/load, time-control, events, history, goods/markets/settlements, cooldowns.

## Verification

- `dotnet build Imperium.sln -c Release`: 0 warnings, 0 errors. Tests: Core 278, Sim 24, Host 29 (incl. 11 headless), Architecture 355 — all green; M0.1 tests untouched.
- Architecture tests added (`LayeringTests`): per-project allowed reference table (new projects must be declared), Sim references only Core and no Godot/net/process assemblies, Api references nothing and exposes only records/enums/interfaces/readonly structs with init-only members and no mutable collections, Host public surface exposes no Sim/Core types, `Simulation` public entry points are exactly `Create, Validate, RunTick, StateHash, Countries`. Negative check done by hand: Sim→Api reference fails the layering test; `HttpClient` in Sim fails the build (RS0030).
- Headless proof: `dotnet run --project src/Imperium.Headless -- run --seed 42 --ticks 60 --set-tax 10:1:2500 --set-tax 20:2:100 --set-tax 5:1:9999` prints one accepted and two rejected (`OutOfRange`, `NotController`) results and the final snapshot. CI runs a 20-year headless run on all three OSes and `diff`s the outputs.

## Godot spike (4.7.2 .NET)

- **SDK restore:** `Sdk="Godot.NET.Sdk/4.7.2"` restores from nuget.org on an empty NuGet cache (`NUGET_PACKAGES` pointed at a fresh directory; log shows `GET https://api.nuget.org/v3-flatcontainer/godot.net.sdk/4.7.2/…`). No `nuget.config`, no local nupkg, nothing committed that depends on one. The earlier spike's local-feed fallback is not needed.
- **.NET 10:** builds with `net10.0` and `ProjectReference`s to `Imperium.Host`/`Imperium.Api`; the editor binary hosts the .NET 10.0.16 runtime.
- **Headless start + smoke:** `godot --headless --path client/Imperium.Client --quit-after 600` boots `Main.tscn`, creates a `SimHost`, submits `SetTaxRate`, advances 30 ticks, prints `IMPERIUM_SMOKE OK tick=30 … hash=2f23f2b505cb73d3` and exits 0 (non-zero if the snapshot does not reflect the command). That hash equals the `Imperium.Headless` hash for the same seed/commands — the Godot-hosted simulation is bit-identical.
- **CI:** job `client-smoke` (ubuntu): downloads Godot 4.7.2 mono from the official release, verifies the pinned SHA-512 (matches the official `SHA512-SUMS.txt`), builds the client, runs the smoke and compares the hash with Headless. Not a required check yet (as planned); promote after it has been green for a while.
- **Platform:** nothing Linux-specific in the project files; only the CI job downloads the Linux binary. Windows/macOS Godot jobs are a later addition; simulation CI stays on all three OSes.
- **Not yet verified:** running the editor with a display (GUI), Godot export, and `client-smoke` on a GitHub runner (first run happens in this PR).

## Next

1. Merge, then tag `m1-contracts-v1`.
2. M1.B world model (tables + generator) against these contracts; M1.A3 real client shell (menu, world scene, `HostBridge` accumulating delta × speed).
3. Save/load contract (`ISaveSection`) and `Table` restore API when M1.G starts (not part of A1).
