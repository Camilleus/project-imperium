# ADR-0019: One renderer, data-driven world visual profiles, 3D diorama as a post-M1 presentation tier

- Status: Accepted conditionally (2026-12-12), renumbered from 0016 to avoid a clash with the world-identity ADR
- Date: 2026-12-12

## Context
The product will host several worlds on one simulation platform: **The Eons of Nations** first, later *The Rise of Nexara* (fantasy/steampunk; formerly Beyond the Walls). They must look related but not identical. The M1 client is a 2D province map (`_Draw`); ADR-0011 already allows an optional 3D terrain tier driven by the same snapshot data. A standalone prototype (`client/prototypes/historical-diorama/`) shows that a stylised 3D diorama is feasible with stock Godot features, and that the same scene can be re-skinned by swapping a profile resource (palette, light, atmosphere). The prototype also shows that procedural primitives alone do not reach the intended fidelity; authored assets are required.

## Decision
1. **One renderer architecture for all worlds.** No per-world renderers, cameras or scene hierarchies; no `if (world == …)` in rendering code.
2. **`VisualProfile` is a Godot `Resource`** (data): palette, light, sky/fog/post, terrain and water parameters, architecture/foliage palettes; plus (when needed) an `AssetLibrary` and `MaterialSet` reference, an optional list of world-specific scene components, and an audio profile id. `HistoricalVisualProfile` is the reference implementation; `BeyondTheWallsVisualProfile` is created only when that world starts. The current `beyond_the_walls_probe.tres` is a throwaway probe.
3. **Presentation consumes only `WorldSnapshot`.** Cosmetic detail (vegetation, field layout, effects) is a pure function of `(world seed, snapshot data, profile)`; authoritative or gameplay-relevant geometry comes from the sim via the snapshot. Animations interpolate, never extrapolate, never feed back.
4. **Camera:** one continuous orbit camera; presentation levels A/B/C are derived from distance, not separate modes.
5. **Tiering:** the M1 2D map remains the always-available renderer (any GPU/renderer, including Compatibility). The 3D diorama is an optional later tier requiring a Vulkan-capable GPU (Forward+; Mobile as a lower setting). Minimum spec to be defined at VIS-1 from measurements.
6. **No custom render passes, compute shaders or GDExtensions** for the first 3D tier; stock Godot features only. Optimisation requires measured before/after numbers from the benchmark scene.
7. **Asset pipeline:** glTF binary from Blender, Git LFS, sidecar metadata, scripted validation (`ASSET_PIPELINE.md`); AI output is concept/reference or a starting layer, never an unreviewed shipping asset.
8. **M1 is untouched:** no 3D, shader, asset or profile work enters `client/Imperium.Client` before M1.H.

## Consequences
+ A second world is mostly data and assets; the Historical layer is not rewritten.
+ M1 critical path is unaffected; the prototype lives outside the solution and CI.
+ Clear contract for the future snapshot additions (elevation band, terrain class, river/coast flags) — additive, post-M1.
− Two map renderers (2D map, 3D view) must share selection, palette and overlay data, which costs discipline.
− The 3D tier excludes GPUs without Vulkan; mitigated by keeping the 2D mode.
− Fidelity depends on authored assets (cost and schedule are not yet estimated).

## Alternatives rejected
- Separate renderer/scene tree per world: duplicated systems, divergence, double maintenance.
- Hard-coding the fantasy look into shaders/materials of the Historical renderer: blocks reuse and violates "Historical remains the reference".
- Replacing the M1 2D map with 3D now: violates M1 scope and critical path.
- Chasing quality with more procedural code instead of authored assets: prototype evidence (Level C) shows the ceiling.

## Status amendment (2026-12-12)
Accepted by the product owner as direction, on these conditions: (C1) a visual profile is data for mood only and never substitutes authored world assets and presentation content; (C2) the VIS-1 performance validation is completed and the minimum spec is measured before any 3D work is scheduled; (C3) no 3D, shader, asset or profile code enters `client/Imperium.Client` before M1.H — the 2D province map remains the production fallback; (C4) renumbered 0016 → 0019. Content identity (ADR-0016) stays separate from visual identity: presentation data is never part of the manifest or the state hash.
