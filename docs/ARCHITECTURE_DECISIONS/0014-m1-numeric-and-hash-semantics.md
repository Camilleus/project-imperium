# ADR-0014: Freeze M0.1 numeric, hash and RNG semantics for M1
- Status: Proposed (needs owner acceptance, see `implementation/M1_IMPLEMENTATION_PLAN.md` D3)
- Date: 2026-12-11

## Context
M0.1 left open (`implementation/M0.1_DEFECTS_AND_DECISIONS.md` C): rounding policy, overflow policy, `Frequency.DeltaDays`, `StateHasher` input contract, RNG version in saves. Saves, command logs and hashes written in M1 depend on them. Changing them later invalidates every stored artefact.

## Decision
1. **Rounding:** keep the current behaviour — division and ratio helpers truncate toward zero. Any split of money/goods that must conserve totals uses `Apportion`/`Money.Split`/`Quantity.Split` (remainder-exact); no other rounding code is introduced in `Imperium.Sim`.
2. **Overflow:** keep `checked` arithmetic; overflow throws. In `Imperium.Host` an exception during a tick aborts the session with a diagnostic (no recovery attempt, no partial state published). M1 magnitudes are far below limits; a test asserts worst-case magnitudes per ledger.
3. **`Frequency.DeltaDays`:** stays equal to `PeriodDays(tier)`; M1 systems use it only for monthly (T2) systems.
4. **`StateHasher`:** frozen as hash version **1** (as implemented, including `Add(int)` ≠ `Add(long)` behaviour). Hash version is stored in every save and command log; a different version is rejected, not migrated. The hash is a determinism check, not an integrity or security mechanism (saves carry their own checksum).
5. **RNG:** algorithm version 1 recorded in saves per `RNG_VERSIONING.md`; `Rng.Derive(seed, systemId, tick, partition)` is stateless per tick, so a save stores seed and tick only. Registered `systemId` constants are part of the format.
6. Golden probe hashes remain unfrozen until `Scenario.cs` is independently reviewed; M1 adds its own golden hashes only after M1.H.

## Consequences
+ Unblocks save/load and replay without touching M0.1 code or tests.
+ No behaviour change, so no M0.1 re-verification.
− Truncation bias is accepted; ledger tests (not rounding policy) guarantee conservation.
− A future change to any of the above requires hash/format version 2 and a migration or a deliberate save break.

## Alternatives
Round-half-even / saturating overflow / tagged hasher v2 (stronger, but changes M0.1-verified behaviour and delays M1 with no player-visible gain). Revisit before 1.0.
