# TEON-0033-W: AI controller compatibility review against the PR #18 economy

Scope: PR #13 (first AI controller) merged with PR #18 (`90f2439`: tax withheld from wages, `SetPublicSpending`, `EconomyView`). Branch `fix/ai-controller-economy-compat`.

## What was checked

| Question | Result | Evidence |
|---|---|---|
| What did the AI observe? | Only `CountryView.TaxBasisPoints`, to compare with a fixed target. It never read treasury, tax base or growth. `TaxPolicyAI` therefore means the same under the new semantics; it is just blind to the economy. | `AIContracts.cs` `TaxPolicyAI.Decide` |
| Uses `EconomyView`? | No, before this change. Now `AIObservation.OwnEconomy` carries the own `CountryEconomyView` only. | `AIController.Decide` |
| Authorization intact | Yes. Commands go through `ISimHost.Submit` with the AI's own `ControllerId`; `Simulation.Validate` demands `Sovereign` for `SetTaxRate` and `SetPublicSpending`. `ISimHost` has no treasury or ledger mutator; `SubmitSystem` is not on the interface. | `AIController.SubmitDecision`, `SimHost.Submit`, `Simulation.Validate` |
| Replay free of AI | Yes. `SaveGame.Load` builds a `SimHost` and calls `host.Replay(entry)` on logged commands; no `AIController` or policy type is referenced in `SaveGame.cs`. AI commands are ordinary `SetTaxRate` entries (`tax <issuer> <country> <bp>`). `SetPublicSpending` is also serialized. | `SaveGame.cs` Load/Line/ParseCommand |
| Deterministic | Yes. No float, clock or randomness in `AI/`; no unordered iteration (linear scans of immutable arrays). Policy state is none; cooldown is derived from `Tick`. | grep of `AIContracts.cs` |
| Viewer scoping | Yes for the observation: `SnapshotFor(controller)` returns `Economy` only for countries with `ControlRelation.Self`, and the observation exposes only the own country. Note: the viewer `WorldSnapshot.Countries` still lists every country's treasury and tax (pre-existing public view); the AI discards them. | `SimHost.BuildEconomy`, `AIController.Decide` |

No code fix was needed for authorization, replay or scoping.

## What was semantically stale

The fixed-target policy is the only decision logic and is blind to the new economy. Under the new rules a higher tax lowers household net income and need satisfaction and (indirectly) employment, and is not "free treasury growth". A policy that chased treasury would be harmful. Measured (seed 42, 4 countries, 4 simulated years, AI on country 3, initial spending 1000 permille):

| Tax policy | Tax bp | Employed | Needs permille | Treasury milli |
|---|---|---|---|---|
| fixed 0 | 0 | 1256 | 737 | 8,285,857 |
| fixed 1000 | 1000 | 1176 | 711 | 9,550,979 |
| fixed 4000 (cap) | 4000 | 921 | 660 | 12,174,769 |
| `AdaptiveTaxPolicyAI` | 500 (max seen 1000) | 1215 | 677 | 8,667,928 |

The cap maximizes treasury but costs 27% employment and 77 permille of needs relative to no tax. Employment is not monotonic in tax (market noise), so it is a hazard signal, not a clean law.

## What changed

- `AIObservation.OwnEconomy` (optional, own country only), filled by `AIController.Decide` from `WorldSnapshot.Economy`.
- `AdaptiveTaxPolicyAI`: acts only when `Tick % cooldown == 0` (30 ticks); cuts tax by one step (250 bp) when need satisfaction < 650; raises one step only when needs >= 800 and treasury < 3 ticks of last-tick wage bill; otherwise holds (hysteresis band 650..800); clamps into [500, 2000] bp. Pure function of the observation; no state.
- `tests/Imperium.Host.Tests/AIEconomyCompatTests.cs` (8 tests): no-grant rejection, viewer-scoped observation, cross-country spending rejection, reaction rules, determinism, multi-year comparison against the cap-chasing policy, monthly step bound, save/load replay equivalence with the policy call count unchanged.
- `tools/ci/expected_tests.json`: merged entries plus `AIEconomyCompatTests: 8`.
- Architecture doc updated. `docs/project-management/ticket-registry.json` untouched.

## Risks

- Thresholds (650/800, reserve 3 ticks, band 500..2000) are tuned on one seed only; the sweep is small.
- Needs satisfaction is a country-wide average; it can hide a starving cohort. `CohortView` is not used yet.
- Default spending is 1000 permille, so the treasury is nearly always thin; the "raise" branch is easy to trigger when needs are high. Spending is not controlled by the AI.
- Nothing schedules the AI: callers must invoke `SubmitDecision` themselves (the policy gates on tick).
- Hash comparison in tests are within-run only; the per-seed numbers in the multi-year test depend on the economy rules of PR #18 and will need re-baselining if those change.

## Next steps toward a useful country AI

1. Inspect the economy: per-cohort needs and unemployment, shortage detection from `MarketGoodView` (demand > supply, price spikes).
2. Evaluate tax: model revenue as rate x wage bill from `LastTick`, avoid raising when revenue per point falls.
3. Treasury constraints: explicit reserve target and `SetPublicSpending` as a second lever (permille is monthly payout; setting it needs a joint tax/spending budget rule so the AI does not hoard or drain).
4. React to shortages and household needs: lower tax or raise spending when specific cohorts are below need thresholds.
5. A scheduler (every N ticks per AI controller) outside the sim, with its own tests, then personality/difficulty parameters. Any LLM stays advisory and outside replay.

## Integration

Merge PR #18 first, then this branch (it already contains the #18 merge commit, so it applies cleanly on top and PR #13 reduces to its own changes plus this fix).
