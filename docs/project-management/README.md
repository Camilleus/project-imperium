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

From the repository root:

```sh
python tools/project_management/tickets.py validate
python tools/project_management/tickets.py list
python tools/project_management/tickets.py list --status IN_REVIEW
python tools/project_management/tickets.py next-id --category W
python tools/project_management/tickets.py render
python tools/project_management/tickets.py render --check
python -m unittest tools.project_management.test_tickets
```

The tool uses only the Python standard library (Python 3.12 in CI).

## Identity and numbering

Task IDs have the form `TEON-NNNN-X`, where `NNNN` is a repository-wide
zero-padded sequence and `X` is one taxonomy code. Codes are immutable labels,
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
