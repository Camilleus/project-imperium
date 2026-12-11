# ADR-0011: Client reads immutable snapshots; map rendered via data-texture shader

- Status: Accepted (map approach validated by Spike B / CP-2)
- Date: 2026-12-11

## Context
The sim thread runs independently of frame rate; the map has up to ~10⁵ hexes and many overlays; the client must stay responsive and never compute game logic.

## Decision
- Host publishes **immutable, double-buffered snapshots** (packed arrays for map layers, view-models for selected entities, top-bar stats, event feed) after ticks (or every N ticks at high speed). Client swaps references on the main thread; no locks on sim state.
- Client sends **Commands** through a thread-safe queue with request IDs; results return in the event feed.
- Map: one quad (or few chunk quads) with a fragment shader reading data textures (hex/province ID, terrain, overlay values, border distance field). Overlay switch = texture upload; selection = uniform. Draw calls constant; works across Vulkan/Metal(MoltenVK)/OpenGL fallbacks; no compute shaders.
- Optional 3D terrain mesh is a later quality tier using the same data textures.
- City detail view: instanced meshes/sprites per chunk driven by aggregate flows; no per-citizen simulation.
- UI is built on Godot Controls with a small in-house widget set (VirtualTable, charts, rich tooltips, accordions) and diff-based view-model binding.

## Consequences
+ Renderer isolated from sim; constant draw cost; portability.
− Custom shader/texture pipeline and widget toolkit to build; texture precision limits (documented).
