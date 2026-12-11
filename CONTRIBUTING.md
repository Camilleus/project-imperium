# Contributing to Project Imperium

Thanks for your interest. The project is in an early phase where the architecture matters more than features, so please read the design documents in [docs/](docs/) before proposing changes.

## Ground rules

- Be respectful: see the [Code of Conduct](CODE_OF_CONDUCT.md).
- Open an issue before starting non-trivial work so scope and design can be agreed.
- No placeholder or fake implementations. A system is merged only when it really simulates something and has tests.
- Changes that alter a layer rule, numeric type, save format, public API contract or dependency need an ADR in `docs/ARCHITECTURE_DECISIONS/`.
- The simulation (`src/Imperium.Sim` and below) must not reference Godot and must follow the determinism rules in ADR-0004 (no `float`/`double` in simulation logic, no `System.Random`, no wall-clock time, ordered iteration).
- Code: strict C#: nullable enabled, no `object`/`dynamic` in domain code, explicit types where not obvious, comments explain why only.
- Do not add third-party assets or datasets without recording their license and origin in the PR.

## Reporting bugs

Use the bug report issue template. Include version or commit, OS, steps to reproduce, and for simulation bugs the seed and the command log or save file if possible.

## Proposing changes

1. Fork or create a branch from `main`.
2. Branch names: `feat/<short-topic>`, `fix/<short-topic>`, `docs/<short-topic>`, `chore/<short-topic>`, `refactor/<short-topic>`.
3. Keep pull requests focused and small. Update docs and ADRs when behavior or architecture changes.
4. Make sure `dotnet build` and `dotnet test` pass (CI runs on Linux, Windows and macOS).
5. Open a pull request using the template.

## Commit messages

Conventional commits, in English:

- `feat:` new functionality
- `fix:` bug fix
- `refactor:` no behavior change
- `docs:` documentation
- `chore:` maintenance (deps, config, CI)
- `test:` tests only

## Branching and versioning

- `main` is the stable branch: it always builds and passes tests. Work happens on short-lived branches merged through pull requests (squash or rebase merge).
- Versioning follows SemVer in the pre-1.0 form `0.MINOR.PATCH`. Each completed milestone is tagged: M0 = `v0.1.0`, M1 = `v0.2.0`, and so on. Patch releases are for fixes between milestones.
- Save format and content schema have their own version numbers (see ADR-0008, ADR-0009).

## Licensing of contributions

By contributing you agree that your code is licensed under Apache 2.0, and documentation under CC BY 4.0, as described in [LICENSES.md](LICENSES.md).
