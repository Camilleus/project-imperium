# Decision needed: who owns companies at world start

**Status:** open, needs an owner decision. **Raised by:** M1.C5 (TEON-0015-W). **Date:** 2026-12-17

## Why it matters
Dividends follow ownership shares and nothing else. Which actors hold the equity at the start of a world therefore decides where profit flows, how much of it households can spend, and how stable the economy is. Social class does not imply ownership anywhere in the code: a cohort is a population segment, and an owner is a ledger account with a share.

## What exists now
- Ownership mechanism (`OwnershipRules`, stakes, `PayDividends`, `Recapitalize`) is independent of social class. Stakes are held by any account; whatever no private stake holds belongs to the treasury of the company's country.
- Initial allocation is ruleset data (`InitialOwnership`): `StateHeld` (no private stakes) or `CohortOfKind` (every company wholly held by one cohort kind in its settlement or country).
- The default ruleset ships `StateHeld`. That is a **provisional, reversible placeholder**, not a product decision. It is part of the world identity hash, so changing it is a new ruleset version.

## Measured effect (20 simulated years, 4 countries, current calibration)
| Initial ownership | Seeds | Population vs start (mean / min) | Late employment of workforce | Late needs met | Seeds inside the 0.3x..5x bound |
|---|---|---|---|---|---|
| `StateHeld` | 20 | 76% / 47% | 34% | 70% | 20 of 20 |
| `CohortOfKind` (Elite) | 8 | 32% / 23% | 20% | 42% | 2 of 8 |

Concentrated private ownership with the present payout and spending parameters drains household purchasing power. The result is a weaker economy, not a bug in conservation (money invariants hold in both modes).

## Alternatives
1. **State-held at start** (current). Stable. Politically strong: the treasury is the economy's engine. Historically odd for a trade-and-craft world.
2. **Elite own everything.** Matches a stylised feudal picture, but fails the population bound today. It would need redistribution levers, higher elite consumption, or a different payout rule before it is playable.
3. **Mixed**: elite own part of the companies, the treasury or other cohorts hold the rest. Needs per-company data in the scenario; the mechanism already supports partial stakes (shares that do not sum to 1000 leave the rest with the treasury).
4. **Broad household ownership** (shares spread by population). Most circulation, least character.

## Recommendation
Keep `StateHeld` as the M1 scenario default until the owner decides. If the owner wants private capital in M1, choose alternative 3 and tune it with the same sweep (`C6EconomySweepTests`, 100-seed headless sweep) before accepting it.

## Update (TEON-0031-D)
A generic `Allocated` seeding mode and a 100-seed comparison of state-dominated, mixed and concentrated configurations are in `TEON-0031-D_OWNERSHIP_MODEL.md`. The decision above is still open; the default is unchanged.
