# ADR-0001: Use Godot 4 (.NET) as the game engine

- Status: Accepted (subject to checkpoints CP-0..CP-3 in TECHNOLOGY_DECISION §7)
- Date: 2026-12-11

## Context
The game is simulation- and UI-heavy, desktop-only (Linux/Windows/macOS), developed by a small team over many years. Candidates: Godot 4 .NET, Unity 6, Unreal 5, custom .NET stack, Bevy.

## Decision
Use **Godot 4.x .NET** for the client (rendering, UI, input, audio, packaging). Use C# for client and simulation. GDScript only for tiny editor tooling where clearly shorter. C++ GDExtension only for profiler-proven hotspots.

## Consequences
+ MIT license, no vendor fees; lightweight, fast iteration; strong 2D/UI; native Linux editor.
+ C# suits large simulation code and unit testing.
− No built-in ECS/job system, charts or data grids → we build a small parallel layer (ADR-0013) and UI widgets.
− macOS signing/notarization needs Mac tooling; C# web export unsupported (irrelevant).
− Engine risk is contained by ADR-0002: replacing the client costs only presentation work.

## Alternatives rejected
Unity (vendor/licensing risk, closed source, coupling temptation of Burst/DOTS), Unreal (UI poor for data-dense screens, C++ productivity, weight), custom stack (schedule risk), Bevy/in-house C++ (team fit).
