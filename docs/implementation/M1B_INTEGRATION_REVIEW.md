# M1.B Integration Review

Date: 2026-12-12. Reviewer worktree: `project-imperium-review`, branch `docs/m1b-integration-review` (created from `feat/m1b-world-and-client` @ `15348b7`). Nothing was reset, rebased, merged, pushed or deleted. No other worktree was modified.

Companions: [WORLD_IDENTITY_AND_SAVE_COMPATIBILITY](WORLD_IDENTITY_AND_SAVE_COMPATIBILITY.md), [MULTI_WORLD_READINESS_SUMMARY](MULTI_WORLD_READINESS_SUMMARY.md), [M1_C_IMPLEMENTATION_PLAN](M1_C_IMPLEMENTATION_PLAN.md).

## 1. Git integrity audit

### 1.1 Verified ancestry

```
main / origin/main ........ 5890ff2 (merge of PR #3)   [local main is stale at 303a6f5, "behind 26"]
   │
   └─ 6b4b3fa e102071 5f7fa3d 9862df5 0609bff   feat/m1a1-app-skeleton  = PR #4  (base: main)      5 commits
          │
          └─ 1a07a6c 5cad959 c0b11a0            M1.B world + client + report
                 │         │
                 │         └─ 15348b7           fix: manifest count          feat/m1b-world-and-client = PR #5 (base: feat/m1a1-app-skeleton)
                 │                              (also local docs/multi-world-audit, same commit, no own commits)
                 │
                 └─ 0fc3fdb 726a433 433b6c0 c7af9c3   art/visual-foundation (worktree ../project-imperium-art)
                                                       prototype + ART_DIRECTION + TECHNICAL_ART + ASSET_PIPELINE + VISUAL_ROADMAP + ADR-0016(art)
```

Verified with `merge-base` / `log A..B`:

| Question | Answer |
|---|---|
| PR #5 vs its base (`feat/m1a1-app-skeleton`) | exactly 4 commits: `1a07a6c 5cad959 c0b11a0 15348b7`. No M1.A1 duplication. |
| PR #5 vs `origin/main` | 9 commits = PR #4's 5 + M1.B's 4. **PR #5 is stacked on PR #4.** Mergeable, all CI jobs green on both (3 OS build-test, probe-compare, Godot client-smoke, GitGuardian). |
| `art/visual-foundation` vs M1.B | branched at `c0b11a0`: it **shares** the 3 M1.B feature/doc commits and adds 4 art commits. It lacks only `15348b7` (a one-line test-manifest fix). Shared commits are the same SHAs, not copies. |
| Prototype files in the M1 branch | **`client/prototypes/**` – none.** But see R2. |
| Uncommitted work at risk | `art` worktree: clean. Review worktree: only this work. **Shared checkout: see R1.** |

### 1.2 Integrity risks

| # | Risk | Severity | Recommended action (owner) |
|---|---|---|---|
| R1 | **Concurrent agent in the shared checkout.** At session start it was on `feat/m1b-world-and-client`, clean. Within minutes it was on `docs/multi-world-audit` with uncommitted `docs/ARCHITECTURE_DECISIONS/0016,0017,0018-*.md`, `docs/architecture/multi-world/*` and a modified `docs/README.md` (file mtimes seconds before my check; other `claude` processes running). Those files exist **only on disk, never committed** – one `git clean` or checkout accident loses them. Per the brief I did not touch the checkout. | High (data loss), easily avoided | Owner of that session: commit them on `docs/multi-world-audit` soon. |
| R2 | `docs/art/historical_view_A–D.png` (≈5.8 MB of prototype screenshots) are committed in `c0b11a0` and therefore inside PR #5/#4's M1 line. The art branch converts them to JPG and deletes the PNGs, so the content is consistent only if M1.B merges first. History cannot be cleaned without a rewrite (forbidden). | Low–medium (repo weight, not correctness) | Accept; merge M1.B before art. Do not rewrite. |
| R3 | **ADR number collision:** `art/visual-foundation` has `0016-world-visual-profiles-and-presentation-tiers.md`; the multi-world audit drafted `0016-world-identity-and-compatibility-manifest.md`. | Medium (confusing references already exist in both audits) | Renumber the **art** ADR to 0019 on its own branch (one unmerged file, no inbound merged references). The multi-world ADRs keep 0016–0018. |
| R4 | PR #5 targets the PR #4 branch. If #4 is **squash**-merged, #5 will show #4's commits again and conflict. Repo history uses merge commits (PR #1–#3). | Medium | Merge #4 with a merge commit, then retarget #5 to `main` (GitHub does it when the base branch is deleted). |
| R5 | Local `main` is 26 commits behind `origin/main`; `feat/m0-foundation` = old `main`. Harmless but misleading. | Low | `git fetch && git merge --ff-only` by the owner when convenient. |
| R6 | Both the art branch and the multi-world work edit `docs/README.md` → trivial textual conflict at merge. | Low | Resolve at merge. |
| R7 | `M1_B_REPORT.md` says 1161 tests / 357 architecture tests; actual after `15348b7` is **1160 / 356** (below). | Trivial | Fixed in the M1.B report (re-verified on merged `main` 19682c2: 1160 passed, 0 failed, 0 warnings). |

## 2. M1.B verification (code, not report)

`dotnet test Imperium.sln -c Release` on `15348b7` (SDK 10.0.405): **Core 278, Sim 468, Architecture 356, Host 35, Client logic 23 = 1160 passed, 0 failed.** Headless `run --seed 42 --ticks 30 --set-tax 0:1:2500` → `hash=b04bd7f3d547c07d` (the value CI compares against the Godot-hosted smoke). The Godot client was **not** built here; its CI job (`client-smoke`, Godot 4.7.2) is green on PR #5.

| Area | Verdict | Evidence |
|---|---|---|
| Generation determinism | **Sound.** Integer Voronoi, id-ordered loops, `Rng.Derive(seed, systemId, …)` per concern; tests: same seed ⇒ equal worlds, different seeds differ, geography independent of country count, world unchanged after 400 ticks. Cross-OS: the world hash is folded into `StateHash`, and CI diffs the headless output across Linux/Windows/macOS. | `WorldGenerator.cs`, `WorldGenerationTests`, `ci.yml` L62–67, L132–136 |
| Connectivity / adjacency | **Sound.** Validator derives adjacency from cells and requires declared == derived, symmetric, sorted, no self; checks per-province cell connectivity, per-country province contiguity, world connectivity. 1000-seed sweep + 7 country counts × 60 seeds all valid. | `WorldValidator.cs` |
| Validator coverage | **Good, with small gaps (not defects):** 9 negative test methods (several assert multiple violations) cover adjacency, ownership, contiguity, deposits, settlements and map; no negative test targets the goods-table rules (sequential ids, duplicate keys) or the "country has a food deposit" rule. | `WorldGenerationTests` |
| Seed reproducibility | Sound (above). Not pinned to a golden hash – deliberate (ADR-0014 §6, none before M1.H). | |
| Snapshot consistency | Sound: `Snapshot_IsInternallyConsistent`, immutable/replaced-not-mutated tests, static views built once. | `WorldSnapshotTests`, `SimHostTests` |
| Client → host command path | Sound. Client references only `Api`+`Host`; `HostBridge` → `Submit`; double validation (submit + apply); results one per request; log replay reproduces hash. | `SimHost.cs`, `SimHostTests` |
| Tax command validation | Correct for what it does: unknown target, not controller, 0..4000 bp. **But see D1.** | `Simulation.Validate` |
| Cross-platform CI | 3 OS build-test, 10- and 200-year probe compare, headless compare, JIT/GC matrix, Godot smoke. | `ci.yml` |
| Headless/client equivalence | Smoke boots `SimHost` in Godot, applies the same command, requires `hash=` equal to the headless runner at tick 30. Equivalent for the host/sim; it does not exercise rendering. | `Smoke.cs`, `ci.yml` L105–112 |

### 2.1 Defects and gaps

| ID | Finding | Class |
|---|---|---|
| **D1** | **Controller 0 cannot be commanded by anyone.** `Simulation.Create` gives AI countries `Controller = 0`; `Validate` rejects `Issuer <= 0` and requires `Controller == Issuer`. `SimHostTests` pins `(issuer 0 → NotController)`. M1.D's scripted AI ("same command path") is therefore impossible without a contract change. Not a bug today (no AI exists), a design conflict. | Blocker for M1.D; fix in C0 (§3) |
| **D2** | `HashWorld` does not hash `world.Goods` (only deposit good ids) nor any rule parameters (`MaxTaxBasisPoints`, start date, initial tax). Hosts with different content and the same seed produce equal hashes, defeating "seed + log ⇒ same hash" as a divergence detector. | Fix in C0, before M1.C adds more content |
| D3 | Money is **created** every tick: `Treasury += TaxBase × rate` has no payer. Fine as an M1.B placeholder, but it violates the M1.C money-conservation invariant. | Handle explicitly in M1.C (plan §4) |
| D4 | Sim produces display strings (`"Country N"`, good names, generated names) contrary to ADR-0012. Cosmetic today. | Track (multi-world F-10) |
| D5 | `Coastal` = "touches the map edge"; the sea is not modelled. Fine for M1; must not be read as geography semantics by M1.C trade. | Note |
| D6 | `Issuer` is a caller-supplied claim; the in-process host trusts it. Acceptable single-player; multiplayer needs the host to bind issuer to an authenticated session. | Design note (§3) |
| D7 | Report test count stale (R7). | Trivial |

No defect justifies rewriting M1.B. No code was changed by this review.

## 3. Controller identity and authorization

### 3.1 Findings

Today `PlayerId` means both "human player" and "controller", `0` means "none/AI", and a country's single `Controller` int is both the assignment and the authority. This conflates (a) *who may act* with (b) *what kind of actor it is*, and makes control non-transferable and AI un-issuable (D1).

The multi-world audit (F-19/F-20/F-21) reached the same conclusion and drafted ADR-0018 (Proposed, uncommitted in the shared checkout). **I endorse it with the amendments below.** I did not write a second controller ADR; two competing ADRs would be worse than none.

### 3.2 Recommended model (amends ADR-0018)

1. **Entities are distinct.**
   - *Country* (and later company, institution): a simulated entity. Never "is" a player.
   - *Controller*: `ControllerId` (>0) with `kind ∈ {Human, Ai}`; lives in simulation state so it is hashed, saved and replayed. Identity of a *connection/session* is a Host concern and maps onto a controller.
   - *Grant*: `(ControllerId, TargetRef, Permissions)`. M1 has one permission set, "Sovereign" (everything). A bitmask leaves room for ministers/advisors/co-rulers without code now.
   - *System*: `Issuer = System` (reserved id 0), only constructible inside the Host for scenario start, control reassignment and scripted/world events; `Submit` from outside rejects it (`Reject.NotAuthorized`).
2. **One pipeline.** `Command(Issuer: ControllerId)` → `Validate(authorize(issuer, target, permission), then rule checks)` → Input phase → log. Human, AI and System differ only in who may construct them. `Reject` gains `UnknownController`, `NotAuthorized` (replacing `NotController`).
3. **Control is mutable state.** `AssignControl(country, controller, permissions)` / `RevokeControl` are System commands logged like any other, so reassignment mid-game is deterministic and replayable. A country with no grant is *uncontrolled* (autonomous in-sim behaviour only), which is a different state from "AI-controlled".
4. **Economic ownership is not control.** A company is *owned* by a household cohort or a treasury (ledger concern, M1.C). Who may *command* it is a grant. M1.C therefore needs no controller semantics beyond "not yet commandable"; this resolves the ownership question that gated M1.C.
5. **AI executes outside the tick, through `Submit`.** The Host runs a controller phase between ticks: for each AI controller in ascending `ControllerId`, call `Decide(snapshot, tick, rng)` and `Submit` the result; the commands are applied in the next Input phase. AI RNG is `Rng.Derive(seed, AiSystemId, tick, controllerId)`. AI code has `Api` access only (compile-enforced by the layering tests, same as the client).
6. **Determinism does not depend on AI timing.** The simulation consumes only the ordered command log; commands carry the tick at which they were applied. Live-mode arrival order is fixed by the Host's request id and written to the log. Replay needs the log, not the AI. A slow or asynchronous AI therefore changes *what was submitted*, never whether replay matches. Constraint: no AI result may be applied except at a tick boundary through `Submit`.
7. **Viewer scope.** `ISimHost.Snapshot(viewer: ControllerId)` as ADR-0018 says; M1 returns identical content for every viewer. Do it in the same C0 change so the contract churns once.

### 3.3 Does the API need a change before M1.C?

**Yes, one small change, and it should be the first M1.C task (C0)**, not because the economy needs controllers but because (a) it touches `Command`, `Reject`, `CountryView`, `ISimHost.Snapshot` and the hash, all of which M1.C extends, (b) the log/save format does not exist yet, so the change is free now and a migration later, and (c) M1.D is impossible without it. The existing model *can* technically work by handing AI countries positive ids, but that hard-codes kind and cannot reassign control; I rejected it.

C0 scope (≈0.5–1 agent-day): `ControllerId` + kind + grants table in Sim; `Command.Issuer` type; `Reject` codes; System command path; `Snapshot(viewer)`; hash includes controllers/grants **and goods and rule parameters (D2)**; tests: AI controller commands its own country, cannot command others', System command rejected from `Submit`, reassignment replays, hash differs when goods/limits differ. No AI framework.

## 4. World identity and save compatibility

See [WORLD_IDENTITY_AND_SAVE_COMPATIBILITY](WORLD_IDENTITY_AND_SAVE_COMPATIBILITY.md). It adopts the manifest idea of draft ADR-0016 and cuts it to what must exist before the first save (M1.G).

## 5. Multi-world readiness

See [MULTI_WORLD_READINESS_SUMMARY](MULTI_WORLD_READINESS_SUMMARY.md). The detailed audit is the other agent's `docs/architecture/multi-world/MULTI_WORLD_ARCHITECTURE_AUDIT.md` (uncommitted in the shared checkout at review time); I spot-verified F-05–F-10, F-16, F-18–F-23 against the code and found them accurate.

## 6. Art direction and the art ADR (called "ADR-0016" in the brief)

Reviewed on `art/visual-foundation` (read-only): `ART_DIRECTION`, `TECHNICAL_ART_ARCHITECTURE`, `ASSET_PIPELINE`, `VISUAL_ROADMAP`, the ADR and the `historical-diorama` prototype source.

- **Distinction confirmed and required.** Four layers: (1) *shared rendering infrastructure* – one renderer, camera, selection, overlays, shader set; (2) *world visual profile* – data: palette, light, fog, post, material parameters; (3) *world assets and geometry* – models, architecture, vegetation, creatures, animation; (4) *world presentation content* – names, UI copy, audio, icons. The ADR already says the profile is data and that "procedural primitives alone do not reach the intended fidelity". The prototype shows that swapping `historical.tres` for `beyond_the_walls_probe.tres` changes *mood only*. **A profile is not a substitute for layers 3–4**; The Rise of Nexara needs authored assets (domes, rune machines, steam engineering, dragons, vegetation) regardless of profile.
- **Fallback verified.** The M1 client is a `_Draw` 2D province map with no 3D, shader or asset dependency; it runs in the Godot Compatibility renderer and is exercised headless in CI. It remains the always-available tier.
- **Isolation verified.** The prototype lives only in `art/visual-foundation` under `client/prototypes/` (outside `Imperium.sln` and CI); PR #5 contains none of it (R2 aside). Not integrated into M1.

### Status record

> **Art ADR: ACCEPTED, CONDITIONALLY.** Accepted as direction, on condition that (C1) it is read with the four-layer distinction above and a profile is never claimed to deliver layer 3–4 content; (C2) the performance validation at VIS-1 is completed and the minimum spec is *measured* (frame time, GPU/VRAM on a low-end Vulkan device, a Compatibility-renderer check of the 2D tier) before any 3D work is scheduled; (C3) no 3D, shader, asset or profile code enters `client/Imperium.Client` before M1.H; (C4) the ADR is renumbered (R3). The prototype has not been performance-validated; its screenshots are the only evidence.

This status must be written into the ADR file on `art/visual-foundation` by that branch's owner; this review did not edit another worktree.

## 7. Blockers needing a product-owner decision

| # | Decision | Recommendation |
|---|---|---|
| P1 | Accept draft ADR-0016/0017/0018 (identity manifest, ruleset boundary, controller) | Accept 0016 and 0018 with the amendments here; accept 0017 only as direction (no code before a second ruleset exists) |
| P2 | Approve C0 as a contract change before M1.C | Yes |
| P3 | Renumber the art ADR to 0019 | Yes |
| P4 | PR order and merge style | Merge #4 (merge commit) → retarget and merge #5 → art branch last |
| P5 | Treasury tax accrual stays a recorded `Mint` until M1.D replaces it with household/company transfers | Yes |
| P6 | "Households" in M1.C = per-settlement class cohorts (as in the accepted M1 plan), not individual households | Yes |
