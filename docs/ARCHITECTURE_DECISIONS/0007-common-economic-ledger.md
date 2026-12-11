# ADR-0007: Single economic value model with a double-entry ledger and a mirrored stock ledger

- Status: Accepted
- Date: 2026-12-11

## Context
Production, trade, consumption, taxation, enterprise finance and public budgets must use consistent values and flows, with exact conservation, across detailed and abstract fidelity levels.

## Decision
- `Money` and `Quantity` are scaled `long` fixed-point; `Price` has extra precision. Rounding uses largest-remainder so splits conserve.
- All money movements are `Transfer(from, to, amount, category)` through the **Ledger**; no module mutates balances directly. Accounts exist for treasuries, budgets, enterprises, cohort wealth, banks, foreign sector, and a Mint/Burn account owned by the Monetary module.
- A **StockLedger** records goods movements by category (production, consumption, trade, decay, construction).
- National-accounts aggregates (GDP-like, value added, trade balance, deficits) are **sums of ledger entries by category**, not separate bookkeeping.
- Abstract production still posts through the ledger.
- Invariants tested continuously: Σ money changes only by Mint/Burn and Foreign flows; Δstock = produced − consumed − decayed ± trade.

## Consequences
+ Exact conservation, free diagnostics (Sankey, GDP), uniform tax bases, LOD conversions verifiable.
− Ledger overhead on hot paths → batched transfers per category/period, aggregate postings at tier B/C.
