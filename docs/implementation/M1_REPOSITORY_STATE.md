# M1 — Repository state (verified 2026-12-11)

Everything below was checked directly (git, `gh`, local build/test, a Godot spike). Items marked **[not verified]** could not be.

## 1. Git and GitHub

| Item | State |
|---|---|
| Inspected baseline | `feat/m0.1-core-verification` @ `2832f29` (`origin` identical, working tree clean) |
| `main` | `303a6f5` (docs only). M0.1 branch is **22 commits ahead, 0 behind** |
| PR #1 `chore/licensing-split` → `main` | OPEN, mergeable, CI green. Its 3 commits are **ancestors of the M0.1 branch** |
| PR for `feat/m0.1-core-verification` | **None exists.** M0.1 work is entirely unmerged |
| CI on `2832f29` (run 48882661807) | success (build-test × 3 OS, probe-compare) |
| CI on `0c6ee45` (the "M0.1.1 progress" report commit) | **failure** (run 48876628787, Windows CRLF test bug); fixed by `cf9f70b`, green since run 48877794987 |
| `main` protection (read via API) | PR required, 0 approvals, 4 required checks (`build-test` × 3, `probe-compare (cross-platform)`), strict up-to-date, enforce_admins on, no force-push/deletion |
| Integration baseline for M1 | M0.1 branch head until M0.1 is merged; then `main`. See decision D1 in the plan |

Consequence: merging the M0.1 branch via one PR also supersedes PR #1. Nothing was merged or pushed by this assessment.

## 2. Local toolchain

| Tool | State |
|---|---|
| .NET SDK 10.0.405 | `~/.dotnet/dotnet` (not on default `PATH`; `export PATH=$HOME/.dotnet:$PATH`). Matches `global.json` |
| Godot 4.7.2 mono | `~/imperium-tools/godot-4.7.2/…/Godot_v4.7.2-stable_mono_linux.x86_64`; `--headless` runs |
| `dotnet build` / `test` (Release) | 0 warnings, 0 errors; **592 tests pass** (Core.Tests 278, Architecture.Tests 314) |
| Doc discrepancy | `M0.1_ACCEPTANCE_REPORT.md` §2 lists Core 314 / Architecture 278; the test runner reports the reverse. Total (592) agrees. Cosmetic |
| **Godot ↔ net10 spike** | Throwaway project (not committed): `Godot.NET.Sdk/4.7.2`, `TargetFramework net10.0`, `ProjectReference` to `Imperium.Core`, run with `--headless`. Printed a value computed by `Imperium.Core` on `.NET 10.0.16`. **Godot 4.7.2 can host our net10 library.** Godot.NET.Sdk was restored from the editor's local nupkg folder; **restore from nuget.org on CI/other OSes is [not verified]** |

## 3. Inventory

**Exists, working, reusable** (`src/Imperium.Core`, ~600 lines, no dependencies):
`Fixed` (Q32.32), `Money`/`Quantity` (long milli-units, `Split`/`MulRatio`), `Apportion`, `Rng` (`Derive(seed, systemId, tick, partition)` — stateless per tick, so save needs only seed + tick), `Id<TKind>` + `Table<,>` (monotonic IDs, tombstones, ascending iteration), `EventBus` (typed, ordered flush), `GameDate` (360-day year), `Frequency`/`Tier` (bucketed tiers), `StateHasher`.

**Exists, verification infrastructure:** banned-API analyzers scoped per project (Simulation / Io lists), 278 Core tests incl. oracle/reference comparisons, 314 architecture tests (Godot ban in `src/`, Core has no references, build-config guards on every project), test-count ratchet (`tools/ci/expected_tests.json`), mutation harness, cross-OS probe comparison incl. JIT/GC matrix.

**Exists, not a game:** `src/Imperium.DeterminismProbe` — a synthetic settlement/merchant scenario (435-line `Scenario.cs`). Its patterns (grain/population ledgers, per-entity RNG streams, hash snapshot, invariant checks) are the template for the real sim. It is **not** the M1 simulation and must stay frozen.

**Does not exist:** `Imperium.Sim`, `Api`, `Host`, `Content`, `Persistence`, `Headless`, any Godot project/scene/UI/map, world generation, scheduler/phases, command queue/validation, snapshot publisher, save/load (no `Table` restore, no section writer), economy of any kind, AI, networking, Godot in CI. `docs/TECHNICAL_ARCHITECTURE.md` describes the target layout; none of it beyond Core is built.

## 4. Known blockers and risks for M1

1. **Open numeric decisions** (`M0.1_DEFECTS_AND_DECISIONS.md` C): rounding (currently truncate toward zero), overflow (currently `checked` → exception), `Frequency.DeltaDays`, `Table` restore semantics, `StateHasher` v1 contract, RNG version in saves. M1 needs them settled → proposed in **ADR-0014** (Proposed).
2. **Multiplayer is not committed in existing docs** (`GAME_DESIGN_DOCUMENT` line 129: "no commitment"; `SIMULATION_DESIGN`: "Lock-step … Not a goal"). The M1 brief makes it a first-class constraint → contradiction resolved in **ADR-0015** (Proposed).
3. **ROADMAP numbering clash.** `ROADMAP.md` M1 = headless world/scheduler/population; the playable client is M4. The brief's "M1" is a reduced vertical slice spanning roadmap M1–M4. The plan treats it as such and does not rewrite the ROADMAP; owner should confirm renaming (decision D2).
4. **`Table` cannot be restored** (no way to rebuild tombstones/`LastAllocatedId`) → small additive Core change needed for save/load.
5. **ADR-0011 says the map approach was "validated by Spike B"**; no spike code or result exists in the repo. Treat as unvalidated; M1 uses a simple map (see plan) and does not depend on it.
6. **Architecture test `NoSourceProject_ReferencesGodot`** scans all of `src/`. The Godot client therefore lives in `client/` (outside `src/`, outside `Imperium.sln`), not `src/Imperium.Client` as the architecture doc says.
7. **Per-class test manifest** (`expected_tests.json`) fails CI when a test class is added without regenerating it → single integration point; see workstreams doc.
8. Probe findings still open from M0.1 (trade dies out in long run; RNG statistical quality unproven). They affect confidence in *economy tuning*, not in determinism.
