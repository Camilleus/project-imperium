# TEON ticket management

The canonical work inventory for **The Eons of Nations** is
[`ticket-registry.json`](ticket-registry.json). Project Imperium remains the
internal technical codename.

The registry is the source of truth for epics, features, tasks, dependencies,
status, scope and evidence. `TICKETS.md` is a generated dashboard; edit the
registry and regenerate it rather than editing the dashboard. The JSON Schema
documents the record shape, while `tools/project_management/tickets.py`
enforces cross-record rules such as dependency integrity, lifecycle metadata
and hierarchy.

## Commands

From the repository root (Python 3.12, standard library only):

```sh
T="python tools/project_management/tickets.py"
$T validate                 # JSON Schema + lifecycle/graph rules (offline)
$T validate --check-github  # also compare PR heads and merges with GitHub (needs gh)
$T list --available         # READY tickets whose required tickets are all DONE
$T list --status IN_REVIEW --feature M1.C5 --priority P1 --assignee <actor>
$T show TEON-0030-LW        # scope, dependencies, claimability, revision
$T create --title ... --feature ... --category W --objective ... --scope ... --acceptance ... --actor <actor>
$T claim <ID> --actor <a> --mode agent --branch <b> --worktree <path> --expected-revision <N>
$T note <ID> --actor <a> --text "progress" --expected-revision <N>
$T transition <ID> --to IN_REVIEW --actor <a> --reason ... --pr-url <url> --head-sha <sha> --expected-revision <N> [--verify-github]
$T transition <ID> --to DONE --actor <reviewer> --reason ... --pr-url <url> --merged-sha <sha> \
   --summary ... --evidence ... --expected-revision <N> --verify-github
$T next-id --category W
$T render [--check]
python -m unittest discover -s tools/project_management -t . -p "test_*.py"
```

`--expected-revision` is the ticket's revision as printed by `show` (its number
of history events). It is mandatory for every mutation of an existing ticket.

## Agent workflow

1. **Discover** — `list --available`, then `show <ID>`: confirm scope, acceptance
   criteria, `claimable: yes` and note the `revision`.
2. **Isolate** — `git fetch origin && git worktree add ../<name> -b work/<ID> origin/main`.
3. **Claim** — inside that worktree run `claim ... --expected-revision <N> --upstream-ref origin/main`.
   `claim` verifies the worktree exists and is on the named branch, that every
   `requires` prerequisite is DONE, that the revision is current, and (with
   `--upstream-ref`) that the canonical branch agrees. **Land the claim on
   `main` (small PR or steward commit) before doing real work**; only then is
   it authoritative.
4. **Work and report** — `note` records progress without changing status.
5. **Submit** — open a PR whose title/body references the ticket, then
   `transition --to IN_REVIEW --pr-url ... --head-sha ... [--verify-github]`.
6. **Accept** — a different actor reviews. `transition --to DONE` requires the
   merged PR URL, the real merge SHA, a summary and evidence. Add
   `--verify-github` so the tool checks the PR is MERGED with that merge commit.
   Without it the evidence is recorded as `STRUCTURAL` (well-formed, not
   independently checked). With it: `GITHUB_VERIFIED`, with verifier and date.
   The implementer accepting their own work needs `--self-accept`, which is
   recorded in the evidence.

## Concurrency guarantees (and their limits)

- **Within one checkout**: every mutation holds an exclusive lock file
  (`ticket-registry.json.lock`, never committed), re-reads and re-validates the
  registry, applies the change, checks the file digest has not changed, and
  writes atomically. Two simultaneous claims: exactly one succeeds, the rest
  exit 3 with a stale-state error. A held lock times out (10 s) and fails
  without writing; a crashed run can leave a lock file to delete by hand.
- **Across worktrees/clones**: Git is not a distributed transaction. Two
  agents on different branches can both claim locally; the conflict surfaces at
  merge (the registry JSON conflicts, or `validate` rejects a duplicated
  execution/history). `claim --upstream-ref origin/main` narrows the window by
  refusing when the canonical branch already disagrees. The first claim merged
  to `main` wins; the other agent must stop and pick another ticket.
- **ID allocation** (`next-id`, `create`) is collision-free within a checkout;
  parallel branches can still pick the same number, which `validate` reports as
  a duplicate after merge. Renumber the later proposal before it merges.
- **What is and is not enforced**: `validate`/`render` take no lock. CI runs only
  the offline `validate`; it cannot tell a real merge SHA from a well-formed
  invented one, and a hand-written `GITHUB_VERIFIED` block passes offline.
  Editing the JSON by hand bypasses every guard. Always close tickets with
  `transition --to DONE --verify-github`, and run `validate --check-github`
  before merging registry changes. After `create`/`transition`, run `render`.
  The ticket tests run only on the ubuntu `ticket-registry` job; behaviour of
  the lock on Windows is not CI-verified.
- **Self-referential PR head**: a registry entry cannot contain the head SHA of
  the very commit that records it. `validate --check-github` flags any
  IN_REVIEW SHA that differs from the live PR head; stewards run it before
  merge rather than in CI.

## Identity and numbering

Task IDs have the form `TEON-NNNN-X`, where `NNNN` is a repository-wide
zero-padded sequence of at least four digits that grows without bound
(`TEON-9999-W` is followed by `TEON-10000-W`) and `X` is one taxonomy code. Codes are immutable labels,
not workflow states. Epic and feature IDs are stable domain identifiers and
do not consume task numbers.

`next-id` reports the next candidate; it does not reserve it. A number becomes
allocated only when the task record is committed to the canonical registry.
The registry steward serializes new-ID assignment against the current target
branch. Do not copy an unmerged ID into another ticket. If parallel proposals
collide, retain the first integrated ID and re-number the other proposal
before it merges. IDs are never deleted or reused; cancelled work remains in
the registry.

## Existing project work

This initial inventory was migrated from the tracked M0/M1 plans, architecture
decisions and merged/open PRs. `createdOn: null` means the original ticket
creation date is unknown; `recordedOn` is the migration date, not a claim about
when the work began. An open PR is `IN_REVIEW`, not `DONE`, even when its checks
are green. Only work merged into the canonical branch is marked `DONE`.

The current accepted execution plan is
[`M1_IMPLEMENTATION_PLAN.md`](../implementation/M1_IMPLEMENTATION_PLAN.md),
with economic detail in
[`M1_C_IMPLEMENTATION_PLAN.md`](../implementation/M1_C_IMPLEMENTATION_PLAN.md).
The older milestone descriptions in `ROADMAP.md` are explicitly superseded
until the M1.H re-baseline. Deferred work is represented with an explicit
trigger and must not be treated as approved for immediate implementation.

## Agent-neutral operating contract

Tickets describe outcomes and repository evidence, not a particular assistant
or runtime. Any contributor can inspect or implement a ticket. `execution`
metadata is optional until work is claimed and records the accountable actor,
mode, branch and isolated worktree; it does not grant authorization or modify
simulation state.

See [`TICKET_GOVERNANCE.md`](TICKET_GOVERNANCE.md) for lifecycle, claim, loop,
completion and review rules, and [`MIGRATION.md`](MIGRATION.md) for inventory
scope and known limits.
