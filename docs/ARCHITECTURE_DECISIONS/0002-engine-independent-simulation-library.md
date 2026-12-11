# ADR-0002: Simulation as an engine-independent library with strict layering

- Status: Accepted
- Date: 2026-12-11

## Context
Simulation must be testable headless, deterministic, reusable by tools, and survive an engine change. Presentation must never perform economic/political computation.

## Decision
- Simulation, content loading, persistence, host and headless runner are plain .NET libraries with **no reference to Godot**.
- The client depends only on `Imperium.Api` (commands in; snapshots/events out) and launches `Imperium.Host`.
- ~7 shipped assemblies (Core, Sim, Content, Persistence, Api, Host, Client) plus Headless; **modules are namespaces**, not assemblies.
- Modules sit in layers L0–L7; a module depends only on lower layers. Upper→lower influence goes through compiled **Policy views**; lower→upper through **Stats views** (see TECHNICAL_ARCHITECTURE §3).
- Rules enforced by `Imperium.Architecture.Tests`.

## Consequences
+ Headless balance sweeps, CI determinism checks, fast tests; engine replaceable.
+ Prevents cyclic coupling by construction.
− Requires an Api/snapshot layer (more code than direct node access) and discipline on layer rules.
− Some features need explicit "publish to view" plumbing.

## Alternatives
Per-module assemblies (rejected: overhead, premature); sim as Godot nodes/autoloads (rejected: untestable, engine-bound).
