# The Eons of Nations — Art Direction

Status: Draft v1 (2026-12-12). Owner-approved direction (brief), made concrete here. Evidence: `client/prototypes/historical-diorama/` and `docs/art/*.jpg`. Companion: `TECHNICAL_ART_ARCHITECTURE.md`, `ASSET_PIPELINE.md`, `VISUAL_ROADMAP.md`.

Imperium is a grand strategy game first. Art exists to make the state of the world **readable, believable and attractive**, in that order.

## 1. Identity in one paragraph

One product, two visual directions. **The Eons of Nations — Grand Historical Diorama**: a living tabletop of a real-feeling past; believable proportions, painterly materials, warm natural light, strong silhouettes. **The Rise of Nexara — Stylized Fantasy Illustration**: the same diorama language pushed toward illustration — more expressive shapes, more saturated and unusual colour, magical light. The Rise of Nexara was formerly called Beyond the Walls in working documents. Same camera, same readability rules, same UI skeleton, same renderer. Different assets, palettes, lighting and presentation rules.

## 2. Shared visual principles (both worlds)

1. **Readability beats detail.** At every zoom level the player can answer "whose is it, what is it, what state is it in" within a second. If a detail does not help that or the mood, it is cut.
2. **Silhouette first.** Each building class, unit class and landmark has a recognisable outline at strategic distance (see §6). Colour is the second signal, texture the third.
3. **Value structure before hue.** Land is mid-value and calm; things the player acts on (settlements, armies, borders, selection) carry the highest contrast and saturation. Check every new asset in greyscale.
4. **One light, one mood per world.** A single sun-like key light with soft shadows, sky-derived ambient, mild aerial perspective. No per-asset lighting tricks.
5. **Stylized, not simplified.** Materials are painterly (hand-painted or procedurally broken-up colour, low specular, no plastic sheen); shapes carry believable construction detail (stone bases, timber frames, overhanging roofs, chimneys). Flat primitives with flat colour are placeholders, not a style (see §9).
6. **Diorama scale.** The world is a model of a world: slightly narrow field of view, camera pitched down, mild depth-of-field and haze at distance, small clustered props that give life without clutter.
7. **Motion is ambient and cheap.** Drifting cloud shadows, water, smoke, sails, windmills, people — all decorative, all driven by time, never by authority over state.
8. **State is shown, not guessed.** Anything that is simulation state (ownership, prosperity, war, shortage) has a presentation rule defined in data; art does not invent it.

## 3. The Eons of Nations — Grand Historical Diorama

**Feel:** a beautiful, living historical model; Civilization VI's clarity, Humankind's terrain painting, Anno 1800's settlement density and industrial charm, Civilization V's restraint.

| Aspect | Direction |
|---|---|
| Terrain | Soft, readable relief; slope/altitude-blended ground (grass → dry grass → rock → snow); field patchwork around settlements; sand at shores; clear rivers and coasts with shore foam. Painterly colour variation, never photographic textures. |
| Palette | Natural, slightly lifted: greens skew olive/yellow-green, rock warm grey, soil ochre, roofs terracotta/slate/thatch, water teal→deep blue. Saturation ≈ 1.0–1.1 after tonemap. No neon, no pure primaries. |
| Light | Warm key (≈ 5500 K, soft), cool sky ambient, gentle shadows, ACES-class tonemap, light glow, faint haze. Late-morning default; time of day is a later option, not a requirement. |
| Architecture | Recognisable historical vocabulary per culture/era (gabled timber-and-plaster, stone churches/towers, curtain walls, mills, harbours, later factories). Style variants are mesh sets + palette, selected by data. |
| Units | Believable proportions (not chibi), readable formations; individual figures only at Level C; banners and tokens carry identity at Level A. |
| Atmosphere | Cloud shadows, chimney smoke, moving water, sails, mill blades, birds/dust later. |

## 4. The Rise of Nexara — Stylized Fantasy Illustration (future)

Out of scope for implementation until The Eons of Nations' pipeline is proven (see `VISUAL_ROADMAP.md` §5). Direction only:

- More expressive silhouettes and exaggerated proportions; imaginative architecture, crater-scale terrain, steam machinery, runes, dragons, unusual species.
- More saturated, unusual palettes (teals, magentas, ambers); stronger rim/emissive accents for magic and magical coal; stronger atmospheric haze and volumetric-feeling light.
- Illustration-like shading: more pronounced colour shifts in shadow, optional outline/rim accents, richer post (bloom, grading).
- **Must still read as The Eons of Nations:** same camera, same level A/B/C behaviour, same UI chrome, same value-structure and silhouette rules, same border/ownership language. It is *not* childish, *not* Roblox-like, *not* a different game.

A palette-only probe of this direction (same scene, different profile) is in `docs/art/probe_beyond_view_*.jpg`. It is intentionally crude: it proves the profile mechanism, not the art. Geometry (architecture, vegetation, creatures) is what actually makes the fantasy world, and that is asset work.

## 5. What differs between profiles

| Axis | The Eons of Nations | The Rise of Nexara |
|---|---|---|
| Palette, sky, fog, grading | natural, warm-neutral | saturated, unusual, magical |
| Light | single warm sun | stronger colour contrast, emissive accents, more bloom |
| Terrain materials | grass/rock/field/sand/snow set | crater strata, ash, crystal, glow veins (new material set, same shader architecture) |
| Architecture / vegetation / units | historical mesh libraries | fantasy/steampunk mesh libraries |
| Atmosphere / VFX | smoke, clouds, water | steam, embers, magic motes, dragon flybys |
| Optional components | — | world-specific presentation components (e.g. crater depth cue) |
| Camera, levels, readability rules, UI skeleton, performance budgets | **shared** | **shared** |

## 6. Camera and scale philosophy

One continuous orbit camera, three presentation **levels derived from distance**, not separate modes (rationale in `TECHNICAL_ART_ARCHITECTURE.md` §4).

| Level | Distance (prototype) | The player reads | Presentation rules |
|---|---|---|---|
| **A — Strategic** | > 110 | geography, borders, settlements, armies, resources | settlement names and army tokens scale up with distance; borders and territory emphasis on; small props (bushes, rocks, people, smoke, stalls) hidden; individual houses remain as coloured roofs; steep pitch (~58°) |
| **B — Regional** | 38–110 | town layout, roads, farms, harbours, formations | all instanced props visible; formations as blocks; shallower pitch; labels shrink |
| **C — Local** | < 38 | buildings, people, landmarks | full detail, figures, awnings, windows, chimneys; pitch ~30°; no first-person, no city-builder placement |

Thresholds are tuning values in the profile/camera config, not hard architecture. Scale is **stylised**: buildings are larger than life relative to terrain so that settlements stay legible at Level A; this is deliberate.

## 7. Unit and building readability

- Building classes (house, church/temple, castle/fortress, wall, mill, workshop, harbour, farm) each get a distinct silhouette *and* a distinct dominant colour accent; a landmark must be identifiable from a 16×16 px crop of the Level-A view.
- Landmarks are taller/larger than their surroundings by at least 2× the typical roofline.
- Ownership is signalled by border line, territory emphasis, banner/flag colours and the settlement label — **not** by tinting whole buildings.
- Armies: Level A = a single oversized token (shield on a pole) + label; Level B = a block formation; Level C = individual figures. All three come from the same snapshot record.
- UI accent colours are never reused for terrain; the player-owner colour set is colour-blind checked (ΔE and luminance separation) before it ships.

## 8. Colour and lighting principles

- Author in sRGB, tonemap with ACES-class curve, keep exposure fixed per profile (no auto-exposure in a strategy game; readability must be stable).
- Ground luminance range stays narrow; accents (roofs, banners, borders, UI selection) take the highest saturation. Shadows are cool and never black (ambient ≥ 0.8).
- Fog/haze is for depth cue only: it must not wash out Level A (prototype lesson: initial fog + DoF at strategic distance destroyed readability and was re-tuned; DoF now follows camera distance).
- Vertex/instance colour is the primary variation tool; palettes live in the profile, never hard-coded in shaders or meshes.

## 9. Anti-goals

Photorealism · generic low-poly mobile look (flat primitives, flat colour, no construction detail) · plastic materials · chibi/cartoon proportions · Roblox-like figures · muddy/dark scenes · detail that vanishes or turns to noise at Level A · per-world renderers · art that encodes state the simulation does not own.

## 10. Honest status of the look (prototype, 2026-12-12)

What the prototype **proves**: the lighting/atmosphere/terrain-shading recipe, level A/B/C legibility, border and token strategy, instancing of ~2,000 props plus 64 houses and 64 figures at 300+ FPS on a discrete laptop GPU, profile swapping.

What it **does not** prove: asset fidelity. All geometry is procedural primitives; at Level C (`docs/art/historical_view_C.jpg`) it falls into exactly the "generic low-poly" anti-goal — clean but toy-like, no material richness, no authored detail. Reaching Civilization VI quality at Level B/C requires authored meshes and hand-painted/triplanar materials (`ASSET_PIPELINE.md`), not more procedural code. Level A is already close to the target in readability.

## 11. References (inspiration, not copying)

Civilization VI (strategic readability, stylised landmarks, border/territory language) · Humankind (painterly terrain, regional variety) · Civilization V (restrained realism, UI/map separation) · Anno 1800 (settlement density, industrial/harbour life, camera) · for The Rise of Nexara: stylised fantasy environments and animated adventure films for shape language and colour scripting, with Civ VI/Humankind readability retained.

## 12. Audio and atmosphere (relationship only; no audio system is planned for M1)

Music is part of world identity, selected by the same profile id as the visuals.

- **The Eons of Nations:** orchestral arrangements, historical instruments, choirs; themes per culture/nation; dynamics follow civilisation arcs (growth, crisis, war, decline) driven by *simulation-derived* mood tags (e.g. prosperity, war, famine), not scripted per frame.
- **The Rise of Nexara:** same epic scale; fantasy motifs, steam-era mechanical textures, unusual instruments, per-species/culture themes; ambient beds for the crater, machinery, magic.
- Linkage: `VisualProfile.AudioProfileId` (future, string) points at an audio bank; the music director consumes the same snapshot mood tags as the UI. Zoom level may drive ambient mix (A: wind/ocean bed + score; C: street, forge, bells). Implementation is post-M1 and needs no change to the profile architecture.
