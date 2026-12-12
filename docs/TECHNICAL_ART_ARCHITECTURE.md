# The Eons of Nations — Technical Art Architecture

Status: Draft v1 (2026-12-12). Decision record: `ARCHITECTURE_DECISIONS/0016-world-visual-profiles-and-presentation-tiers.md`. Companion: `ART_DIRECTION.md`, `ASSET_PIPELINE.md`, `VISUAL_ROADMAP.md`.

Scope discipline: this document defines how presentation consumes simulation data and how a second world can be added without a rewrite. It does **not** add scope to M1.

## 1. What exists today (verified in the repository, not in earlier reports)

| Fact | Evidence |
|---|---|
| Client is Godot 4.7.2 .NET in `client/Imperium.Client`, outside `Imperium.sln`, references only `Imperium.Api` + `Imperium.Host`. | `Imperium.Client.csproj`, `docs/TECHNICAL_ARCHITECTURE.md` §2 |
| M1 map is **2D**: ~1,500 integer cells drawn with `_Draw` (`MapCanvas`), flat per-owner colour, terrain tint/grain, ink borders, terrain marks, settlement glyphs. No 3D scene, no shaders, no assets, no `.tres` resources. | `client/Imperium.Client/MapCanvas.cs`, `Palette.cs`, `docs/implementation/m1b-screens/` |
| Presentation data = immutable `WorldSnapshot` (`Map`, `Provinces`, `Settlements`, `Goods`, `Countries`). Provinces carry terrain class, coast/river flags, centre cell, deposits; settlements carry kind and a cell position. | `src/Imperium.Api/Snapshots.cs`, `World.cs` |
| Host is synchronous; client calls `Advance` from `_Process`; snapshots are rebuilt after ticks. | `M1_IMPLEMENTATION_PLAN.md` §3 |
| ADR-0011 already decides: client reads immutable snapshots; map = data-texture shader; **optional 3D terrain is a later quality tier using the same data**; city view = instanced meshes driven by aggregates. | ADR-0011 |
| `TECHNOLOGY_DECISION` §6: map renderer targets lowest-common-denominator (Forward Mobile/Compatibility-capable), fancy effects are optional tiers. | `TECHNOLOGY_DECISION.md` |
| A standalone 3D prototype now exists and runs on Vulkan/Forward+: `client/prototypes/historical-diorama/`. It is not wired to the sim. | this change |

Constraint that follows: the 3D diorama is a **presentation tier on top of the existing contract**, not a replacement for the M1 2D map, and must not demand sim changes.

## 2. Principle: Simulation state → presentation data → visual scene

```
Imperium.Sim ──(Host builds)──► WorldSnapshot (Api, immutable)
                                     │  read-only
                          ┌──────────▼───────────┐
                          │ Presentation layer   │  Godot-free where possible (client/Imperium.Client/Logic, tested)
                          │  view-models, palettes│  - which style/LOD/state icon for each entity
                          └──────────┬───────────┘
                                     ▼
                          Godot scene (nodes, MultiMesh, shaders)
```

Rules (enforced by review; layering already enforced by architecture tests: Client never references `Imperium.Sim`):

1. The scene never computes economy, politics or military outcomes and never writes to the snapshot.
2. Anything the player could mistake for state must come from the snapshot (ownership, size class, army strength tier, shortage icons). Pure decoration (tree placement, cloud shadows, smoke) may be generated client-side.
3. **Cosmetic determinism:** decoration is a pure function of `(world seed, snapshot cell/province data, profile)`. Two clients with the same snapshot show the same forests and field layout. No wall-clock/`randf()` for layout; `RandomNumberGenerator` is seeded from the world seed and cell id. This is not sim determinism (floats are fine here), only visual consistency in multiplayer.
4. Animation may interpolate between two snapshots (e.g. army token along a road between tick N and N+1) but never extrapolates past the latest authoritative state and never feeds back.
5. Gameplay-relevant geometry (coastline, rivers, province borders, resource sites) is authored by the generator in the sim and delivered in the snapshot; the renderer only *draws* it with more detail. It may refine a border visually but never moves it across a cell the sim says belongs to someone else.

### Data the 3D tier needs that the snapshot does not yet have

M1.B gives cell→province, terrain class, coast/river flags and settlement cells. The diorama additionally wants: a per-cell **terrain class + coarse elevation band** and river/coast **polylines or per-cell flow flags**. Recommendation: add these to `MapView` as an additive Api change **after M1** (contract v3) when the 3D tier starts; until then the 2D map is sufficient and nothing is required. The prototype uses an internal procedural landscape as a stand-in.

## 3. Godot rendering architecture

- **Renderer:** Forward+ (Vulkan) for the 3D tier; the prototype enables MSAA 2×, screen-space AA, SSAO, glow, ACES tonemap, fog with aerial perspective, far DoF, 4-split directional shadows. *Mobile* is the intended lower tier (disable SSAO/glow/DoF). *Compatibility* (OpenGL) lacks parts of this stack; it remains a supported renderer **only for the 2D map** (ADR-0011/TECHNOLOGY_DECISION §6) — the 3D tier requires Vulkan-capable hardware. This is a decision with a product consequence and is recorded in ADR-0019.
- **No compute shaders, no custom render passes, no GDExtension, no plugins** in the first 3D tier. Everything demonstrated uses stock `Environment`, `CameraAttributesPractical`, `DirectionalLight3D`, `MultiMesh`, `ShaderMaterial` (spatial), `GPUParticles3D`, visibility ranges.
- **One renderer, one scene architecture** for all worlds. World differences are data + assets (§6).

### 3.1 Scene hierarchy (3D tier, target)

```
WorldView (Node3D)                      — owns profile, snapshot subscription
├─ Environment: WorldEnvironment/Sun    — from VisualProfile
├─ CameraRig → Camera3D                 — one rig, level derived from distance
├─ TerrainLayer
│   ├─ TerrainChunk[n] (MeshInstance3D) — chunked mesh, one terrain ShaderMaterial (per profile material set)
│   ├─ Water (sea, rivers)              — one water ShaderMaterial
│   └─ Roads/Borders (ribbon meshes)    — rebuilt only when ownership/roads change
├─ PropLayer (MultiMeshInstance3D per prop class per chunk) — trees, rocks, bushes, hay …
├─ SettlementLayer                      — per settlement: houses (MultiMesh per style), landmarks (scenes), label
├─ UnitLayer                            — formations (MultiMesh), strategic tokens
├─ EffectsLayer                         — smoke, birds, ambient; all visibility-ranged
└─ OverlayLayer                         — selection, borders, route previews (strategic data overlays)
HUD (CanvasLayer)                       — existing UI scenes; never children of WorldView
```

The prototype implements this flat inside one script for speed; production splits each layer into its own node/script and each consumes a snapshot slice.

## 4. Camera system — recommendation

**One continuous orbit camera; levels A/B/C are a function of distance** (prototype: `CameraRig.cs`). Rejected: separate presentation modes/scenes per level (duplicated culling and selection code, discontinuous UX, no benefit — the three levels differ in *what is drawn*, not *how the world is positioned*).

- Inputs: wheel zoom (exponential), pan on drag/WASD (speed ∝ distance), rotate (Q/E, Shift-drag), terrain-following target height.
- Pitch is a smooth function of zoom (≈ 30° close, ≈ 58° far); FOV is fixed narrow (34°) for the diorama feel.
- `Level = f(distance)` with hysteresis (to add; the prototype has none) drives: label/token scale, which prop classes are visible, overlay opacity, particles, DoF, shadow distance.
- Camera bounds clamp to the map; edge-of-world is handled by sea/fog, not a visible void (prototype shows a mountain cut at the north edge — to be solved by a world-edge treatment in the art pass).
- Selection/picking in 3D reuses the **cell id lookup** already in the snapshot (ray → terrain height → cell → province), never per-mesh physics picking.

## 5. Terrain

- One terrain material for the whole map. Colour comes from procedural slope/altitude blending plus **vertex masks** (R = farmland, G = forest floor, B = dirt/road) and a noise texture for breakup; palette uniforms come from the profile. Result in the prototype: no texture atlas, one draw per terrain chunk, readable fields/forests/roads.
- Terrain mesh is chunked (e.g. 64×64 cells per chunk) with frustum culling and 2 mesh LODs (full / ½ resolution beyond B). The prototype is a single 200×200-quad mesh (80k tris) — fine at this size, will not scale to ~10⁵ cells without chunking.
- The 2D data-texture map (ADR-0011) remains the strategic **overlay/map-mode** renderer (owner, price, population overlays). The 3D terrain samples the same textures for overlays. No second source of truth.
- Hand-authored hero textures (rock, soil) via triplanar are an upgrade path, not required for the first tier.

## 6. World presentation profiles

`VisualProfile` is a Godot `Resource` (see `client/prototypes/historical-diorama/VisualProfile.cs`, `profiles/*.tres`). Two instances: `historical.tres` (reference) and `beyond_the_walls_probe.tres` (probe).

**In the profile (data):** sun colour/energy/angle; sky, fog, ambient; saturation/contrast/glow; terrain palette; water colours; architecture and foliage palettes; border colour; cloud-shadow and paintiness strengths; DoF.

**Next to the profile (data, to add when needed):** `AssetLibrary` reference (a resource listing mesh sets per building class/style/era and prop sets), `MaterialSet` (terrain shader parameters/textures), level thresholds, `AudioProfileId`.

**Not data — specialised scenes/scripts:** world-specific presentation components (e.g. a crater depth cue, steam vents) implemented as optional child scenes the profile lists (`PackedScene[] OptionalComponents`). Code in `WorldView` knows only "instantiate listed components"; it never branches on world id.

**Rule:** no `if (world == X)` in rendering code. If a branch is tempting, it belongs in the profile, an asset library or an optional component.

What the probe proved (`docs/art/probe_beyond_view_*.jpg`): swapping the profile alone changes light, sky, fog, grading, terrain, roofs, foliage, border colour — the same scene, shaders, camera and levels. What it also proved: palette alone is not a fantasy world; buildings, vegetation and creatures must be new assets. That is the intended split.

## 7. Materials and lighting

- **Terrain:** one spatial shader (`terrain.gdshader`). **Water:** one shader (`water.gdshader`). **Props/buildings:** `StandardMaterial3D` with vertex colour (sRGB) + per-instance tint, roughness ≈ 0.9, low specular; authored assets will use the same material standard with 1–2 small textures (see `ASSET_PIPELINE.md`).
- Gotcha recorded: vertex colours default to *linear* in Godot; set `VertexColorIsSrgb = true` or everything looks washed out (this was the single largest quality jump in the prototype).
- **Lighting:** one directional light + sky ambient. Shadows 4-split, max distance ~320, bias tuned. No dynamic point lights in the first tier; night/lantern light is a later optional layer.
- **Environment/atmosphere:** Fog density and aerial perspective are profile values; DoF distance follows camera distance (so Level A is never blurred).
- **Strategic readability shader features:** territory emphasis (desaturate outside the selected/owned area at Level A), border ribbons, label/token scaling.

## 8. Asset loading

- Mesh/material libraries are Godot resources loaded at world start by profile + era; nothing is loaded per frame. `ResourceLoader.LoadThreadedRequest` for the library; show the existing loading UI.
- Instance data (positions/colours) is built from the snapshot and written to `MultiMesh` buffers once per chunk, and rebuilt only when that chunk's source data changes (ownership, building level, construction).
- Hot reload and tooling for artists is Godot's own editor; no custom loader.

## 9. Unit, building and effect presentation

- **Buildings:** a settlement is a set of building *records* (`class`, `level`, `style`, `cell/slot`) from the snapshot (post-M1; M1 only has settlement kind + population). Presentation maps `(class, level, style)` → mesh via the profile's asset library. Houses are `MultiMesh` per `(mesh, palette variant)` — the prototype uses 12 MultiMeshes for 64 houses; production should bake palette variants into a small texture atlas/colour texture instead of one MultiMesh per colour to keep draw calls flat.
- **Units/armies:** snapshot gives `(army id, position along edge, strength tier, owner)`. Level A token, Level B formation block, Level C individuals — the same record, three renderers selected by level.
- **Effects:** smoke, cloud shadows, water, ship bobbing, windmill — time-driven, visibility-ranged (prototype ends smoke at 100 units, people at 85, bushes at 95). Particle budget in §12.
- **Animation philosophy:** loops and interpolation only; no animation-driven state, no root motion that moves authoritative position; skeletal animation only for hero units at Level C, instanced vertex-animation (texture-based) when many are needed — deferred until measured.

## 10. UI integration

- UI stays Godot `Control`s (ADR-0011). The 3D world is a `SubViewport`-free direct render under a `CanvasLayer` HUD in the first tier; the 2D map screen and the 3D world screen share the same HUD scenes and `HostBridge`.
- World-anchored UI (settlement names, army labels) uses `Label3D` in the prototype; production should use screen-space `Control`s positioned from `Camera3D.UnprojectPosition` to get consistent typography/localisation (Polish plural rules, ADR-0012) — `Label3D` is a prototype shortcut.
- Colour tokens (owner colours, selection gold, ink, parchment) live in one `Palette`/profile; the M1 `Palette.cs` is the seed.

## 11. LOD, occlusion and visibility

| Mechanism | Use | Status |
|---|---|---|
| Camera-distance levels A/B/C | what classes are drawn, label scale, overlays | prototype ✔ |
| `VisibilityRangeEnd` + fade | small props, people, smoke | prototype ✔ |
| `MultiMesh` instancing | trees, rocks, houses, people | prototype ✔ (~900 trees, 64 houses, 64 people) |
| Terrain chunking + mesh LOD | maps beyond ~10⁴ cells | to build; measure first |
| Per-asset mesh LOD (auto) | authored buildings, landmarks | use Godot import LOD generation; see pipeline |
| Impostors/billboards for far trees | only if measured necessary | deferred |
| Occlusion culling | not needed: top-down strategy view, little occlusion | deferred; revisit with dense city meshes |
| Simulation LOD (ADR-0010) | decides how much *detail data* exists per region | presentation draws what the snapshot has |

## 12. Performance: initial budgets and measurements

**Measured (prototype, RTX 5060 Laptop GPU, Vulkan Forward+, 1600×900, vsync off, 300 frames per stop; `./run.sh --bench`):**

| View | frame ms | fps | draw calls | triangles |
|---|---|---|---|---|
| A strategic | 3.05 | ~327 | 81 | 671k |
| B regional | 2.71 | ~369 | 126 | 1.20M |
| C local | 2.26 | ~442 | 108 | 1.20M |

Content (printed by the prototype as `INVENTORY`): 909 trees, 420 rocks, 356 bushes, 70 haystacks, 64 houses, 64 people, 7 particle emitters, ~10 landmark meshes, 80k-triangle terrain, shadows + SSAO + glow + DoF + MSAA 2×. **This says only that the techniques are cheap on a discrete laptop GPU.** Not measured: integrated GPUs, Windows/macOS, high resolutions, 1,000+ settlements, 10k units, map-sized terrain. Do not extrapolate.

**Initial budgets (targets, to be validated on the reference low-spec machine once defined):**

| Item | Budget |
|---|---|
| Frame time | 16.6 ms @ 1080p on the minimum-spec GPU (to be named), 8.3 ms on the dev GPU |
| Draw calls | ≤ 600 at Level B (prototype: 126) |
| Visible triangles | ≤ 3M at any level (prototype: ≤ 1.2M) |
| Dynamic shadow casters | everything static except units; shadow distance ≤ 320; one directional light |
| Particles | ≤ 40 emitters / 2,000 live particles, all visibility-ranged |
| Material count in a frame | ≤ 60 |
| Texture memory | ≤ 1.5 GB VRAM total at 1080p, ≤ 512 MB for world assets |
| Per-frame CPU in presentation | ≤ 2 ms; no per-frame allocation in `_Process` paths |

**Profiling strategy:** (1) the prototype's `--bench` mode becomes a CI-able scripted camera path that prints frame ms/draws/tris (self-hosted GPU runner or manual per release — GitHub-hosted runners have no GPU; software Vulkan numbers are not representative); (2) Godot's built-in profiler/monitors (`Performance.Monitor.RenderTotal*` used in the HUD) for draw calls; (3) `dotnet-counters` for allocations in presentation code; (4) fixed benchmark scenes at 3 densities (current prototype; 10× houses/props; map-sized terrain) before any optimisation is accepted. **Rule: optimisation requires a before/after number from this suite.**

**Features that can be added later without touching core architecture:** time-of-day, seasons, weather, volumetric fog, vegetation wind shader, more VFX, outline/rim accents, terrain mesh LOD/chunking, impostors, hero-unit animation, night lights, decals, richer water (depth fog, reflections), better shadows (e.g. cascade tuning), photo mode.

## 13. Asset pipeline (summary)

See `ASSET_PIPELINE.md`. Key interface to the architecture: assets are delivered as Godot resources in per-world libraries (`assets/<world>/…`), validated by a script, referenced from the profile's `AssetLibrary`, never by hard-coded paths in scene code.

## 14. Extension points for future worlds

1. `VisualProfile` — add fields only when the Historical profile uses them too or a probe shows they are needed.
2. `AssetLibrary` — new world = new library with the same class/style keys.
3. Terrain `MaterialSet` — new shader *parameters/textures* first; a new shader only if the model (slope/altitude/masks) cannot express it.
4. `OptionalComponents` — world-specific scenes (crater edge, steam network overlays) listed in the profile.
5. `Palette` tokens — UI/owner colours per profile.
6. Audio profile id — see `ART_DIRECTION.md` §12.

Explicitly **not** extension points: a second renderer, a second camera system, per-world scene hierarchies, per-world snapshot types.

## 15. Open risks

| Risk | Mitigation |
|---|---|
| Procedural primitives hit the "generic low-poly" anti-goal at Level C | authored hero assets for landmarks/houses first; see roadmap |
| Forward+ requirement excludes weak/old GPUs from the 3D tier | keep the 2D map as the always-available mode; define minimum spec; Mobile renderer fallback tested early |
| Material/draw-call growth with palette variants | colour-texture atlas + per-instance data instead of one MultiMesh per colour |
| Snapshot lacks elevation/river geometry | contract v3 addition when 3D tier starts; cosmetic fallback exists |
| Visual scope creep into M1 | `VISUAL_ROADMAP.md` gates; prototype stays under `client/prototypes/` |
