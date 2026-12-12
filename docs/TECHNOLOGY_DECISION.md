# Technology Decision

Status: **Recommended** (see ADR-0001). Last reviewed: 2026-12-11.

> Version-specific facts about engines (licensing terms, export-platform support, feature maturity) change quickly. Every item marked **[verify]** must be re-checked in the M0 toolchain spike before the decision is considered final.

## 1. What the decision is really about

The Eons of Nations is **not** a rendering-bound game. Its hard problems are:

1. A large, deterministic, data-heavy simulation (economy, demography, politics) running for thousands of simulated years.
2. A very dense, information-rich UI (tables, trees, charts, tooltips, overlays) with Polish/English localization.
3. A map renderer for ~10^4–10^5 hexes with many overlay modes.
4. Moddable, data-driven content.
5. A small team with a very long development horizon.

Graphics fidelity ranks last. The engine therefore needs to be judged by: language and tooling for large simulation code, UI toolkit quality for data-dense screens, desktop cross-platform story, licensing stability, and how cheaply it can be *replaced* if the choice proves wrong.

## 2. Candidates

| # | Candidate | Language | Why considered |
|---|-----------|----------|----------------|
| A | **Godot 4.x (.NET)** | C# (+GDScript) | User preference; MIT licensed; lightweight; strong 2D/UI |
| B | **Unity 6** | C# | Mature C# ecosystem; Burst/Jobs/ECS; precedent: many city-builders and strategy games |
| C | **Unreal Engine 5** | C++ / Blueprints | Best-in-class 3D; requested for explicit comparison |
| D | **Custom stack on .NET** (Silk.NET / Veldrid / MonoGame / Stride + ImGui/own UI) | C# | Maximum control of simulation; no engine lock-in |
| E | **Bevy (Rust)** | Rust | ECS-first, fast, MIT/Apache; no editor, UI immature |
| F | Paradox-style in-house C++ engine | C++ | Proven for this genre; unaffordable for a small team |

E and F are included for completeness and rejected quickly (see §4). The serious comparison is A vs B vs C, with D as the "escape hatch".

## 3. Evaluation

Scores: 1 (poor) – 5 (excellent), for *this project*, not in the abstract. Weights reflect project priorities.

| Criterion (weight) | Godot 4 .NET | Unity 6 | Unreal 5 | Custom .NET |
|---|---|---|---|---|
| Cross-platform desktop: Linux/Win/macOS (3) | 4 | 4 | 3 | 4 |
| Large-sim performance (C# or C++) (3) | 3 | 4 | 5 | 4 |
| 2D / 2.5D hex map rendering (2) | 4 | 4 | 3 | 3 |
| Data-dense UI toolkit (3) | 3 | 3 | 2 | 2 |
| Data-driven content / large data tables (2) | 4 | 4 | 3 | 5 |
| Multithreading / job system (2) | 3 | 5 | 4 | 4 |
| Memory control (2) | 3 | 4 | 5 | 4 |
| Modding potential (2) | 4 | 3 | 2 | 5 |
| Editor tooling & extensibility (2) | 4 | 5 | 4 | 1 |
| Development speed, small team (3) | 5 | 4 | 2 | 1 |
| Licensing / long-term risk (3) | 5 | 3 | 3 | 5 |
| Build & distribution simplicity (2) | 4 | 4 | 2 | 3 |
| Replaceability (sim must survive engine change) (3) | 4 | 4 | 2 | 5 |
| **Weighted total (max 160)** | **124** | **124** | **97** | **113** |

Godot and Unity **tie** on this matrix (124 each); the scores are a structured opinion, not a measurement. The tie is broken by factors the weights only partly capture: licensing and vendor risk over a 10-year horizon, open source, editor weight and iteration speed (see below), and the user's stated preference. The architecture (ADR-0002) makes the tie matter less, because the simulation is engine-independent.

### 3.1 Godot 4 + .NET

Strengths
- MIT license, no royalties, no runtime fees, source available. The engine can be forked or patched if a blocker appears. Strongest long-term-risk profile of the three.
- Small editor and fast iteration; scenes and UI themes are text-based and diff-friendly.
- Control-node UI system with themes, containers, RichText, `Tree`, `ItemList`, `GraphEdit`; good enough for dense layouts when virtualized by us.
- C# gives strong typing, `Span<T>`, structs, `System.Threading.Tasks`, unsafe code and the whole .NET ecosystem, which fits a simulation core that should not know about the engine at all.
- `GDExtension` allows C++/Rust hot spots later *if profiling demands it*.

Weaknesses and risks
- **C# is a second-class citizen relative to GDScript** in some areas. API-binding overhead between managed code and the engine is real; therefore the simulation must never call the engine per entity (it will not — see ADR-0002).
- **No built-in job system / ECS** — we write our own partitioned-parallelism layer (ADR-0013). That is a modest amount of code because our workload partitions naturally (per market / per state / per chunk).
- **No built-in charting, virtualized tables or data grids.** We must build `VirtualTable`, `LineChart`, `Sankey/flow` controls ourselves. Budget this explicitly in the roadmap (UI toolkit milestone).
- **C# web export is not supported in Godot 4 [verify]**. Irrelevant for a desktop game; documented as a limitation.
- Console ports are not first-party; irrelevant for scope.
- macOS: code-signing and notarization require Apple tooling and a paid developer account; cannot be fully done on a Linux CI without extra tools [verify]. A macOS CI runner (or a Mac build machine) is required for release builds.
- Editor and C# debugging experience is good in Rider/VS/VS Code, but hot-reload of C# has limits; the headless sim runner mitigates this because most work happens outside the engine.
- Godot's .NET build requires a .NET SDK matching the engine version [verify at M0: currently .NET 8 minimum].
- 3D city view at "Cities: Skylines" scale (many thousand dynamic meshes) will need MultiMesh/GPU instancing and custom culling. Possible, not free. The city view is a late-stage feature; the risk is accepted and tracked.

### 3.2 Unity 6

Strengths: mature C# toolchain, Burst + Jobs + Collections (best-in-class for data-oriented simulation), excellent profiler, huge ecosystem, strong precedent for city-builders.

Weaknesses for *this* project
- Licensing trust: the 2023 runtime-fee announcement was reversed in 2024, but pricing/terms remain controlled by one vendor and can change [verify current terms]. For a 10-year project this is a strategic risk that Godot does not carry.
- Closed source; blockers can only be worked around.
- Burst/Jobs impose a restricted C# subset; using them "for the whole sim" couples the simulation to Unity, which contradicts ADR-0002. Using them only for hot loops is possible, but then the advantage over plain .NET + our own partitioning shrinks.
- Large editor, slower iteration, YAML-serialized assets that merge poorly.
- UI Toolkit is improving but is also not data-grid-complete.

Verdict: a strong *fallback*. Because the simulation is an engine-independent .NET library, migrating the presentation layer to Unity would cost the client project only (see §5).

### 3.3 Unreal Engine 5

Strengths: exceptional 3D, large-world tooling, C++ performance and memory control, royalty model is predictable for small revenue.

Weaknesses for *this* project
- Slate/UMG are poor fits for dense, text-heavy, localization-heavy UI; every data table is a custom Slate widget in C++.
- Heavy editor and build times; C++ iteration is slow for a design-heavy simulation where rules change daily.
- A 2D/2.5D hex map is not what UE optimizes for; the price of the engine (disk, memory, build size, minimum hardware) is paid for features we will not use.
- Linux/macOS editor and packaging are second-tier compared with Windows [verify].
- A small team writing economic simulation in C++ pays a large productivity tax compared with C#.

Verdict: rejected. "Impressive graphics" is not a project requirement.

### 3.4 Custom .NET stack (D)

Best simulation control and replaceability, but UI, input, audio, localization, text rendering, editor/tooling and packaging would all have to be built or assembled. For a small team this converts a 5-year game into a 9-year game. Rejected as primary; kept as the *theoretical* fallback because the simulation library already is that stack.

### 3.5 Bevy / in-house C++ (E, F)

Bevy: no editor, immature UI, API churn between releases, small modding story; productive for Rust experts only. In-house C++ engine: the proven route for Paradox-scale studios and out of reach here. Both rejected.

## 4. Recommendation

**Godot 4.x (.NET edition) with C# for client and simulation, with the simulation hosted in an engine-independent .NET class library.**

Stack summary:

| Concern | Choice |
|---|---|
| Engine | Godot 4.x .NET (pin an exact version per milestone; upgrade deliberately) |
| Language | C# (latest LTS supported by the engine; `net8.0` target at M0 [verify]) |
| Simulation | `Imperium.*` plain .NET libraries, **no `GodotSharp` reference** |
| Native code | None initially; GDExtension (C++/Rust) only for hotspots proven by profiling |
| GDScript | Only for tiny editor tools / throwaway scene glue where it is clearly shorter. Never for domain logic |
| Content | JSON definitions (schema-validated) |
| Saves | Versioned binary container (ADR-0009) |
| Localization | gettext `.po` via Godot `TranslationServer`; simulation emits keys + args only |
| Tests | xUnit (or NUnit) + FsCheck-style property tests for invariants; headless runner |
| CI | GitHub Actions (or equivalent): build + test on Linux, Windows, macOS runners |
| Profiling | `dotnet-trace`/`dotnet-counters`, custom tick profiler, Godot profiler for rendering |

## 5. Mitigation of the engine decision (making the choice cheap to reverse)

Most of the decision's risk is neutralized by the architecture:

- The simulation, content loading, persistence and headless tools are separate assemblies without engine references. A Unity or custom client can consume them unchanged.
- The client communicates with the simulation only through (a) a command queue in, (b) read-only snapshots/view-models and an event feed out (ADR-0011). That interface is the only thing a new client must re-implement.
- Estimated engine-swap cost: client UI + renderer rewrite only. Estimated at 25–35% of total project effort in the late stage; **significantly lower if swapped early**, which is why the M0 spike and the MVP act as decision checkpoints (§7).

## 6. Platform notes and documented limitations

- **Linux / Windows / macOS** are first-class build targets. "Cross-platform" does **not** mean identical graphics API or performance:
  - Windows: Vulkan or Direct3D 12 [verify per Godot version].
  - Linux: Vulkan (Mesa/proprietary); X11 and Wayland behavior varies; the Compatibility (OpenGL) renderer is a fallback for old GPUs.
  - macOS: Vulkan is provided through MoltenVK (translation to Metal) [verify]; Apple Silicon (arm64) and Intel (x86_64) builds are separate or universal exports.
- The **map renderer targets the lowest common denominator** (Forward Mobile / Compatibility-capable shader set, no compute shaders, no exotic extensions) so one shader path works everywhere. Fancy effects are optional quality tiers.
- **Floating-point determinism** is *not* guaranteed across CPU architectures (x86_64 vs arm64) for transcendental functions or compiler-contracted operations. The simulation therefore uses fixed-point arithmetic for all state that affects outcomes (ADR-0004). Floats are allowed only in presentation.
- **macOS release**: needs signing + notarization; requires a Mac (CI runner or local) and an Apple developer account.
- **Windows release**: code signing certificate recommended to avoid SmartScreen friction.
- **Linux release**: distribute as tar.gz plus optional Flatpak; Steam Runtime preferred if on Steam.
- **Steam**: via GodotSteam GDExtension or Steamworks.NET [verify C# compatibility at distribution time].
- **Memory**: .NET GC is generational and non-deterministic; the simulation avoids allocation in the tick loop (struct arrays, pooled buffers), so GC pauses stay out of frame time (ADR-0005, SIMULATION_DESIGN §9).
- **Threading**: the sim runs on its own thread and worker pool. Godot's scene tree is only touched from the main thread.

## 7. Decision checkpoints

| Checkpoint | When | Question | Fallback if "no" |
|---|---|---|---|
| CP-0 Toolchain spike | M0 (week 1–3) | Do Godot .NET export, CI and headless sim run on all 3 OSes? | Re-evaluate Unity client; sim unaffected |
| CP-1 UI spike | M0/M1 | Can we build a virtualized table + line chart + tooltip system at acceptable cost and speed (10k rows, 60 fps)? | Rethink UI technology (e.g., web-based UI is **not** an option; consider Unity UI Toolkit) |
| CP-2 Map spike | M2 | Does the data-texture shader hex map hold 60 fps for 100k hexes with 6 overlays on integrated GPUs on all OSes? | Chunked mesh fallback; reduce hex count |
| CP-3 MVP review | End of MVP | Did the engine/tooling slow us down materially? | Re-plan before scaling content |

## 8. Cost of being wrong

If Godot fails at CP-1/CP-2 early, the lost effort is a couple of weeks of client code. If it fails after MVP, the loss is a client rewrite but the entire simulation, content, tests, and tools survive. That asymmetry is the main reason the recommendation is safe.
