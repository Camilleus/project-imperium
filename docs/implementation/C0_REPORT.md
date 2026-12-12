# C0 — Controller identity, viewer snapshots, content-aware identity hash

Branch `feat/c0-controller-identity`, based on `main` @ `19682c2` (PR #4 and #5 merged).

## What changed (implemented)

- **Controller identity.** `PlayerId` → `ControllerId`. Controllers have a kind (`Human`, `Ai`) and live in simulation state. Control is a grant `(controller, country, Permission)`; M1 has one permission, `Sovereign`. A controller may hold grants on many countries; a country may change controller by `RevokeControl` + `GrantControl`; treasury, tax base and province ownership are untouched. `Create` registers the human players and one AI controller (next free ids) per remaining country; this initial state is derived from the options, not logged.
- **One validated path.** `SetTaxRate` (a `ControllerCommand`) is validated for target → controller registered (`UnknownController`) → grant (`NotAuthorized`) → rules (`OutOfRange`), at submit and again at application. `Reject.NotController` is replaced by `NotAuthorized`/`UnknownController`; `Conflict` is new. Controller 0 is no longer a magic value: it is simply unregistered.
- **System authority by type.** `SystemCommand` (`RegisterController`, `GrantControl`, `RevokeControl`) has no issuer and cannot be passed to `ISimHost.Submit(ControllerCommand)`. Only the concrete host offers `SubmitSystem`. System commands are validated when applied and logged like any other command; `SimHost.Replay(LoggedCommand)` re-submits either kind.
- **Viewer snapshots.** `ISimHost.Snapshot` is replaced by `ISimHost.SnapshotFor(ControllerId)`. `CountryView.Controller` is replaced by a viewer-relative `ControlRelation` (`Self`, `Human`, `Ai`, `Uncontrolled`); a player view contains no other controller ids or grants. The full `ServerSnapshot` (controllers, grants, `Viewer = null`) exists only on the concrete `SimHost.Server`. M1 content is otherwise identical for all viewers; there is no fog of war.
- **Identity in the hash.** New `Ruleset(Key, Version, WorldKey, ScenarioKey, RuleParameters)` and `ContentManifest.Hash` (ruleset identity, rule parameters, goods table by id/key/raw flag; **not** display names). The manifest hash, controllers and grants are mixed into `StateHash`; identity is exposed in `WorldSnapshot.Identity`. `NewWorldOptions.RulesetKey` selects a ruleset (only `historical.mvp` exists; unknown keys are refused). Tax limits come from the ruleset instead of constants.
- **Headless/CI.** `--handover tick:country:controller` exercises control changes; the cross-OS headless step in CI now includes two handovers and a post-handover command.

## Intentional hash change

Seed 42, 30 ticks, `--set-tax 0:1:2500`: `b04bd7f3d547c07d` (M1.B) → `8e81a629ed0d4655`. Cause: identity manifest, controllers and grants are now hashed. No golden hash existed (ADR-0014 §6).

## Tests

1160 → 1205 (Core 278, Sim 503, Architecture 356, Host 45, Client logic 23). Existing assertions were kept; only renamed types and the two changed reject codes (`NotController` → `NotAuthorized` / `UnknownController` for unregistered issuers) were migrated.

## Not done / limits

- No AI behaviour and no host-side AI phase; the pipeline is ready for one.
- The Ruleset carries only tax parameters; goods and generator parameters are still C# tables (ADR-0017 direction, no further seam yet). Content resolution by key is deferred.
- Viewer filtering is a seam only. Authentication/session binding of `Issuer` remains a host concern for multiplayer.
- Godot client changes (type renames, `SnapshotFor`, relation label) are verified only by CI `client-smoke`, not locally.
