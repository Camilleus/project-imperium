# M1.C5–C7 report: a living economy, demography, ownership and public finance

**Date:** 2026-12-17. **Branch:** `feat/m1c-c5-demographics`, based on `origin/main` `371cfe2`. Tickets: TEON-0015-W, -0016-H, -0017-W and the public-finance part of TEON-0018-W (see "Status of the tickets").

## 1. What was found first

C2–C4 were merged and their tests were green, but on the real `main` the economy did not work as a system. Measured over 20 simulated years on seeds 1, 2, 3 and 42:

| Measure on `371cfe2` | Value |
|---|---|
| Employed people | about 0.35% of the population (76 of 21 456) |
| Market volume | about 12 units a day for the whole world |
| Prices | frozen on the floor or the ceiling of the allowed band |
| Money | grew about 50 times, only through the daily tax mint |

Causes, each fixed in this branch:

1. Processors (bread, cloth and the rest) could not buy their inputs; only the one-off seeded input existed. Firms now buy inputs on the market.
2. Firms did not react to demand. Headcount now follows unsold stock.
3. Wages were paid up front at a fixed rate that was above the value a worker adds once prices fell. Wages are now a share of the value added at market prices.
4. Hiring was local to a settlement, and the biggest settlement of a country could have no firm at all (permanent unemployment). The labour market is now national.
5. Processor capacity was fixed (40 jobs) whatever the population. It now scales with the country's population.
6. Prices reacted to stock, not to stock cover. They now balance on days of cover.
7. Households had one lump of money and spent it on one good. Their budget is now split across their needs.
8. Dividends and public spending as monthly pulses made households run out of money between pulses, which produced a four-month boom-bust cycle. Both are now paid daily at one thirtieth of the monthly rate.
9. The tax was minted from nothing every day. It is now withheld from wages and moved through the ledger.

## 2. What was built

- **C5 demography.** Monthly births and deaths per cohort from smoothed need satisfaction. Exact integer arithmetic; the fractional remainder is carried per cohort, so no random draw is needed. People move, money never does.
- **C5 ownership and dividends.** Ownership is a separate mechanism: stakes (company, owner account, share in permille). Dividends follow shares; whatever no private stake holds goes to the treasury of the company's country. Owners also fund a company's wage bill when it runs short, as a transfer. Initial allocation is ruleset data. **No social class is assumed to own anything.** The default ruleset uses `StateHeld`, a provisional placeholder. See `DECISION_INITIAL_COMPANY_OWNERSHIP.md`.
- **C6 sweeps.** `C6EconomySweepTests` runs 8 seeds for 20 years with ledger invariants every month, price bounds, the 0.3x..5x population bound and late-run floors for employment and need satisfaction. Two more seeds run with cohort ownership (invariants only), plus an extreme-policy run and a chunking-equivalence run.
- **C7 observability.** `EconomyView` in the API snapshot (population, workforce, employment, needs met by cohort, cash by holder, market price, supply, demand, volume and stock per good, last-tick money flows by purpose). A viewer sees only the countries it controls; the server view sees all. It is derived data and is not part of the state hash. The headless runner prints the same numbers and is now part of the cross-OS comparison.
- **Public finance (TEON-0018, partial).** Tax is withheld from wages at the country's rate. The treasury pays a policy share of its balance to households by population (`SetPublicSpending`, new command). The placeholder mint is gone. Treasury purchases of goods, budgets and categories are not built.
- **Client.** Economy tab with the two policy sliders, people, money, last-day flows and a market table with shortage and surplus marks; country choice on the main menu; Save and Load buttons.
- **Save and load (TEON-0021, partial).** `SaveGame`: versioned text save of the creation options, the applied command log, the still queued commands, the tick and the state hash. Load re-creates the world, replays the log through the normal path and refuses unless the hash matches. Corrupt, truncated, wrong-version and other-content saves fail with a named reason. No AI code runs on load. Cost: loading replays the log, so it is proportional to the game's age.

## 3. Measured results (final calibration)

Twenty simulated years, 4 countries, default ruleset (`StateHeld`):

100 seeds (1–100), each 7 200 days, ledger audit every 30 days:

| Measure | Result |
|---|---|
| Ledger invariant violations | 0 in all seeds |
| Population at the end, share of the start | mean 77%, minimum 47%, maximum 95%; 100 of 100 inside 0.3x..5x |
| Employment of the workforce in years 11–20 | mean 34.5%, range 28–38% |
| Needs met in years 11–20 | mean 71%, range 53–82% |
| Seeds reaching 40% employment | 0 of 100 |

The 100-seed run used an out-of-tree probe program over the same public `Simulation` API (it is not committed). A committed headless command for it is part of TEON-0032-H. The test suite itself runs 8 of these seeds.

Cohort ownership (Elite hold every company), 8 seeds: population 32% of the start on average (minimum 23%), late employment 20%, needs met 42%. Only 2 of 8 seeds stay inside the population bound. Money invariants hold in this mode too. This is the main input to the ownership decision.

Policy responses that the tests pin down:

- Tax revenue is zero at 0% and grows with the rate; money is never issued after seeding.
- With the treasury paying out nothing, the economy runs out of circulating money: employment in country 1 after 180 days is lower than with full payout (`HoardingTheTreasuryStarvesTheEconomyOfCirculatingMoney`).
- With a state-held economy, a higher tax does **not** drain households: the treasury owns the firms and funds their wages, so tax is mostly a transfer between holders. This is a consequence of the placeholder ownership, not a general law.

## 3a. A scenario that runs today (headless, seed 42, country 1, 360 days)

Measured with `run --seed 42 --ticks 360` plus the listed commands. The Godot client issues the same commands from the Economy tab.

| Policy | Employed of workforce | Needs met | Population | Treasury |
|---|---|---|---|---|
| Default (tax 10%, payout 100%) | 1 293 of 2 331 (55%) | 82% | 3 886 | 5 513 |
| Tax 30%, payout 0% from day 0 | 0 | 1% | 3 566 | 14 654 |
| Tax 0%, payout 100% | 514 (22%) | 63% | 3 885 | 6 359 |
| Default, then payout 0% from day 180 | 0 | 1% | 3 746 | 14 587 |

Reading: a treasury that hoards removes the money households and (under state ownership) firms need, and the economy stops within months. Zero tax is also worse than the default, because under `StateHeld` the treasury funds firm wages. Both are consequences of the provisional ownership placeholder and are the strongest argument for deciding ownership next.

## 4. Honest limits

- Employment settles at about a third of the workforce (workforce is 60% of the population) and needs met at about 70%. The M1 plan's "employment 40–98%" is **not** met. The floor in the test is 25%, set from the measured spread, not tuned until green.
- Many prices sit on the floor of the band, because capacity exceeds household need for raw goods. Prices still move for processed goods.
- Some countries lack deposits for a good (no ore, wool or fish) and there is no trade between countries, so those needs stay unmet there. Seed 7 ends at 47% of its starting population.
- Birth and death rates are first guesses chosen so a population near 80% need satisfaction is roughly stable. They are not historical.
- Not done: dynamic social groups, migration, goods decay (the field exists but is unused), treasury purchases, price history, event feed, the committed 100-seed headless report command, a Windows/macOS run of the new code (CI will do it), and any AI behaviour beyond the existing controller identity. PR #13 was audited and left untouched.
- The sweep tests add about 40 seconds to the Sim test project.

## 5. Determinism and architecture

- All arithmetic is `long`, `Int128` for products, and permille ratios; shares are split with `Apportion`; iteration is by ascending id. No float, no RNG in the new systems. Chunked advance equals single advance (tested over 3 simulated years; the headless 20-year hash is compared across operating systems by the existing CI job).
- The Godot-hosted state hash after 30 days equals the headless hash (`165f7b1ea87cb5f9`, run locally with Godot 4.7.2 mono).
- Layering is unchanged: Sim does not reference Api or Host; the client references only Api and Host.
- The state hash and the world identity changed (new rules, new state). No save format existed before this branch.

## 6. Reproduce

```
dotnet test Imperium.sln -c Release
dotnet run --project src/Imperium.Headless -c Release -- run --seed 42 --ticks 3600 --set-tax 10:1:2500 --set-spending 20:1:600
```
