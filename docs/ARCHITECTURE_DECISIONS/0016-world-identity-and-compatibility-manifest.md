# ADR-0016: World identity and compatibility manifest

- Status: Accepted (amended)
- Date: 2026-12-12
- Evidence: `architecture/multi-world/MULTI_WORLD_ARCHITECTURE_AUDIT.md` F-22, F-23, F-24

## Context
Several worlds (rulesets, expansions, later mods) will run on one platform. Today nothing identifies *which* rules and content a simulation runs: `NewWorldOptions` is `(Seed, CountryCount, Players)`; `WorldSnapshot`, the command log and the save design carry no ruleset/content/sim version; `Simulation.HashWorld` ignores the goods table and any parameters. Two hosts with different content and the same seed produce the same hash, so ADR-0015's "seed + command log ⇒ same hash" check cannot detect content divergence, and ADR-0009's save header lacks ruleset, module and pack-hash fields. M1 has no frozen golden hashes (ADR-0014 §6) and no saves, so this is the cheapest moment to add identity; after M1.G it needs a format migration.

## Decision
1. Introduce `WorldIdentity` (Api record): ruleset key + version, ordered pack refs (`key`, `version`, `contentHash`), enabled system keys, sim version, hash version, RNG version, options hash, and a `ManifestHash` over all of them in canonical order.
2. The `ManifestHash` is mixed into the state-hash seed, written to the command-log header and the save header, included in every `WorldSnapshot`, and presented in the join handshake.
3. Compatibility is **two-tier**: host/replay/save require an exact `ManifestHash` and sim version; a client requires only a supported snapshot contract version and the ability to resolve (or fall back for) every content key it is shown. Presentation packs are not part of the manifest hash.
4. Mismatch policy for load/replay/join: **refuse with a precise diff**. No best-effort loading. Migrations are out of scope until an expansion changes existing data (see roadmap Phase 2).
5. Hash version stays 1 in the sense of ADR-0014 (the hasher algorithm is unchanged); the seed input gains the manifest. Because no golden M1 hashes exist, no artefact is invalidated.

## Consequences
+ Content/rule divergence becomes a detectable hash and header mismatch from tick 0.
+ One routine (`CheckCompatible`) serves join, replay and load.
+ Expansion and mod compatibility reduce to comparing manifests.
− Every content or parameter edit changes the manifest hash, so test fixtures that pin hashes must be regenerated when content changes (accepted; pins only appear after M1.H).
− Requires hashing content tables canonically (key-ordered), a small piece of code.

## Alternatives
Version number only (rejected: edits without a version bump go undetected). Hash only the seed and let clients trust the host (rejected: replays and saves cannot validate content). Per-pack negotiation features such as partial loads (rejected: speculative; needs an actual expansion).

## Status amendment (2026-12-12)
Accepted by the product owner on 2026-12-12 with the scope reduction in `implementation/WORLD_IDENTITY_AND_SAVE_COMPATIBILITY.md`: only the identity and manifest fields needed before the first save and for the state hash. Presentation data (colours, textures, visual profiles) is excluded from the manifest and from the state hash; content identity stays separate from visual identity.
