# The Eons of Nations — Visual Implementation Roadmap

Status: Draft v1 (2026-12-12). **This is not a milestone system.** It attaches visual work to the existing plan: M1 = `implementation/M1_IMPLEMENTATION_PLAN.md` (M1.A–M1.H); everything after M1.H waits for the ROADMAP re-baseline that plan already announces. Items are named `VIS-n` only so they can be referenced; the re-baseline decides their milestone.

Rule of thumb: **M1 is a 2D, province-level, parchment-style map and it is already a coherent look.** The 3D diorama is a post-M1 quality tier (ADR-0011) and must not touch M1 critical path (0 → A → B → C → D → G → H).

## 1. State at 2026-12-12

| Area | State |
|---|---|
| M1.A (shell), M1.B (world + client shell) | done on `feat/m1b-world-and-client`: 2D `MapCanvas`, `Palette`, `InspectPanel`, top bar, speed controls |
| M1.C–M1.H | not started |
| Visual direction | this change: `ART_DIRECTION.md`, ADR-0019 |
| 3D prototype | `client/prototypes/historical-diorama/` (standalone, not in `Imperium.sln`, not in CI) |
| Real assets | none |

## 2. Must be done for M1 (all small; none is a blocker)

| # | Item | Attached to | Why / limit |
|---|---|---|---|
| M1-V1 | Keep the existing provisional palette (`Palette.cs`) as the **Historical 2D map theme**; add a colour-blind check of the 8 country colours (script or table in the docs, not a UI feature) | M1.E | readability principle; ≤ 0.5 day |
| M1-V2 | Show ownership and selection only through colour, ink borders and the gold outline already present; no new map art | M1.E | cut list: "no theming work" |
| M1-V3 | Do **not** add 3D, shaders, assets or `VisualProfile` to `Imperium.Client` | all | scope protection |
| M1-V4 | Keep presentation logic Godot-free in `Imperium.Client/Logic` (already the pattern); view-models take snapshot → draw data | M1.E/F | prerequisite for the 3D tier reusing selection, formatting, history |
| M1-V5 | When M1.F adds charts/sparklines, use palette tokens, not literals | M1.F | single source of colour |
| M1-V6 | If M1.G/H screenshots are produced for acceptance, keep them at 1440×860 as in `m1b-screens/` | M1.H | comparable evidence |

Nothing in this table delays the first playable build.

## 3. Necessary for the first visual prototype → playable 3D view (after M1.H)

Ordered; each step ends in something the player (or the team) can look at. All depend on the post-M1 re-baseline.

| # | Item | Output | Exit check |
|---|---|---|---|
| VIS-1 | **Decide the 3D tier** after playing M1: ADR-0019 status → Accepted/Amended; define minimum GPU spec; verify prototype on a low-end/integrated GPU and on Windows | measurement table | frame times on ≥ 3 hardware classes recorded in `TECHNICAL_ART_ARCHITECTURE.md` §12 |
| VIS-2 | Contract v3 additions: per-cell elevation band + terrain class, river/coast flags per cell (or polylines) | `Imperium.Api` additive change + generator output | architecture tests green; hash unchanged unless world changes |
| VIS-3 | `WorldView` scene from the snapshot: terrain chunks + water + camera rig + level logic, **sim-driven** (province ownership colours/borders from the snapshot), no props yet | 3D view of the M1 world next to the 2D map | selection by cell works identically in both views |
| VIS-4 | `VisualProfile` + `HistoricalVisualProfile.tres` promoted into the client; `Palette` becomes profile-backed | one data source for colours | UI and 3D agree on owner colours |
| VIS-5 | Settlement presentation from snapshot (kind, population → size class) using **placeholder kit** (the prototype's procedural meshes) | towns at A/B/C | no layout code touches sim data |
| VIS-6 | Vegetation/prop scatter from `(seed, cell data)` (cosmetic determinism), distance-ranged | forests, fields | same snapshot ⇒ same scatter in two clients |
| VIS-7 | Army/unit presentation from snapshot (token / block / figures) | marching armies interpolated between ticks | no extrapolation past latest tick |
| VIS-8 | Benchmark scene + CI-able bench script on a GPU machine; budgets from §12 adopted or revised | numbers in docs | regression threshold defined |

## 4. Can wait until after the first playable 3D view

- **Hero asset kit (the real quality jump):** authored church/castle/mill/harbour, 3–4 house styles × 2 levels, tree/rock kit, unit models — per `ASSET_PIPELINE.md`. Start with *one* vertical slice (one town, Levels A–C) and review against the art direction before producing more. Prerequisites: Git LFS, `_template.blend`, export script, validator in CI.
- Terrain mesh chunking/LOD for map-sized worlds (needed as soon as VIS-3 uses full-map data; do it then, measured).
- World edge treatment (diorama base/sea frame).
- Level hysteresis, camera polish, edge-pan, photo mode.
- Hand-painted/triplanar hero terrain materials; seasonal tinting.
- Screen-space UI labels instead of `Label3D`.
- Time of day, weather, wind shaders, night light.
- Occlusion culling and impostors — only if a benchmark demands.

## 5. Future production (post-playable-3D)

Building classes by era/culture, industrial buildings and smoke/pollution cues, ports and ships, road/rail/bridge kit, city expansion visuals, battle/siege presentation, unit animation set, resource/production feedback VFX, construction states, destruction/ruins, per-culture styles, audio integration (`ART_DIRECTION.md` §12), localisation-safe world labels, accessibility options (colour-blind palettes, contrast), settings tiers (Low/Medium/High mapping to Mobile/Forward+ features), save-game thumbnails.

## 6. Specific to The Rise of Nexara (formerly Beyond the Walls; not scheduled)

Do not start before the Historical vertical slice passes its quality gate. Then, in order: (1) real `BeyondTheWallsVisualProfile.tres` replacing the crude probe; (2) crater terrain material set (strata, ash, glow veins) — shader *parameters/textures* first; (3) one fantasy settlement kit through the same pipeline; (4) creature rigs (dragons, species) with their own budget; (5) magical/steam VFX and emissive accents; (6) optional components (crater depth cue, steam vents); (7) music/ambience identity. It needs a fantasy simulation world (a separate project track) before any of it has something to present.

## 7. Conflicts with M1 found and recommended resolution

| Conflict | Resolution |
|---|---|
| ADR-0011 says the map is a data-texture shader; M1 plan says `_Draw`, province-level, no shader | M1 follows the plan (it is the accepted, newer decision for M1 scale). The data-texture/3D path is the post-M1 tier. No change to ADR-0011; ADR-0019 records the layering. |
| `Palette.cs` already labels itself "grand historical diorama" | Keep; it is the 2D theme and seed of the profile palette. Not a conflict, just a naming overlap — the 3D diorama is the later tier. |
| Brief asks for a visual prototype; M1 forbids rendering work on the critical path | Prototype is isolated under `client/prototypes/`, outside the solution and CI; zero M1 files touched. |
| Compatibility renderer remains a supported fallback (TECHNOLOGY_DECISION §6) | Holds for the 2D map. The 3D tier requires Vulkan; this is recorded as a product decision in ADR-0019, to be confirmed at VIS-1. |

## 8. Gates

1. No VIS item starts before M1.H acceptance unless the owner authorises it explicitly.
2. No asset production before VIS-1 and Git LFS are done.
3. Every visual claim in docs is backed by a screenshot or a measurement produced by the prototype/bench; "does not exist yet" is stated plainly.
