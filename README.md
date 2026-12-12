# The Eons of Nations

An open-source grand strategy and civilization simulation game built with Godot 4 .NET and C#.

Project Imperium is the internal development codename. The official product name is The Eons of Nations; see [the product identity](docs/product/PRODUCT_IDENTITY.md) and [the expansion catalogue](docs/product/EXPANSIONS.md).

> *Build a living world, not just a strategy game.*

**Status: pre-alpha, design complete, implementation starting (milestone M0).** There is nothing to play yet.

## Vision

Guide a society from prehistoric communities to advanced civilizations in a world that evolves without you. States, cities, economies, social groups, religions, dynasties and technologies emerge from interacting simulations. History is not scripted: Rome need not rise, the Renaissance need not happen, industrialization may start anywhere or never.

Key ideas:

- **Emergent politics.** Government is a combination of head of state, legitimacy, centralization, federalism, representation, administration and law, not a fixed ladder. Dynamic interest groups hold real power; revolutions grow out of tensions.
- **Plural economy.** Private, family, communal, cooperative, guild and state ownership coexist. Production chains, markets, trade, labor, consumption and public finance share one ledger.
- **Living cities.** Cities grow organically; the player plans and invests, or delegates to governors.
- **Layered detail.** Major states and cities are simulated in detail, distant ones in aggregate. Population is simulated as cohorts, never as individual agents.
- **Deterministic and data-driven.** Same seed and commands give the same world on every OS. Content lives in data files and is designed to be moddable.

Inspirations: Europa Universalis, Civilization, Humankind, Cities: Skylines, The Settlers, Crusader Kings. The Eons of Nations aims at its own identity.

## Technology

- Engine: Godot 4.x (.NET edition); language: C#.
- The simulation is an engine-independent .NET library; the Godot client only reads snapshots and sends commands.
- Targets: Linux, Windows, macOS desktop.
- Details: [docs/TECHNOLOGY_DECISION.md](docs/TECHNOLOGY_DECISION.md), [docs/TECHNICAL_ARCHITECTURE.md](docs/TECHNICAL_ARCHITECTURE.md), [ADRs](docs/ARCHITECTURE_DECISIONS/).

## Documentation

Start at [docs/README.md](docs/README.md): game design, simulation design, world, economy and political models, roadmap and architecture decision records.

## Development status

| Milestone | Scope | State |
|---|---|---|
| M0 | Toolchain, CI, core library, determinism harness, UI and map spikes | in progress |
| M1 | World, scheduler, population | planned |
| M2 | Economy core | planned |
| M3 | Public sector, politics-lite, scale proof | planned |
| M4 | Client MVP | planned |

See [docs/ROADMAP.md](docs/ROADMAP.md) for scope, acceptance criteria and risks.

## Planned usage

Not available yet. The intended workflow once M0 is finished:

```bash
# prerequisites: pinned .NET SDK (see global.json) and Godot 4 .NET (version pinned in docs)
dotnet build
dotnet test
# headless simulation run (from M1)
dotnet run --project src/Imperium.Headless -- run --seed 42 --years 100
# the Godot client (from M4): open src/Imperium.Client in the Godot editor
```

## Contributing

Please read [CONTRIBUTING.md](CONTRIBUTING.md) and the [Code of Conduct](CODE_OF_CONDUCT.md). Security issues: [SECURITY.md](SECURITY.md).

## License

Code: Apache 2.0. Documentation: CC BY 4.0. Assets and data packs: separate licenses. See [LICENSES.md](LICENSES.md).
