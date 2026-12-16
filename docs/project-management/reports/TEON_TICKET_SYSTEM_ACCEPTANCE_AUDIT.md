# TEON Ticket Management System Acceptance Audit

**Audit date:** 2026-12-12
**Audited PR:** #15
**Recommendation:** **REJECT as the project-wide multi-agent source of truth until the P1 findings below are addressed.**

## 1. Scope and verified repository state

The audit was performed in the isolated worktree
`/home/camilleus/projekty/project-imperium-teon-audit`, initially detached at
PR #15 head `5390d71b047d3580ff918900e3ba73a7f8c25d3d`. The report is on a
separate local branch, `audit/teon-ticket-system-acceptance`. No application
code, canonical ticket, PR, or `main` branch was modified. Functional,
concurrency, and performance fixtures were temporary.

At audit time:

| Ref | State | Base | Exact head | Current checks |
|---|---|---|---|---|
| #10 | OPEN | `main` | `13bcda151e0814d4a9f24dfce39f7c91e2f9e4d0` | Completed successfully |
| #11 | OPEN | #10 branch | `ad4572278a39c1107548eca6c9787701459ca493` | Completed successfully |
| #12 | OPEN | #11 branch | `f912072013d8385aa9e7b9d27e87f13e2324b706` | Completed successfully |
| #13 | OPEN | `main` | `2274eeb24aa7921ff4137b10644054601ea07d51` | Completed successfully |
| #14 | OPEN | `main` | `78be16dd62d1420de3aab62843d3561d4442ab80` | Completed successfully |
| #15 | OPEN | `main` | `5390d71b047d3580ff918900e3ba73a7f8c25d3d` | Completed successfully |

`main` was `cced26eeac49928afdbf429a9d6df09cbd6ce4df`, also the merge commit
recorded for PR #9. Branch protection required Ubuntu, Windows, macOS, and
cross-platform probe-compare checks. The current PR check rollups were
associated with the exact heads above; PR #15 also had successful
`ticket-registry` and GitGuardian checks.

PR #15 changes 12 files: the CI workflow, project-management docs and
registry/schema/template, and the Python package/CLI/tests. Those changed
files were inspected. The CI change is additive. The combined integration
workflow referenced by the migration report, run `49001150930`, completed
successfully on exact SHA
`6efb187efd56a27f509e97517a79e85df43b4bda`; it is a candidate tree, not
`main`, and its lack of an exact-SHA security scan is explicitly documented.

## 2. Acceptance criteria and results

| Criterion | Result | Evidence |
|---|---|---|
| Existing registry is valid and dashboard is current | PASS | `validate` reports 29 tasks, 27 features, 4 epics; `render --check` passes. |
| Available CLI commands work on the canonical registry | PARTIAL PASS | `validate`, `list`, `next-id`, `render --check`, and `render` passed. `claim` and `transition` were exercised on temporary fixtures. |
| Creation and requested filters are supported | FAIL | No `create` or `show` command. Ticket addition is manual. `list` supports only `--status`, `--feature`, and `--priority`; there are no milestone, classification, or assignee fields/filters. |
| Invalid ticket and graph data are rejected | PARTIAL PASS | Duplicate ID, invalid category/status, missing feature/dependency, dependency cycle, and invalid lifecycle transition were rejected. JSON Schema-only violations were accepted; see P1-4. |
| Cancelled and superseded tickets are handled | PARTIAL PASS | A `CANCELLED` transition with reason was accepted, retained in history, and listable. There is no `SUPERSEDED` state or relation; the CLI rejects it. |
| Dashboard generation is correct and deterministic | PASS | `render --check` passed; `render` completed; unit tests confirm repeat rendering equality. |
| Concurrent claims and transitions preserve exclusive ownership/history | FAIL | Two synchronized operations both returned success; last write won. See P1-1. |
| 10,000 tickets are representable | FAIL | The four-digit ID pattern and allocator stop at 9,999. See P1-2. |
| Long valid dependency chains validate reliably | FAIL | A 1,000-task acyclic reverse-ordered chain raised `RecursionError`. See P1-3. |
| Completion evidence proves integration | FAIL | A synthetic zero SHA and `.invalid` evidence URL were accepted for `DONE`. See P1-5. |
| Historical and current inventory is accurate | PARTIAL PASS | PRs #1–#14 and their ticket SHA references match live GitHub state. The PR #15 reference is stale; see P2-1. |

### Commands run

From the audit worktree:

```sh
python -m unittest tools.project_management.test_tickets
python tools/project_management/tickets.py validate
python tools/project_management/tickets.py render --check
python tools/project_management/tickets.py list --status IN_REVIEW
python tools/project_management/tickets.py list --priority P1
python tools/project_management/tickets.py list --feature M1.C2
python tools/project_management/tickets.py next-id --category W
python tools/project_management/tickets.py render
```

The unit suite passed: **8 tests, 0 failures**. The audit environment was
Python 3.12.3 on Linux x86_64. The CLI fixture driver copied the CLI and
project-management files into a temporary directory, then invoked the same
CLI entry point against a temporary copy of the real registry. No fixture
changed canonical tickets.

GitHub evidence was queried with:

```sh
gh pr view <number> --json number,state,baseRefName,headRefName,headRefOid
gh api repos/Camilleus/project-imperium/commits/<exact-head-sha>/check-runs
gh api repos/Camilleus/project-imperium/actions/runs/49003428568
gh api repos/Camilleus/project-imperium/actions/runs/49001150930
gh api repos/Camilleus/project-imperium/branches/main/protection/required_status_checks
```

For the PR #1–#15 ticket references, each linked PR was queried with
`gh pr view <number> --json state,headRefOid,mergeCommit` and its returned
merge SHA (merged PRs) or head SHA (open PRs) was compared with the registry.

Verified temporary fixture outcomes:

- A manually appended valid `TEON-0030-W` record validated; `next-id` then
  proposed `TEON-0031-W`. There is no CLI ticket-creation command.
- Duplicate ID, invalid classification/status, missing parent, missing
  dependency, dependency cycle, and invalid lifecycle history each caused
  `validate` to exit nonzero.
- `transition TEON-0030-W --to CANCELLED --actor steward --reason
  "duplicate requirement; keep history"` succeeded on a synthetic OPEN
  ticket; `validate` and `list --status CANCELLED` then passed.
- `transition ... --to SUPERSEDED` was rejected by argparse.
- `list --milestone`, `list --classification`, and `list --assignee` were
  each rejected as unknown options.
- A `DONE` transition with `--merged-sha 0000000000000000000000000000000000000000`
  and evidence `https://example.invalid/not-a-real-merge` returned success.
  Those values were synthetic test data, not historical project evidence.
- The standard `validate` command accepted both a root-level unexpected
  property and `outOfScope` set to a string, although the schema disallows
  those shapes.

## 3. Concurrency and ownership safety

`write_atomic()` writes a temporary file and uses `os.replace()`. This
prevents partially written JSON; it does not lock the registry, compare the
read version before writing, or serialize concurrent updates.

Reproduction used two threads synchronized after each had read the same
temporary registry snapshot:

| Operation | Return codes | Final state |
|---|---|---|
| Two `next-id --category W` calls | `0`, `0` | Both printed `TEON-0030-W`. This is consistent with the documented advisory-only allocator. |
| Two claims of the same READY ticket | `0`, `0` | Both reported “Claimed”; only the last writer's actor remained in `execution`. |
| Two OPEN → BLOCKED transitions with different actors/reasons | `0`, `0` | Both reported success; only one blocker/reason event remained in the final history. |

An actual temporary Git repository with two branches claiming the same ticket
produced `CONFLICT (content): Merge conflict in ticket-registry.json` on
`git merge --no-edit agent-a` (`UU ticket-registry.json`). Thus normal Git
merging detects this particular overlapping change; it does not stop both
agents' local commands from reporting a successful claim, nor prevent a
manual conflict resolution from selecting one claim without preserving the
other. Worktree paths and branches are stored as strings but are not created
or verified by `claim`.

The documentation says one actor owns a task at a time, but the CLI cannot
guarantee that invariant. The only documented serialized process is ID
allocation. Branch-local ticket updates are not authoritative until merged,
so two agents can act on stale registry copies.

## 4. Auditability and workflow usability

Positive evidence:

- Lifecycle events record actor, reason, date, and free-form evidence.
- `claim` stores actor, mode, branch, and worktree.
- `IN_REVIEW` records a PR URL and 40-character head SHA.
- `DONE` records a merge SHA and completion summary; reopening does not erase
  the old history/evidence.
- The migration explicitly marks unknown creation dates and historical owners
  as unknown rather than inventing them.
- Live PR merge SHAs for #1–#9 match the registry. PR head SHAs for #10–#14
  also match the live open PR heads.

Limitations:

- Dates are only `YYYY-MM-DD`; the system cannot establish the time/order of
  same-day events except by array order/Git history.
- Evidence and commit strings are user-supplied. The CLI does not verify that
  a commit exists, is on the target branch, or corresponds to a merged PR.
- There is no command to inspect one ticket, create one, append progress, or
  add evidence without a lifecycle transition. PR linkage is not enforced.
- Handoff can be represented as IN_PROGRESS → READY, followed by another
  claim, but there is no dedicated release/handoff command.
- Manual editing is required for ticket creation and for data not exposed by
  the CLI; those edits must be followed by `validate` and `render`.

### Operational workflow currently possible

The documented commands cover discovery and lifecycle changes, but isolation
and PR creation remain manual. A safe sequence must use the current target
branch and prevent work from starting until the claim is authoritative:

```sh
python tools/project_management/tickets.py list --status READY
# Inspect the selected record and dependencies in ticket-registry.json.
git fetch origin main
git worktree add ../project-imperium-TEON-0030 \
  -b work/TEON-0030 origin/main
cd ../project-imperium-TEON-0030
python tools/project_management/tickets.py claim TEON-0030-W \
  --actor <actor> --mode agent --branch work/TEON-0030 \
  --worktree "$PWD"
# Submit/merge the registry claim through the serialized steward workflow
# before beginning implementation; the CLI does not enforce this step.
# Implement, run tests, and submit a PR whose title/body references TEON-0030.
python tools/project_management/tickets.py transition TEON-0030-W \
  --to IN_REVIEW --actor <actor> --reason "PR submitted" \
  --pr-url <PR_URL> --head-sha <40-character-head-SHA> \
  --evidence "<test command and result>"
# After independent review and verified integration:
python tools/project_management/tickets.py transition TEON-0030-W \
  --to DONE --actor <reviewer> --reason "Accepted and merged" \
  --merged-sha <40-character-merge-SHA> --summary "<summary>" \
  --evidence "<merge/acceptance evidence>"
python tools/project_management/tickets.py validate
python tools/project_management/tickets.py render
```

This sequence is not safe without the explicitly noted serialized registry
claim step. The current CLI does not create the worktree, check branch
freshness, verify PR linkage, or prove that the claimed merge SHA is integrated.

## 5. Scalability measurements

Synthetic registries were generated in temporary storage with a valid task
shape, contiguous IDs, and one synthetic feature per ticket to stress the
dashboard's feature/task grouping. Timings are single-run wall-clock
measurements on the environment above. Validation operated on the generated
registry object; list and ID allocation loaded its serialized file. Dashboard
timing called `render_dashboard()` directly.
`tracemalloc` reports peak additional Python allocations during that call,
not total process RSS.

| Tickets | Features | Validation (s) / errors | Validation peak (MiB) | Filtered list (s) | `next-id` (s/result) | Dashboard (s) | Dashboard peak (MiB) |
|---:|---:|---:|---:|---:|---|---:|---:|
| 100 | 127 | 0.0138 / 0 | 0.05 | 0.0013 | 0.0015 / `TEON-0101-W` | 0.0025 | 0.04 |
| 1,000 | 1,027 | 0.1291 / 0 | 0.36 | 0.0080 | 0.0127 / `TEON-1001-W` | 0.0542 | 0.42 |
| 5,000 | 5,027 | 0.6070 / 0 | 2.76 | 0.0404 | 0.0555 / `TEON-5001-W` | 0.9985 | 2.06 |
| 9,999 | 10,026 | 1.2599 / 0 | 4.90 | 0.1156 | 0.1377 / exhausted (exit 1) | 4.3065 | 4.14 |
| 10,000 | — | 0.0578 / invalid ID | — | Not run on a valid registry | Not representable | Not run on a valid registry | — |

At 10,000 records, `TEON-10000-W` fails the `TEON-NNNN-X` pattern. At 9,999,
the next candidate is rejected as exhausted. Therefore, a valid 10,000-ticket
registry cannot be produced under the current ID contract. Validation also
uses recursive dependency-cycle traversal: a valid, acyclic, reverse-ordered
1,000-ticket dependency chain raised `RecursionError: maximum recursion depth
exceeded`. Dashboard generation scans all tasks once per feature, giving
approximately O(features × tasks) work; the stress fixture took 4.3065 seconds
at 9,999 tickets/features.

## 6. Roadmap and inventory accuracy

The registry contains 29 sequential task IDs, 27 features, and 4 epics.
`validate` reports no errors. The recorded status model is broadly consistent
with current repository evidence:

- TEON-0001 through TEON-0009 are DONE; each recorded PR #1–#9 merge SHA was
  compared with GitHub and matched.
- TEON-0010 through TEON-0014 are IN_REVIEW and their PR #10–#14 head SHAs
  match current GitHub heads.
- TEON-0023 is the PR #15 ticket and is IN_REVIEW, but its stored head SHA is
  stale.
- TEON-0024 tracks integration of #10–#14 and remains OPEN; the combined
  candidate is correctly distinguished from `main`.
- TEON-0025 through TEON-0028 are explicitly DEFERRED with triggers.
- TEON-0029-M correctly identifies the root README's stale M0/M1 status:
  README says M0 is in progress and M1 planned, while the accepted M1 plan
  records M1.A/M1.B and C0/C1 as completed and work is already in C2–C4 PRs.
  The ticket appropriately remains OPEN pending integration.
- PR #13's ticket depends on merged C0 (TEON-0007), not on the C1–C4 economy
  chain. PR #13's current scope is host-side AI observation/decision and
  `ControllerCommand`; its description explicitly keeps policy outside
  simulation mutation and replay consumes the command log without rerunning
  AI. This matches the architecture boundary.
- PR #14 is open, documentation-only, and independent. Its scope establishes
  **The Eons of Nations** as the product name while retaining Project
  Imperium as the codename; no simulation/schema/save changes are in its
  changed paths.
- The C2 → C3 → C4 ticket dependencies match stacked PR bases #10 → #11 →
  #12. C5, C6, and C7 dependencies match the accepted economic plan.

Inventory modeling issue: TEON-0019 (M1.E map and inspection views) requires
TEON-0017 (C7), while the accepted M1 plan says M1.E can start after M1.A+B
and can work against a canned snapshot fixture. Because TEON-0019 bundles map
and economy-view work, the C7 dependency may unnecessarily block independent
map/inspection work; split the outcomes or justify the stronger prerequisite.

## 7. Findings and required fixes

### P0 — Critical

None assigned. Concurrent registry updates are serious, but normal Git merges
do surface same-ticket overlapping edits as conflicts; no irreversible
canonical data loss was demonstrated on `main`.

### P1 — Required before acceptance

1. **Concurrent claims/transitions are last-write-wins.** Both competing
   operations can report success, and one actor/reason/history update
   disappears. `os.replace()` is atomic, not transactional. Define and enforce
   one serialized claim/update path. For a Git workflow, the simplest viable
   policy is a steward-owned reservation change merged to the protected
   target before work starts, with stale-base/state review before subsequent
   ticket updates. The current “one actor at a time” wording must not imply
   the CLI enforces it.
2. **The requested 10,000-ticket scale is impossible.** The four-digit pattern
   and hard-coded `candidate > 9999` cap stop at 9,999. Extend the ID format
   and every validator/schema consumer before claiming 10,000-ticket support.
3. **Dependency validation crashes on a valid deep graph.** Replace recursive
   cycle traversal with an iterative algorithm and add a long-chain test.
4. **The declared JSON Schema is not applied.** The validator checks only the
   schema's `$schema` string plus selected custom rules. It accepts both an
   unknown root property and an `outOfScope` string even though the schema
   forbids them. Enforce the schema or make the custom validator cover the
   complete schema contract.
5. **`DONE` does not prove integration.** A synthetic 40-character zero SHA
   and fake evidence URL were accepted. Before marking DONE, require an
   independently verified merged PR/commit and ensure that evidence is
   retained; format validation alone is insufficient.

### P2 — Important usability, auditability, or maintainability

1. **PR #15 evidence is stale in the canonical registry.** TEON-0023 records
   head `0061d04f15527c1803aa3d36fa9ae0f81a020b74`; current open PR #15 is
   `5390d71b047d3580ff918900e3ba73a7f8c25d3d`. Update the link/head and
   preserve the previous value as history if the registry is amended.
2. **Requested discovery/filtering is incomplete.** No create/show command,
   milestone/classification/assignee field or filter, or superseded lifecycle
   relationship exists. Add only the fields/commands required by the agreed
   operating model; otherwise document the manual equivalents.
3. **History time precision is one day.** `at` is populated from
   `date.today()`. Use a timezone-aware timestamp if ordering/audit timing is
   required.
4. **Dashboard grouping is quadratic in tickets/features.** At 9,999 of each,
   rendering took 4.3065 seconds. Group tasks by feature in one pass if larger
   registries are expected.
5. **M1.E is potentially over-constrained by C7.** Review TEON-0019 against
   the accepted plan and split independent map/inspection work if appropriate.

## 8. Final recommendation

**REJECT** as the official project-wide source of truth for concurrent agents
and a 10,000-ticket lifetime. The registry is useful as a manually stewarded
inventory and its current status/evidence is mostly accurate, but it does not
currently enforce exclusive ownership, cannot represent the requested ticket
count, can crash on a valid dependency graph, and can accept schema-invalid or
unmerged “completed” data. Do not rely on the CLI alone to coordinate claims
or close work until P1 findings are resolved and the focused cases above are
added to CI.
