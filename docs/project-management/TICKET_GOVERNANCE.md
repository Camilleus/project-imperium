# Ticket governance

## Hierarchy and scope

Use **Epic → Feature → Task**. Epics are outcome areas; features group a
coherent capability or milestone slice; tasks are the smallest independently
reviewable units. Tasks belong to exactly one feature. A task may have several
prerequisites, but dependencies never replace its hierarchy.

Every task states an objective, bounded scope, explicit exclusions and
verifiable acceptance criteria. Split a task when it requires unrelated
reviews, has independently useful outcomes, or cannot be claimed safely as one
unit. Do not create a ticket for each commit, test case, or trivial edit.

## Taxonomy

The final ID code classifies the primary work outcome:

| Code | Meaning |
|---|---|
| `W` | Product or simulation implementation |
| `LW` | Developer workflow, repository tooling or ticket-system work |
| `R` | Research or evidence gathering |
| `LR` | Technical planning or documentation |
| `H` | Hardening, reliability or acceptance validation |
| `M` | Maintenance or technical-debt remediation |
| `S` | Integration, release or migration |
| `D` | Product identity, rules/content design or narrative direction |
| `T` | Test infrastructure or test-only work |
| `A` | Architecture boundary or contract |
| `F` | Visual, audio or authored asset work |
| `P` | Build, platform or deployment work |

Choose one code for the ticket's dominant deliverable. Do not change an ID
because its implementation approach changes; create a successor ticket if the
outcome materially changes.

## Lifecycle

`OPEN → READY → IN_PROGRESS → IN_REVIEW → DONE`

- `OPEN`: recorded but not yet eligible for an execution claim.
- `READY`: scope and acceptance are actionable; required tickets are `DONE`.
- `IN_PROGRESS`: one accountable actor has claimed it on an isolated branch
  and worktree.
- `IN_REVIEW`: implementation/evidence is available for review, normally by a
  PR. CI being green does not equal merge.
- `DONE`: acceptance evidence is recorded and the change is integrated into
  the target branch.
- `BLOCKED`: execution cannot proceed; include a concrete reason and link to
  the blocker. This does not mean merely “scheduled later”.
- `CANCELLED`: intentionally abandoned with a reason; retain the record and ID.

Transitions that are not on the lifecycle path are allowed only to recover
from a documented block, return work for changes, or reopen previously closed
work. Preserve the prior history; never erase completion evidence on reopen.
The validator rejects a history whose last event differs from the current
status.

`readiness` is separate from lifecycle: `SPECIFIED` means acceptance is
actionable, `NEEDS_DEFINITION` means a decision or breakdown is missing, and
`DEFERRED` means an explicit trigger has not occurred. Do not use `BLOCKED` for
trigger-based future work.

## Dependencies and ordering

`requires` means the referenced task must be `DONE` before the dependent task
can become `READY`. `related` is informational and does not gate readiness.
Dependencies must point to existing task IDs, be acyclic, and describe real
technical or acceptance prerequisites. Do not infer a dependency from
chronological order or a shared milestone.

The active economic chain is C0 → C1 → C2 → C3 → C4 → C5/C6 → C7, with C6
requiring both C4 and C5. C2/C3/C4 map to PRs #10/#11/#12 and are stacked.
The first TaxPolicyAI (PR #13) requires the merged C0 controller/snapshot
contract, not the C1 ledger or the entire economic chain. Product canon (PR #14) has no simulation dependency;
its current changed paths do not overlap #13's paths, but review the AI
proposal's product-name references against the canon. Recheck branch freshness
and rerun required checks after any base update. The separate integration
ticket records this sequence and exact-SHA evidence.

## Ownership, execution and concurrent agents

One actor owns a task at a time. Before starting:

1. Re-read the ticket and its dependencies/evidence.
2. Verify its current status and branch base.
3. Claim it with actor, execution mode, branch and isolated worktree.
4. Keep changes inside stated scope; record actual commands, test results,
   failures, and changed files in the PR or ticket evidence.
5. On handoff, update status and execution metadata; never leave an ambiguous
   active claim.

An agent loop must name exactly one ticket and its acceptance criteria. It may
inspect directly related dependencies, but cannot silently expand scope or
mark adjacent tickets complete. If acceptance is impossible or the task
discovers a new requirement, record the finding and create/link a follow-up.
Use PR review and CI as independent gates; a self-reported success is not
evidence.

## Safe ID allocation

Only the project maintainer acting as registry steward assigns task numbers,
serially against the latest target branch. Contributors request a ticket
without inventing a permanent number; the steward runs `next-id`, adds the
record and submits it for review.
The ID is not allocated until that registry change is integrated. The validator
rejects duplicate IDs, and a competing PR must rebase/re-number before merge.
Never delete or recycle an ID, including for cancelled work.

## Readiness and completion

Before `READY`, verify:

- one clear outcome, bounded scope and exclusions;
- measurable acceptance criteria;
- dependencies exist and are complete;
- required product/architecture decisions are recorded;
- affected layers and test/CI gates are identified.

Before `IN_REVIEW`, record the PR URL and exact head SHA, test commands and
results, plus any unavailable checks as `UNKNOWN` or `NOT_RUN`. Before `DONE`,
verify the PR is merged and store its merge commit SHA and evidence. For
documentation-only work, validate links and claims where practical. Do not
claim cross-platform, security, determinism or performance success from a
build-only result.

## Simulation and architecture guardrails

- Simulation mutation remains in `Imperium.Sim` through validated commands
  applied by the authoritative host; AI decisions are not simulation
  mutations. Replay consumes the command log and must not invoke AI again.
- Keep engine/UI and I/O concerns outside `Imperium.Sim`; preserve the current
  assembly boundaries and deterministic integer/fixed-point rules.
- Ledger work must preserve transfer balance, money conservation, goods
  production/consumption accounting, and non-negative balances/stocks.
- Any work affecting deterministic output must use established probes and
  compare the required operating systems/configurations on the exact tested
  commit.
- Save compatibility, schema, public API and technical identifiers are
  explicit scope boundaries. Documentation/product naming does not authorize
  changes to namespaces, assemblies, save formats or simulation behavior.

## Ticket-system changes

The registry is canonical. Edit it, run validation and render the dashboard in
the same change. The schema describes record shape; the validator also checks
cross-record references, lifecycle invariants and requirement-specific rules.
No database, external service, package or agent-specific workflow is required.
