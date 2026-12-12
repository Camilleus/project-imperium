# M1.B — world model, generator and Godot client shell: implementation report

Date: 2026-12-12. Branch `feat/m1b-world-and-client`, stacked on `feat/m1a1-app-skeleton` (PR #4, still open at the time of writing; the tag `m1-contracts-v1` does not exist yet, so none was assumed).

## What was built

**World model and generator** (`Imperium.Sim/World/`, no Godot, integer arithmetic only)
- 48×32 cell grid cut into **24 provinces** by an integer Voronoi diagram around jittered sites on a 6×4 lattice (`WorldGenerator`). Detached slivers are repaired deterministically (found by the validator on seed 42; see Findings).
- Provinces are dealt to **1–24 countries** in lattice snake order, so every country is contiguous (demo: 4 countries × 6 provinces). Geography does not depend on the country count.
- **14 settlements** (city = one per country, town, village), placed by `Apportion` quotas and per-country seeded shuffles; one per province, on the province's centre cell.
- Province data: terrain (plains/hills/forest/mountains/steppe), coastal flag (touches the map edge), river flag, centre cell, sorted symmetric adjacency, 2–3 raw-resource deposits (richness 1–5; every country is guaranteed a food deposit).
- **12 goods** (6 raw, 6 made) as a C# table shaped like future JSON defs (`Goods`).
- `WorldValidator` checks ids, ownership, country contiguity, adjacency (valid / no self / symmetric / equal to the borders on the map), province cell connectivity, deposits, settlements, population sums, world connectivity. `Simulation.Create` throws if the generated world violates any of them.
- New RNG system id `WorldGenGeography = 2` (part of the replay format). The world is folded into `StateHash` once at creation. World content is static in M1.B; ownership changes come later.

**Contract v2 (additive over v1)** — `Imperium.Api`
- New ids `ProvinceId`, `SettlementId`, `GoodId`; new views `GoodView`, `DepositView`, `ProvinceView`, `SettlementView`, `MapView`.
- `WorldSnapshot` gained `Map`, `Goods`, `Provinces`, `Settlements` (constructor change; every v1 field is unchanged). Static parts are translated once by `SimHost` and shared by all snapshots.
- `Simulation` gained one public entry point, `World()`; the exact-entry-point architecture test now lists it. Commands, results, `ISimHost` and `NewWorldOptions` are untouched.
- The earlier M1 plan sketch (`PopulationByClass[3]`, `SetTaxRate(..., Class, ...)`, `Save/Load`) is not part of v2; it arrives with M1.C/G.

**Godot client** (`client/Imperium.Client`, Godot 4.7.2 .NET)
- `HostBridge` (owns the in-process `SimHost`, converts frame time to whole ticks via `SimClock`, forwards `Submit`, republishes snapshots/results), `MainMenu` (seed field, New Game, Quit), `WorldScreen` (top bar: date, Play/Pause, 1×/2×/5×, treasury, population, Menu; keys Space, 1, 2, 3), `MapCanvas` (province map, hover and gold selection outline, borders, terrain marks, rivers, settlement glyphs and names), `InspectPanel` (province, settlements, resources, neighbours, owner country; for the player's country a tax slider that issues `SetTaxRate` and shows the validated result).
- The client references only `Imperium.Api` and `Imperium.Host` and mutates nothing. Pure logic (`Logic/`: `MapGeometry`, `ViewFormat`, `SimClock`) has no Godot types and is unit-tested.
- Visual direction (provisional): muted pigment per country, terrain tint and grain painted into a soft texture, parchment/dark-wood frame, ink borders (thick between countries), hand-drawn terrain marks.
- Developer switches after `--`: `--smoke`; `--shot=PATH [--seed=N] [--select=ID] [--click=X,Y] [--days=N] [--speed=1..3 --wait=SEC] [--menu]`.

## Verification

| Suite | Tests (before → after) |
|---|---|
| Imperium.Core.Tests | 278 → 278 |
| Imperium.Sim.Tests | 24 → 468 |
| Imperium.Host.Tests | 29 → 35 |
| Imperium.Client.Tests (new) | 0 → 23 |
| Imperium.Architecture.Tests | 355 → 357 |
| **Total** | **686 → 1161**, 0 failed, 0 warnings |

- `tools/ci/expected_tests.json` regenerated (per-class counts only grew); `MIN_TESTS` raised 500 → 1100. No gate lowered, no architecture test weakened (one exact set extended by `World`).
- World tests: determinism and seed reproducibility, different seeds differ, 7 country counts × 60 seeds plus a 1000-seed sweep all valid, id uniqueness, settlement spread, resource coverage, geography features, 13 negative validator tests, world unchanged by 400 ticks, snapshot internal consistency, command validation and log replay in the larger world.
- Godot headless smoke: `IMPERIUM_SMOKE OK tick=30 … hash=b04bd7f3d547c07d provinces=24 settlements=14 goods=12 selectable=True`; the hash equals `Imperium.Headless run --seed 42 --ticks 30 --set-tax 0:1:2500`.
- Real GUI run under Xvfb (Mesa llvmpipe): a synthetic left click at window coordinates selects the right province (`selected=9`, `selected=2`); speed 5×/s for 3 s advanced exactly 15 ticks through `HostBridge._Process`.
- Screens: `m1b-screens/menu.png`, `world-select.png` (foreign province), `world-owned.png` (own province with tax control, day 120).
- CI: see the PR checks; cross-OS results were not available locally. `client-smoke` now runs with `-- --smoke`.

## Findings

- The validator caught a real generator defect (seed 42: a province split into two pieces by the integer Voronoi); fixed by `RepairFragments`, covered by the 1000-seed sweep.
- **Command identity for AI (affects M1.D):** `PlayerId 0` means "AI", but `Simulation.Validate` rejects `Issuer <= 0` (`NotController`). A scripted AI therefore cannot use the same validated command path until AI controllers get a positive issuer identity. Decide this at the start of M1.D, not after.
- Untracked `client/prototypes/historical-diorama/` appeared in the working tree during this work (not created by this branch). It was left untouched and uncommitted.

## Known limitations

- The player always rules country 1 (contract: player *i* controls country *i*). Choosing a country needs a `NewWorldOptions` extension.
- Goods are a C# table, not JSON; the world is static (no ownership change); rivers are a flag plus a decorative line, not a simulated network; map is province-level only, no zoom or pan.
- The tax button path was verified visually and by the host tests, not by an automated GUI test. No automated rendering test exists; screenshots were taken by hand.
- Godot is exercised on Linux only. Economy, population dynamics and AI do nothing yet; the treasury moves only through the placeholder tax accrual.
- Time control stays in the client (`SimClock`); it is not a sim command (ADR-0015 note).

## Remaining toward M1.C

1. Tables for companies, markets, households per settlement class; ledger contract (money and goods conservation) — the world already carries goods, deposits and settlement populations to seed them.
2. Decide the AI issuer identity (above) before M1.D.
3. Replace `Country.TaxBase` (random placeholder) with a figure derived from the economy.
4. Save/load (`Table` restore API, `ISaveSection`) and a world section; promote `client-smoke` to a required check once stable.
