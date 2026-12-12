# M1.C4 Market and prices

## Status

C4 implements the first deterministic market loop. Each country has one market row for every ruleset good. On each tick, production runs first, then markets clear, then cohort needs are consumed.

## Clearing semantics

- Supply is the inventory of companies whose declared output good matches the market good.
- Demand is the affordable ruleset consumption need of cohorts in that country at the current price.
- Sellers are visited by company id and buyers by cohort id. This ordering is part of the deterministic simulation contract.
- A matched good is moved with `Ledger.Move`; the buyer pays with `Ledger.Transfer` using `TransferCategory.Purchase`.
- Household use removes goods with `Ledger.Consume` and `GoodsReason.Household`.
- No market operation mints money or produces goods.

## Price stability

Prices use integer-only bounded feedback. The signed supply/demand imbalance changes price by `PriceStepPermille`, capped by `PriceChangeLimitPermille` per tick. Prices are then clamped to ruleset-owned floor and ceiling multiples of base price. Empty markets keep their previous price. There is no random correction term.

The C4 tests cover repeated deterministic runs, multiple seeds, purchase and goods conservation, empty supply, price bounds, and per-tick movement bounds. They are behavioral tests: they inspect transactions, inventories, prices, and ledger invariants rather than only method completion.

## Known limitations

This is the M1.C market baseline, not a general exchange. Markets are country-local, have one clearing pass, use priority matching, and do not yet model transport, credit, inventories held by households between ticks, demographics, or economic sweeps. Those concerns remain future C5-C7 work.
