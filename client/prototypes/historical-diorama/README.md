# Historical Diorama — visual prototype

Throwaway-quality, standalone Godot 4.7.2 (.NET) project. It is **not** part of `Imperium.sln`, does not reference `Imperium.Sim`/`Api`/`Host`, and is not part of M1. It exists to produce evidence for `docs/ART_DIRECTION.md` and `docs/TECHNICAL_ART_ARCHITECTURE.md`.

Everything is procedural primitives plus two shaders. Terrain, settlement, castle, harbour, vegetation, units and positions are stand-ins for data a snapshot would provide.

```bash
./run.sh                                         # interactive: wheel zoom, RMB/MMB pan, Shift+drag rotate, WASD, Q/E
./run.sh --shot=/tmp/a.png --view=A              # screenshot; views A (strategic) B (regional) C (local) D (castle) E (harbour)
./run.sh --shot=/tmp/b.png --view=B --profile=beyond   # same scene, probe profile (palette/light/atmosphere only)
./run.sh --bench                                 # frame time at three zoom levels, vsync off
```

Needs Godot 4.7.2 mono (`GODOT=` env var) and the pinned .NET SDK on PATH. Screenshots and measurements in the docs were produced on an RTX 5060 Laptop GPU, Linux, Vulkan, Forward+.

| File | Demonstrates |
|---|---|
| `VisualProfile.cs`, `profiles/*.tres` | data-only world profile: palette, sun, sky, fog, post, architecture colours |
| `shaders/terrain.gdshader` | one terrain material: slope/altitude blending, field patchwork from vertex masks, cloud shadows, territory emphasis |
| `shaders/water.gdshader` | sea/river: depth gradient from vertex colour, shore foam, flow |
| `CameraRig.cs` | one continuous camera; level A/B/C derived from distance; pitch follows zoom |
| `Diorama.cs`, `Settlement.cs` | scene assembly, MultiMesh vegetation/houses/units, visibility ranges, strategic markers, HUD, shot/bench modes |
