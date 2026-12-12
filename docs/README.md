# Project Imperium — Design Package (Phase 1)

*Build a living world, not just a strategy game.*

| Document | Purpose |
|---|---|
| [GAME_DESIGN_DOCUMENT](GAME_DESIGN_DOCUMENT.md) | Vision, pillars, systems, UX, requirement challenges |
| [TECHNOLOGY_DECISION](TECHNOLOGY_DECISION.md) | Engine comparison and recommendation |
| [TECHNICAL_ARCHITECTURE](TECHNICAL_ARCHITECTURE.md) | Assemblies, layers, communication, persistence, tooling, testing |
| [SIMULATION_DESIGN](SIMULATION_DESIGN.md) | Ticks, tiers, events, LOD, determinism, threading, memory, performance |
| [WORLD_MODEL](WORLD_MODEL.md) | Hex map, provinces, regions, states, settlements, cities, cohorts |
| [ECONOMY_MODEL](ECONOMY_MODEL.md) | Ledger, production, markets, enterprises, trade, labor, consumption, public finance |
| [POLITICAL_MODEL](POLITICAL_MODEL.md) | Groups, government, law, administration, dynasties, crises |
| [ROADMAP](ROADMAP.md) | Milestones, MVP and acceptance criteria, risks, team |
| [ART_DIRECTION](ART_DIRECTION.md) | Visual identity of both worlds, camera/scale philosophy, readability, anti-goals |
| [TECHNICAL_ART_ARCHITECTURE](TECHNICAL_ART_ARCHITECTURE.md) | Presentation architecture, visual profiles, camera, materials, LOD, budgets |
| [ASSET_PIPELINE](ASSET_PIPELINE.md) | Asset routes, naming, import settings, budgets, Blender/AI workflow, validation |
| [VISUAL_ROADMAP](VISUAL_ROADMAP.md) | Visual work attached to the M1 plan and to post-M1 |
| [ARCHITECTURE_DECISIONS/](ARCHITECTURE_DECISIONS/) | ADR-0001 … ADR-0015, ADR-0019 (ADR-0016 … ADR-0018: see PR "docs: multi-world audit…") |

## Phase-1 summary (final deliverable index)

1. **Engine/stack**: Godot 4 .NET + C#; simulation as engine-independent .NET libraries — TECHNOLOGY_DECISION §4.
2. **Why**: MIT license, fast iteration, C# for sim code, cheap to reverse because of ADR-0002 — §3, §5.
3. **Architecture**: layered modules L0–L7, Policy/Stats views, commands, events — TECHNICAL_ARCHITECTURE §2–§6.
4. **Core data model**: typed dense IDs, SoA tables, cohorts, ledger — TECHNICAL_ARCHITECTURE §4, WORLD_MODEL §11.
5. **Simulation strategy**: 1-day tick, tiers T0–T5, staggered buckets, LOD A/B/C — SIMULATION_DESIGN §2–§5.
6. **Cross-platform**: CI matrix, fixed-point determinism, documented platform limits — TECHNOLOGY_DECISION §6, TECHNICAL_ARCHITECTURE §13.
7. **MVP**: ROADMAP §4. 8. **Roadmap**: ROADMAP §2–§3. 9. **Risks**: ROADMAP §6. 10. **Complexity/team**: ROADMAP §8.

Status: M0/M0.1 merged; M1 (first playable world) in implementation — see `implementation/M1_IMPLEMENTATION_PLAN.md`.

Documentation in this directory is licensed under [CC BY 4.0](LICENSE).
