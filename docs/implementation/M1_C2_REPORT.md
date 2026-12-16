# M1.C2 — Ruleset economics and deterministic seeding

Status: implemented on `feat/m1c-c2-economic-ruleset`.

C2 adds ruleset-owned economic content for goods, cohorts, recipes, seed parameters and price bounds. `EconomySeeder` creates cohorts, natural-resource companies, processing companies and one market per country in ascending world/content order. Every initial balance is posted as `Mint(InitialEndowment)` and every initial resource stock is posted as `Produce`; no economic balance or inventory is assigned directly.

The seeded economy is included in `Simulation.StateHash` and the complete economic rules table is included in `ContentManifest.Hash`. The seed uses the registered `SystemIds.EconomySeed` stream for company endowment variation. Missing settlement placement is represented by settlement id `0` for a country that has no settlement at the generated world size; the owning province and ledger account remain explicit and deterministic.

Tests cover identical seed/configuration reproduction, ruleset identity changes, deterministic rejection of invalid price parameters, auditable population/company/market seeding, explicit initial postings, and repeated runs at multiple country counts. Production, labor, market clearing, consumption, sweeps and economy snapshots remain C3–C7 scope.
