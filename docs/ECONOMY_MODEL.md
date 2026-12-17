# Economy Model

Status: Draft v1. Related: SIMULATION_DESIGN, WORLD_MODEL §8, POLITICAL_MODEL §5.

## 1. Design goals

- One consistent value system: production, trade, consumption, taxation, firm finance and public budgets all speak the same units and obey conservation.
- Emergent prices, wages, enterprise births/deaths, specialization and trade patterns.
- Hybrid fidelity: detailed physical goods where it matters; abstract models elsewhere; both inside the same accounting.
- Plural ownership and organization forms: no capitalism/socialism slider.
- Computationally bounded: every part has an aggregate fallback.

## 2. Common economic model

### 2.1 Units
- `Money`: signed 64-bit fixed-point, scale 1/1000 of the **unit of account** of a currency. One currency in the MVP; multi-currency designed in (every Money amount is tied to the currency of the account holding it; conversions only through the Monetary module).
- `Quantity`: signed 64-bit fixed-point (1/1000 of a good's natural unit: tonne of grain, bolt of cloth, …). Goods define the unit and a `weight`/`bulk` for logistics.
- `Price` = Money per Quantity unit, fixed-point with extra precision (Q.16).
- `Ratio`/rates: fixed-point or permille ints. Time rates are per-year in data.
- Rounding: always **floor toward zero with remainder carried** (or to the payer's disadvantage consistently); all splits use "largest remainder" so Σ parts = whole. No money is created or destroyed by rounding.

### 2.2 Accounts and the ledger
- Every holder of money has an **Account**: `Treasury(state)`, `RegionBudget`, `CityBudget`, `Enterprise`, `CohortWealth` (per-capita × size, kept as total), `Group wallets` (optional for organizations like guilds/church), `Bank`, `Foreign` (rest of world), `Mint/Burn` (only Monetary module).
- All money movements are **Transfers** `(from, to, amount, category, tick)` posted through the `Ledger`. No module mutates a balance directly.
- Categories (wages, taxes, purchases, rents, interest, transfers, subsidies, investment, debt service…) feed national-accounts style aggregates (GDP-like measures, sector value-added, trade balance, budget deficits) **as sums of ledger entries**, never separate bookkeeping. Aggregates computed incrementally per period.
- **Invariant**: Σ balances + Σ debts-adjustments changes only by recorded Mint/Burn and by Foreign flows. Test: run 100 years; `Δ(total money) == Σ mint − Σ burn`.
- Goods conservation: Stocks change only by *production, consumption (destruction), trade, decay, construction use*. A `StockLedger` mirrors the money ledger (per-good in/out by category). Invariant: `Δstock == produced − consumed − decayed ± trade ± losses`.

### 2.3 Goods
`GoodDef`: id, name key, unit, category (food, raw, intermediate, tool, consumer, luxury, military, construction, service-like), base value (price anchor for initial prices and sanity bounds), perishability (decay/yr), bulk, tradable flag, substitutes group, needs tags, era availability.
**Services** (education, healthcare, security, administration, religion, entertainment) are modeled as *capacity-based goods* consumed where produced (non-storable, non-tradable, or tradable only within a catchment). Same accounting, flagged accordingly.

### 2.4 Production recipes (data)
`RecipeDef`: inputs (good, qty per batch), outputs, labor requirement by skill, capital/building requirement, tech requirement, cycle time, seasonality, location requirements (deposit type, soil, water), optional byproducts, pollution/side effects (later).
- **Detailed chains** (flagged `detailed` per recipe family, e.g., food, textiles, metals, construction materials): physical inputs consumed, outputs stocked.
- **Abstract production** (for low-importance sectors/regions): output = `productivity × labor × capital^α` with inputs aggregated into a single "intermediate basket" cost; still posts money and goods transfers through the ledger so accounting stays closed.
- Fidelity can differ per *market/region tier* (LOD) while recipes stay identical.

### 2.5 Production function (concrete)
For an enterprise operating recipe R with building capacity K, employed labor L (skill-weighted), tech multiplier A, input availability factor I (min over inputs of available/required), and resource/soil factor S:
```
batches = min( K, L_eff / labor_per_batch, inputs_available / input_per_batch ) × A × S    (per cycle, scaled by dt)
```
Fixed-point throughout; Leontief limitations on inputs, substitutable only where recipe defines alternatives; diminishing returns from fixed natural resources (S per hex/province: land supply, deposit richness).

## 3. Markets

### 3.1 Structure
- A **Market** is a set of provinces (catchment) connected by transport inside a threshold cost, owning per-good **MarketBook**: price, supply offered, demand, stock, turnover, shortage/surplus history.
- Participants are **aggregated by kind**, never individually enumerated per transaction: enterprises sell outputs and buy inputs; cohorts buy consumption goods; treasuries buy goods (military, construction); merchants/trade enterprises arbitrage between markets.
- **Clearing (T1 for detailed, T3 for abstract)**: for each good: gather supply S(p) and demand D(p) as monotone schedules reconstructed from participant parameters; find clearing price by bounded iterative adjustment (`p_{t+1} = p_t × (1 + clamp(k × (D−S)/(D+S), −m, +m))`, with step bound m and inertia). Allocation when rationed: priority classes (state procurement under law, essential needs by priority, then proportional), tie-break by ID. Stocks buffer shocks: excess supply accumulates in stock up to storage capacity; shortages deplete stock first.
- **Price bounds**: sanity band around the good's long-run anchor (e.g., 0.05×–50×) to avoid numerical explosions; hitting the band produces a diagnostic.
- **Information/lag**: participants react to prices with lags (rolling averages); no omniscient arbitrage.
- Market power: per-good concentration (HHI) computed from enterprise shares in the market; monopolies/cartels are emergent (see §4.5) and can set markups bounded by demand elasticity.

### 3.2 Cost and the price anchor
Initial prices derive from recipes (input costs + labor + margin) and are then free. A cost-of-production **diagnostic** (for UI and balance tools) is computed continuously so players see "price vs cost".

## 4. Enterprises

### 4.1 Forms and ownership (data-defined organizational forms)
`OwnershipStructure`: a list of `(holder, share)` where holder ∈ {person, family/dynasty, cohort/stratum (communal or cooperative), guild, state/region/city, other enterprise (holding), foreign}. Governance parameters by form:

| Form | Capital source | Decision rule | Profit use | Notes |
|---|---|---|---|---|
| Family business | Family wealth | Head of family | Family consumption + reinvestment | Inheritance rules by law/culture |
| Private enterprise | Owner(s) / lenders | Owner(s) | Dividends/reinvestment | Core "market" form |
| Guild-owned / guild-regulated | Member contributions | Guild assembly | Member welfare, monopolistic regulations | Barriers to entry; restricts competition by law/privilege |
| Cooperative | Member contributions | Member vote | Member income / patronage | Smaller scale, resilient to downturns, slower growth |
| Communal | Community | Communal norms | Shared | Common in early eras (village fields, tribal herds) |
| State-owned | Treasury | Government objectives | Treasury or policy goal | May run at loss for strategic goals |
| Corporation | Share capital | Management + shareholders | Dividends/retained | Later eras; enables mergers, financial markets |
| Financial institution | Deposits/capital | Management | Interest margin | Lends to enterprises/state |

Form is a **behavior profile** (objective function, risk tolerance, reinvestment ratio, hiring rules, legal constraints), not a different class hierarchy.

### 4.2 Enterprise state
`Enterprise { id, form, ownership list, sector, locations (provinces/settlements), recipes active, buildings/capacity, workers by cohort/skill, inventory, cash account, debt, expected margins (rolling), age, management quality, tech level, license/privileges }`.

### 4.3 Lifecycle (emergent)
- **Entry (T3)**: for each market/sector, estimated profit rate (price − cost, utilization, wage levels, local demand) vs hurdle rate (depends on risk, interest rates, legal friction, cultural/tech enablers). If attractive and capital exists (private savings from wealthy cohorts, guild funds, state decision, foreign investors), a new enterprise of the appropriate form is founded at an appropriate location. Seeded randomness picks among qualifying founders/sites.
- **Operation**: decisions per period — hire/fire to target margin, buy inputs, set output, adjust price markup (if market power), invest in capacity/tech, pay dividends, borrow/repay.
- **Growth and expansion**: reinvest retained earnings into capacity, new locations, vertical integration (take over input/output stages).
- **Consolidation**: mergers/acquisitions (T3) when synergy > cost and law allows; **monopoly** emerges from concentration; regulators/antitrust laws can respond. Privileges/charters (royal monopoly) are legal instruments in Law module.
- **Failure**: sustained negative cash flow + insolvency ⇒ restructuring (state bailout optional), sale, liquidation (assets to creditors; workers released; chronicle event `EnterpriseBankrupt`). Liquidation conserves assets: remaining cash → creditors then owners; goods → market; buildings → vacant capacity or repurposed.
- **LOD**: tier B aggregates enterprises into sector **pools** (distribution of firm sizes, aggregate capital/profit rates) with births/deaths as flows; tier A individual firms; tier C only sector productivity scalars.

### 4.4 Player interactions with enterprises
Found (state-owned or subsidized private), finance (loan/grant/equity), regulate (standards, licenses, price caps, minimum wages, safety rules), tax differentially, nationalize (compensation by law, with legitimacy/group reactions), privatize (auction/voucher/sell-off), grant privileges/monopolies, set procurement. All through the Command interface with cost previews.

### 4.5 Market power, monopolies and regulation
Markup limit = f(elasticity, concentration, barriers, regulation). Price effects feed back into cohort satisfaction and inflation. Cartel formation is a probabilistic emergent event when HHI is high, enterprises are of "private/guild" forms, and enforcement capacity is low.

## 5. Trade and logistics

### 5.1 Structure
- Markets are nodes; **TradeLinks** connect markets via transport modes (road, river, sea lane, rail, canal, caravan route, air later) with cost per quantity×distance, capacity, speed, risk (piracy, banditry, war), and administrative friction (tariffs, embargo, licensing).
- **Flow allocation (T3, with weekly settle for detailed routes)**: for each good, compute for each market pair `arbitrage = p_dst − p_src − transport − tariffs − risk premium`. Merchants (trade enterprises/cohorts) route flows proportional to positive arbitrage under capacity constraints (greedy by margin with partial fills; ID tie-break). Flows move **goods** (decrease source supply, increase destination supply) and **money** (via merchant accounts and tax events).
- **Detailed physical logistics** for flagged *strategic routes* (e.g., grain convoys for capital, bulk raw materials to a key industrial city, troop supply lines): discrete **Shipments** with position, speed, capacity, risk, subject to interception. Non-strategic flows are instantaneous-with-delay aggregates (delay = travel time buffer).
- **Infrastructure**: roads, rivers/ports, canals, railways, harbors are built by states, regions, cities or enterprises; they change the cost graph and are maintained (maintenance cost ↔ decay). Cost graph precomputed (shortest-path trees per market) and updated on infrastructure change events.
- **Trade policy**: tariffs (ad valorem/specific), embargoes, quotas, staple rights, free-trade zones, trade agreements, ports/customs capacity limits. All compile into per-link per-good parameters (Policy view).
- **Dependencies**: derived metric `dependency(state, good)` = share of consumption/inputs imported from a single partner; used by diplomacy AI and by player UI ("exposure").

### 5.2 Money and goods flows across borders
Foreign accounts per currency; balance of payments from ledger categories; capital flows (loans, investments) via financial institutions and treasuries.

## 6. Labor market

- **Supply**: workforce = cohorts' adult members × participation rate (by culture, age band, gender norms-by-law/culture as data, wealth, legal constraints), segmented by skill level.
- **Demand**: enterprises' target workforce by skill (from capacity utilization and expected margins).
- **Clearing (T1 hiring, T2 wage setting)**: wage per `(market-labor-area, skill)` adjusts toward clearing with bounded step; matching with friction (search/matching: a fraction of vacancies/unemployed matched per period depending on distance, information, institutions). Unemployment = residual; **underemployment** for subsistence sectors (low productivity).
- **Qualifications**: education institutions raise cohort skill distribution over time (T4); skills shape productivity; migration of skilled labor follows wage differentials.
- **Working conditions**: hours, safety, child labor, enforced rest days etc. are Law parameters. They modify productivity (short-term output vs long-term health), satisfaction and organizing potential of worker groups (unions emerge in later eras via Society module).
- **Unfree labor** (serfdom, slavery, corvée) is a *legal-status attribute of cohorts* handled by the Law module: affects mobility, wage mechanism (non-wage extraction), group grievances, and enforcement cost. Designed as data-driven rules, **handled with sensitivity** in the content/presentation layer.
- **Migration**: labor-driven, ties into WORLD_MODEL §6.4.

## 7. Consumption and living standards

- Needs hierarchy per era pack; each cohort at T2 forms **budget** = income (wages, profits, rents, transfers) + drawdown of savings − taxes − savings contribution. Allocation: needs by priority; within a need, goods chosen by price-weighted preference among substitutes (nested logit-like fixed-point weights) with budget constraint.
- Outputs per cohort per period: need satisfaction ratios, savings change, consumption volume by good (demand into markets for the next clearing cycle), **living standard index** (weighted needs coverage + purchasing power + services).
- Living standard feeds: births/deaths (subsistence), migration, satisfaction and group radicalization, labor productivity (health, nutrition), domestic demand structure (Engel-like shifts as income grows), crime/unrest.
- Savings: cohorts with surplus save in banks or hoard goods; capital for enterprise formation emerges from savings (private) and taxation (public).

## 8. Public finance

### 8.1 Entities
- **Treasury** of the state; **budgets** at central/regional/city levels, each with revenue sources, expenditure responsibilities, transfer rules between levels (law-defined). Hybrid fiscal federalism emerges from Regional Governance settings (POLITICAL_MODEL §6).

### 8.2 Taxation (hybrid, evolving)
Tax instruments are data-defined (`TaxDef`): base, collection mechanism, administrative cost, evasion characteristics, era availability, who can levy (central/regional/city), and incidence rule. Examples across eras: head tax, land tax, tithe/church tax, tribute, customs & tolls, excise/salt/market fees, tax farming, corvée, income tax, corporate tax, property tax, VAT, inheritance tax, resource royalties.
- **Revenue(tax, jurisdiction) = Σ rate × base × compliance**, where *compliance* = f(administrative capacity, legitimacy, local autonomy, enforcement spending, inequality of burden, informal economy share), and **administrative cost** reduces net revenue.
- **Base tracking**: bases are *measured* from ledger aggregates (e.g., transactions, land value, wages), so tax changes feed into behavior and conservation holds.
- **Incidence & behavior**: statutory incidence differs from economic incidence (pass-through to prices/wages determined in market clearing); high taxes reduce activity (elasticities per base), raise evasion, and generate group opposition (Society module).
- **Evolution**: new instruments unlock with administrative/tech/institutional capacity (can't levy income tax without census/records); tax farming/personal collection yields lower compliance but needs little bureaucracy.

### 8.3 Spending
Categories: military, administration & courts, infrastructure (build/maintenance), education, healthcare, research, public services/security, debt service, transfers/subsidies, court/dynastic expenses (era/gov dependent), wages of state employees, procurement. Each is a **budget line** with allocation, execution rate (limited by administrative capacity), and effects expressed as modifiers/capacity (not magic multipliers): e.g., education spending → school capacity → cohort skill progression.
- Budget rounds: yearly plan (T4), monthly execution (T2). Regions/cities have their own cycles.
- **Shortfall rules**: arrears (unpaid wages → unrest, desertion), borrowing, debasement (era/gov dependent), emergency taxes, asset sales.

### 8.3a Government purchases of household goods (implemented in M1.D)

The treasury may buy goods that households need, instead of (or in addition to) paying cash. Policy: a monthly budget share of the treasury balance (a thirtieth of it is available per day) and a set of goods. Each day, for each chosen good, the treasury orders what households still lack after their own budget-limited purchases; if the orders cost more than the day's budget it is split in proportion to order value; the treasury is one more buyer in the market clearing (pro rata with households and firms, no priority); payment is a ledger transfer (`GovernmentPurchase`); the goods go straight to the country's households in proportion to what each cohort still lacks and are consumed in the normal way. Nothing is created, nothing can be bought that no household needs, and the treasury cannot spend more than it holds. Measured effect in the current model is small and positive when additional to cash payouts and negative when it replaces them (`docs/implementation/TEON-0157_OWNER_DECISIONS.md`). Strategic reserves, infrastructure upkeep and trade are not implemented.

### 8.3b Staple guarantee (implemented in M1.D)

Without trade a country that has no grain or wood deposit cannot feed or equip itself. The ruleset lists the raw goods every country is guaranteed a deposit of (default grain and wood); the generator adds a deposit where a country has none and the validator enforces the list. Scenarios with trade may list fewer goods.

### 8.4 Debt and finance
- **Debt instruments** (data): loans from private creditors/banks/foreign states, bonds, forced loans, consols, floating debt; terms: principal, rate, maturity, collateral, covenants, seniority.
- **Creditors** are actors with models: merchant-bankers, banks (limited reserves), foreign states, domestic households (bonds via savings). Credit supply depends on perceived creditworthiness (debt/revenue, defaults history, legitimacy, stability, war risk) → interest rate spread.
- **Default/restructuring**: when service > capacity or by choice; consequences: higher spreads, creditor retaliation, loss of legitimacy, collapse of banks holding the debt (contagion through bank balance sheets), possible creditor-state military action in later eras.
- **Monetary system** (evolves): commodity money (metal weight/fineness), debasement, paper/credit notes, central bank/fiat. Money supply tracked; inflation = price-level change measured by a basket index; seigniorage as Mint income; exchange rates between currencies from trade balances and fineness/confidence. MVP: single fixed commodity-money currency with inflation measured but no debasement.

### 8.5 Public enterprise
State-owned enterprises post to Treasury; subsidies and losses visible in budget; privatization proceeds are revenue (one-off) → affects budget realism.

## 9. Cross-system feedbacks (summary matrix)

| From → To | Channel |
|---|---|
| Production → Market → Prices → Consumption | Supply, prices |
| Wages/profits → Cohort income → Consumption/Savings | Ledger |
| Savings → Capital → Enterprise formation/Investment | Capital allocation |
| Tax policy → Behavior (supply/demand/evasion) → Revenue | Policy views + ledger bases |
| Spending → Infrastructure/Education/Security → Productivity/Compliance | Capacity & modifiers |
| Prices (food) → Satisfaction → Unrest → Stability/Legitimacy | Society |
| Law → Enterprise forms, labor rights, trade barriers → Economy | Policy compilation |
| Tech → Recipes, productivity, new goods | Content gating & modifiers |
| War → Demand shock, destruction, labor loss, trade disruption | Events + modifiers |
| Debt → Interest spreads → Budget room → Policy choices | Finance |

## 10. Balancing and sanity

- **Self-stabilizing defaults**: bounded price steps, minimum viability floors (subsistence production never fully collapses), buffer stocks, enterprise decision inertia.
- **Calibration**: baseline economy "steady-state test": a closed world with constant tech should converge to a stable price/wage regime within X simulated years across seeds; shocks (harvest failure, tax rise) produce plausible transient responses and recovery.
- **Diagnostics**: dashboards in the inspector: price vs cost, profit rates per sector, vacancy/unemployment, trade imbalances, money velocity, budget flows (Sankey).
- **Anti-exploit**: transactions between parties of the same player-controlled entity net out correctly; no infinite-loop arbitrage thanks to transport costs/transaction costs; rounding conserves.

## 11. MVP subset

| Area | MVP implementation |
|---|---|
| Goods | ~12 goods: grain, flour, bread, fish/livestock (optional), flax/wool, cloth, timber, charcoal, iron ore, iron, tools, plus services: security, administration |
| Recipes | 3 detailed chains: food (farm → mill → bakery), textiles (flax/wool → cloth → clothing), metals (ore + charcoal → iron → tools). Others abstract |
| Markets | One market per catchment (3–5 markets), weekly clearing for all goods (cheap at this scale) |
| Enterprises | Forms: family business, private enterprise, state-owned. Entry/exit/expansion enabled; guild and cooperative forms in post-MVP unless trivial via the same behavior-profile mechanism |
| Trade | Market-to-market flows over roads/rivers/sea with tariffs; no discrete shipments |
| Labor | 3 skill levels; wage clearing; unemployment |
| Consumption | 4–5 need categories; substitution among 2–3 goods per need |
| Finance | Taxes: land tax/head tax, customs tariff, (optional) tax on enterprise profits; budget lines: administration, military, infrastructure, public works; borrowing from a merchant lender with interest; no bank balance sheets |
| Money | Single commodity-money currency, no debasement; inflation index measured |
