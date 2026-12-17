# M1.E plan: an economy the player can read and trust

**Status:** proposal for owner review, written under TEON-0158-LW on 2026-12-17. Nothing here is implemented. It depends on the owner decisions in `TEON-0158_REPORT.md` section H (decisions 1, 2 and 4).

## Goal (one)

A player who opens the M1 scenario can tell, from the screen alone, **what their country makes, what its people need, why a need is unmet, and what a policy change did**, and the economy behind those numbers is calibrated by a stated intention rather than by whatever the first parameters produced.

M1 is the playable foundation. M1.E is the milestone that makes the foundation legible and defensible. It is deliberately not a milestone that adds another economic mechanism.

## Why this and not another goal

| Candidate | Why not now |
|---|---|
| Strategic reserves, warehouses | Purchases in kind are worth +0.7 points of employment at best and lose to cash (TEON-0157). A destination for purchased goods is a need only if a decision depends on it; none does yet. |
| Infrastructure and investment | The goods that would feed it (stone, ore, iron, tools) have no consumer today: 4 of 12 goods and about 30% of installed capacity are idle by construction. Investment is the missing demand for them, but a new capital model is a large, owner-gated design. |
| Trade | The only structural answer to the grain endowment gap (below), but the largest item; a separate milestone. |
| Economic AI, richer public policy | Both need a readable economy first; an AI tuned on indicators that do not mean what they say learns the wrong thing. |
| Price history, economic events | Useful, but they present numbers whose definition is the open problem. They belong after the definitions are fixed. |

## Findings that decide the scope

1. The indicators mislead before the model does. "Capacity utilisation 18%" counts the capacity of goods nobody can demand; "needs 72%" is an unweighted mean in which a saturated cheap good offsets a missing staple; "employment 35.6%" is one number for employed share of the workforce.
2. Grain is the binding raw good. In 81% of generated countries the grain capacity is below what the full basket requires (median 0.66 of requirement, p10 0.23); fish 17%, wood 8%, wool 7%. Doubling raw capacity does not raise needs (money binds first), halving it lowers them (capacity binds next). The guarantee rule adds presence, not viability.
3. Processors have no margin at the prevailing price ratio (wage floor of a quarter of gross value), households split their budget equally across goods and never reallocate the remainder. Each is a calibration or modelling choice that decides whether the economy can reach full needs at all.

## Scope

### E1. Honest indicators (no model change)

- Replace the single employment figure with the nine definitions in `TEON-0158_REPORT.md` section B.3 in the economy view and the Economy tab: employed share of workforce, active share, utilisation of demandable capacity, labour demand (targets), unfilled labour demand, unemployment, idle capacity, output per worker, output per active worker.
- Staple fill (grain and bread) and value-weighted fill next to the unweighted mean, each labelled with what it measures.
- A per-good strip: price against base, supply, demand, why short (capacity, input, budget).
- Structural labour demand (labour-days a full basket needs, per person) shown against the workforce: the player's answer to "could this country ever feed itself".

### E2. Calibration by stated intention (owner decisions required)

- The owner states the intended ratio of labour a full basket needs to the workforce (today 0.52) and the intended staple endowment ratio. TEON-0038-D becomes that decision.
- Parameters are then moved to meet the intention, one at a time, each as a paired 100-seed experiment with the result recorded. No parameter moves to hit an outcome percentage.
- Ruleset version bump with the documented hash change; save format unchanged unless the command set changes.

### E3. Staple viability in world generation (owner decision required)

- Replace presence with a minimum capacity ratio for the staple chain at the start population (grain, fish), with a cap on how many provinces may be altered, so geography keeps its variance and some countries are still hard.
- Terrain-aware placement (today 14% of guaranteed deposits land on terrain the generator itself says cannot hold the good).
- Validator and generator share one definition.

### E4. Three notifications and a budget view (TEON-0039-W)

Hoarding warning, staple shortage, treasury running out. Only what E1 can explain.

## Tasks

| Task | Depends on | Ticket |
|---|---|---|
| Indicator definitions in Sim and API, with tests that tie each to a ledger or state quantity | none | new (see report section F) |
| Economy tab and economy view changes, Godot smoke extended | indicator definitions | TEON-0019-W |
| Calibration experiment protocol and recorded runs | owner decision 1 | TEON-0032-H, TEON-0038-D |
| Viability rule in generator and validator, tests over 100 seeds x 4 countries | owner decision 2, TEON-0045-H merged | TEON-0035-W |
| Notifications and budget view | indicators | TEON-0039-W |
| Independent acceptance of M1.C2 to C4 | owner | TEON-0010, 0011, 0012 |

## Dependencies

PR #18, then #21 (carries #19 and #20), then #22, then #23 must be integrated first. The indicator work can start on the #22 line without waiting, because it does not change simulation state.

## Risks

- Calibrating to a stated intention can still be gamed by choosing the intention after seeing results. Mitigation: the intention is written and approved before the first calibration run, in the ticket.
- Changing the margin or budget rules changes every world's trajectory and state hash. Mitigation: one ruleset version bump, one documented hash change, no silent mixing with generator changes.
- Viability rules can flatten geography. Mitigation: a cap on altered provinces and a diversity test (share of countries whose staple endowment is within a tolerance of the original).
- Scope creep towards reserves or infrastructure. Mitigation: the out-of-scope list below is part of the acceptance criteria.

## Acceptance criteria

1. Every number the player sees in the Economy tab has a one-line definition in the UI and a test tying it to ledger or state.
2. A player can find, in at most two screens, why the most-short need is short, and the answer is one of: capacity, inputs, or budget.
3. The calibration intention is recorded and approved before the first calibration run, and every parameter change after it has a paired 100-seed result in the repository.
4. 100 seeds x 20 years x 4 countries: zero ledger violations, zero mint drift, no country below 10% of starting population; the share below 50% is reported, not targeted.
5. The generator's viability rule is deterministic, validated by the same code that generates, and tested over at least 20 000 seeds for 2 to 8 countries.
6. Godot 4.7.2 UI smoke covers the changed tabs; screenshots are attached only if a GL context exists.

## Explicitly out of scope

Strategic reserves, state warehouses, infrastructure, investment, trade, profit tax, bankruptcy, economic AI, price-history charts, economic events, new government purchase features, any change to ownership defaults without a decision.
