# Ticket inventory migration

## Evidence sources

The initial registry was built from the accepted M1 plan, M1.C implementation
plan, tracked architecture decisions and implementation reports, the current
merged/open PR state, and the exact-SHA integration CI evidence documented in
the project history. GitHub issue enumeration returned no existing issues, so
the registry does not fabricate issue numbers or historical assignees.

Merged PRs are represented as `DONE` with their merge commit SHA. PRs #10–#14
remain `IN_REVIEW` with their current head SHAs and green recorded checks; the
combined integration candidate `6efb187efd56a27f509e97517a79e85df43b4bda`
passed run
[49001150930](https://github.com/Camilleus/project-imperium/actions/runs/49001150930),
but is not merged into `main`. That distinction is intentional. The combined
workflow did not run a security scanner on that exact candidate SHA; GitGuardian
checks were green on the individual PR heads, which is not the same evidence.

## Included scope

- M0 foundation and verification, M1.0/A/B, C0/C1, the open C2/C3/C4 work,
  initial AI controller and product canon.
- Remaining accepted M1.C5–C7 and M1.D–H outcomes, including the save/load,
  client and end-to-end gates.
- A separate PR integration action and a ticket for this ticket-management
  system.
- Only explicit post-M1 triggers from the accepted plans/ADRs: data pipeline,
  authoritative-host networking, expansion-specific work and conditional 3D
  validation.

The old stage/M2–M4 material in `docs/ROADMAP.md` is superseded by the current
M1 implementation plan. It is not expanded into speculative implementation
tickets. M1.H includes the required roadmap re-baseline; future work should be
decomposed from that approved re-baseline.

## Limits and unknowns

- Original ticket creation dates, historical owners and per-commit work
  breakdowns were not available. They remain unknown rather than being
  reconstructed from commit timestamps.
- The integrated CI candidate validates a combined tree, but does not merge
  the five open PRs or change their state.
- No security scan result is claimed for the exact combined candidate SHA.
- The registry does not treat the combined integration commit as the current
  `main` baseline.
- Work planned in a document is not reported as implemented unless the current
  merged repository or a verified merged PR demonstrates it.
- Test/architecture acceptance criteria retain the exact plan wording where
  possible; they are not claims that those tests already passed.
