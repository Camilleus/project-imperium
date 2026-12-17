"""Regression tests for the findings of TEON_TICKET_SYSTEM_ACCEPTANCE_AUDIT.md.

Each test asserts the resulting registry state, not just exit codes.
"""

from __future__ import annotations

import contextlib
import copy
import io
import json
import shutil
import tempfile
import threading
import time
import unittest
from pathlib import Path
from unittest import mock

from tools.project_management import tickets
from tools.project_management.tickets import CommandError, load_json, validate_registry

REAL_REGISTRY = load_json(tickets.REGISTRY_PATH)
SCHEMA = load_json(tickets.SCHEMA_PATH)
SHA_A = "a" * 40
SHA_B = "b" * 40


def make_task(number: int, requires: list[int] | None = None, status: str = "OPEN") -> dict:
    ticket_id = f"TEON-{number:04d}-W"
    return {
        "id": ticket_id, "title": f"t{number}", "featureId": "F", "category": "W", "status": status,
        "readiness": "SPECIFIED", "priority": "P2", "objective": "o", "scope": ["s"], "outOfScope": [],
        "acceptanceCriteria": ["a"],
        "dependencies": [
            {"taskId": f"TEON-{n:04d}-W", "relation": "requires", "reason": "r"} for n in requires or []
        ],
        "sources": [], "links": [], "execution": None,
        "history": [{"from": None, "to": status, "at": "2026-01-01", "actor": "x", "reason": "r", "evidence": []}],
        "createdOn": "2026-01-01", "updatedOn": "2026-01-01", "recordedOn": "2026-01-01",
    }


def make_registry(tasks: list[dict]) -> dict:
    registry = copy.deepcopy(REAL_REGISTRY)
    registry["epics"] = [{"id": "EPIC", "title": "e", "objective": "o", "sources": []}]
    registry["features"] = [{"id": "F", "epicId": "EPIC", "title": "f", "objective": "o", "sources": []}]
    registry["tasks"] = tasks
    return registry


class TempRegistry(unittest.TestCase):
    def use_registry(self, registry: dict) -> Path:
        directory = Path(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, directory, True)
        path = directory / "ticket-registry.json"
        path.write_text(json.dumps(registry, indent=2) + "\n", encoding="utf-8")
        for target, value in (("REGISTRY_PATH", path), ("DASHBOARD_PATH", directory / "TICKETS.md")):
            patcher = mock.patch.object(tickets, target, value)
            patcher.start()
            self.addCleanup(patcher.stop)
        return path

    def run_cli(self, *argv: str) -> tuple[int, str]:
        err = io.StringIO()
        with contextlib.redirect_stderr(err), contextlib.redirect_stdout(io.StringIO()):
            code = tickets.main(list(argv))
        return code, err.getvalue()

    def state(self, path: Path) -> dict:
        return json.loads(path.read_text(encoding="utf-8"))


class ConcurrencyRegression(TempRegistry):
    """P1-1: two actors must not both succeed from the same stale state."""

    def test_stale_second_claim_is_rejected_and_first_owner_survives(self) -> None:
        path = self.use_registry(make_registry([make_task(1, status="READY")]))
        first, _ = self.run_cli("claim", "TEON-0001-W", "--actor", "a", "--mode", "agent",
                                "--branch", "b1", "--worktree", "/w1", "--expected-revision", "1",
                                "--skip-worktree-check")
        second, message = self.run_cli("claim", "TEON-0001-W", "--actor", "b", "--mode", "agent",
                                       "--branch", "b2", "--worktree", "/w2", "--expected-revision", "1",
                                       "--skip-worktree-check")
        self.assertEqual(0, first)
        self.assertEqual(tickets.EXIT_CONFLICT, second)
        self.assertIn("stale state", message)
        task = self.state(path)["tasks"][0]
        self.assertEqual("a", task["execution"]["actor"])
        self.assertEqual(2, len(task["history"]))

    def test_simultaneous_claims_have_exactly_one_winner(self) -> None:
        path = self.use_registry(make_registry([make_task(1, status="READY")]))
        barrier = threading.Barrier(8)
        results: list[int] = []

        def attempt(index: int) -> None:
            barrier.wait()
            with contextlib.redirect_stderr(io.StringIO()), contextlib.redirect_stdout(io.StringIO()):
                results.append(tickets.main([
                    "claim", "TEON-0001-W", "--actor", f"agent{index}", "--mode", "agent",
                    "--branch", f"b{index}", "--worktree", f"/w{index}", "--expected-revision", "1",
                    "--skip-worktree-check"]))

        threads = [threading.Thread(target=attempt, args=(i,)) for i in range(8)]
        for thread in threads:
            thread.start()
        for thread in threads:
            thread.join()
        self.assertEqual(1, results.count(0), results)
        self.assertEqual(7, results.count(tickets.EXIT_CONFLICT), results)
        task = self.state(path)["tasks"][0]
        self.assertEqual("IN_PROGRESS", task["status"])
        self.assertEqual(2, len(task["history"]))
        self.assertEqual([], validate_registry(self.state(path), SCHEMA))

    def test_conflicting_transitions_keep_a_single_history_event(self) -> None:
        path = self.use_registry(make_registry([make_task(1)]))
        base = ["transition", "TEON-0001-W", "--to", "BLOCKED", "--expected-revision", "1"]
        first, _ = self.run_cli(*base, "--actor", "a", "--reason", "r1", "--blocker", "first")
        second, _ = self.run_cli(*base, "--actor", "b", "--reason", "r2", "--blocker", "second")
        self.assertEqual((0, tickets.EXIT_CONFLICT), (first, second))
        task = self.state(path)["tasks"][0]
        self.assertEqual("first", task["blockedReason"])
        self.assertEqual(["a"], [e["actor"] for e in task["history"][1:]])

    def test_held_lock_fails_safely_without_writing(self) -> None:
        path = self.use_registry(make_registry([make_task(1, status="READY")]))
        before = path.read_bytes()
        lock = path.with_name(path.name + ".lock")
        lock.write_text("123")
        with mock.patch.object(tickets, "LOCK_TIMEOUT_SECONDS", 0.1):
            code, message = self.run_cli("note", "TEON-0001-W", "--actor", "a", "--text", "x",
                                         "--expected-revision", "1")
        self.assertEqual(tickets.EXIT_CONFLICT, code)
        self.assertIn("lock", message)
        self.assertEqual(before, path.read_bytes())

    def test_external_write_during_operation_is_detected(self) -> None:
        path = self.use_registry(make_registry([make_task(1, status="READY")]))
        original = tickets.validate_registry
        calls = {"count": 0}

        def sneaky(registry, schema):  # type: ignore[no-untyped-def]
            calls["count"] += 1
            if calls["count"] == 2:
                path.write_text(path.read_text() + "\n", encoding="utf-8")
            return original(registry, schema)

        with mock.patch.object(tickets, "validate_registry", sneaky):
            code, message = self.run_cli("note", "TEON-0001-W", "--actor", "a", "--text", "x",
                                         "--expected-revision", "1")
        self.assertEqual(tickets.EXIT_CONFLICT, code)
        self.assertNotIn("notes", self.state(path)["tasks"][0])


class IdentifierRegression(TempRegistry):
    """P1-2: no 9,999 ceiling; four-digit minimum, unlimited growth."""

    def test_ids_above_9999_validate_and_next_id_continues(self) -> None:
        registry = make_registry([make_task(n) for n in (1, 2)])
        registry["tasks"] = [make_task(n) for n in range(1, 10002)]
        self.assertEqual([], validate_registry(registry, SCHEMA))
        path = self.use_registry(registry)
        out = io.StringIO()
        with contextlib.redirect_stdout(out), contextlib.redirect_stderr(io.StringIO()):
            self.assertEqual(0, tickets.main(["next-id", "--category", "W"]))
        self.assertEqual("TEON-10002-W", out.getvalue().strip())
        self.assertEqual("TEON-10001-W", self.state(path)["tasks"][-1]["id"])

    def test_boundary_ids_and_existing_ids_are_preserved(self) -> None:
        self.assertTrue(tickets.ID_PATTERN.fullmatch("TEON-9999-W"))
        self.assertTrue(tickets.ID_PATTERN.fullmatch("TEON-10000-W"))
        self.assertFalse(tickets.ID_PATTERN.fullmatch("TEON-999-W"))
        ids = [task["id"] for task in REAL_REGISTRY["tasks"]]
        self.assertEqual(f"TEON-{len(ids):04d}", ids[-1].rsplit("-", 1)[0])
        self.assertIn("TEON-0001-S", ids)

    def test_create_allocates_next_number(self) -> None:
        path = self.use_registry(make_registry([make_task(1)]))
        code, _ = self.run_cli("create", "--title", "new", "--feature", "F", "--category", "W",
                               "--objective", "o", "--scope", "s", "--acceptance", "a",
                               "--requires", "TEON-0001-W", "--actor", "me")
        self.assertEqual(0, code)
        state = self.state(path)
        self.assertEqual("TEON-0002-W", state["tasks"][1]["id"])
        self.assertEqual("OPEN", state["tasks"][1]["status"])
        self.assertEqual([], validate_registry(state, SCHEMA))


class GraphRegression(unittest.TestCase):
    """P1-3: deep dependency chains validate; cycles and missing references still fail."""

    def test_reverse_ordered_chain_of_10000_validates(self) -> None:
        tasks = [make_task(n, requires=[n + 1] if n < 10000 else []) for n in range(1, 10001)]
        self.assertEqual([], validate_registry(make_registry(tasks), SCHEMA))

    def test_long_cycle_is_still_detected(self) -> None:
        tasks = [make_task(n, requires=[n % 3000 + 1]) for n in range(1, 3001)]
        errors = validate_registry(make_registry(tasks), SCHEMA)
        self.assertTrue(any("dependency cycle" in e for e in errors))

    def test_self_dependency_and_missing_reference_fail(self) -> None:
        errors = validate_registry(make_registry([make_task(1, requires=[1]), make_task(2, requires=[7])]), SCHEMA)
        self.assertTrue(any("dependency cycle includes TEON-0001-W" in e for e in errors))
        self.assertTrue(any("references missing task" in e for e in errors))


class SchemaRegression(unittest.TestCase):
    """P1-4: schema-invalid data must fail the standard validator."""

    def mutate(self, change) -> list[str]:  # type: ignore[no-untyped-def]
        registry = copy.deepcopy(REAL_REGISTRY)
        change(registry)
        return validate_registry(registry, SCHEMA)

    def assertRejected(self, change, fragment: str = "") -> None:  # type: ignore[no-untyped-def]
        errors = self.mutate(change)
        self.assertTrue(errors, "invalid registry was accepted")
        self.assertTrue(any(fragment in e for e in errors), errors)

    def test_root_unexpected_property(self) -> None:
        self.assertRejected(lambda r: r.update(rogue=1), "unexpected property 'rogue'")

    def test_out_of_scope_must_be_array(self) -> None:
        self.assertRejected(lambda r: r["tasks"][0].update(outOfScope="a string"), "outOfScope")

    def test_missing_required_property(self) -> None:
        self.assertRejected(lambda r: r["tasks"][3].pop("objective"), "missing required property 'objective'")

    def test_wrong_types_and_enums(self) -> None:
        self.assertRejected(lambda r: r["tasks"][3].update(title=5), "title")
        self.assertRejected(lambda r: r["tasks"][3].update(priority="P9"), "priority")
        self.assertRejected(lambda r: r["tasks"][3]["history"][0].update(to="DONEISH"), "history[0].to")

    def test_invalid_ids_and_dates(self) -> None:
        self.assertRejected(lambda r: r["tasks"][3].update(id="TEON-12-W"), "id")
        self.assertRejected(lambda r: r["tasks"][3].update(recordedOn="2026-13-45"), "recordedOn")
        self.assertRejected(lambda r: r["tasks"][3].update(createdOn="yesterday"), "createdOn")
        self.assertRejected(lambda r: r["tasks"][3]["history"][0].update(at="12/12/2026"), "at")

    def test_unexpected_nested_property_and_bad_link(self) -> None:
        self.assertRejected(lambda r: r["tasks"][3]["links"][0].update(extra=1), "unexpected property 'extra'")
        self.assertRejected(lambda r: r["tasks"][3]["links"][0].update(sha="xyz"), "sha")

    def test_malformed_structure(self) -> None:
        self.assertEqual(["schema: $: expected type object, got list"], validate_registry([], SCHEMA))
        self.assertRejected(lambda r: r.update(tasks={}), "tasks")
        self.assertRejected(lambda r: r.update(schemaVersion=2), "schemaVersion")
        self.assertRejected(lambda r: r["tasks"].append("not an object"), "tasks[")

    def test_trailing_newline_does_not_satisfy_anchored_pattern(self) -> None:
        self.assertRejected(lambda r: r["tasks"][3].update(id="TEON-0004-W\n"), "id")

    def test_in_review_requires_a_real_github_pr_url(self) -> None:
        task = make_task(1, status="IN_REVIEW")
        task["links"] = [{"label": "PR", "url": "https://evil.io/github.com/pull/", "sha": SHA_A}]
        errors = validate_registry(make_registry([task]), SCHEMA)
        self.assertTrue(any("IN_REVIEW requires a PR link" in e for e in errors))

    def test_unsupported_schema_keyword_is_not_silently_ignored(self) -> None:
        schema = {"$schema": "https://json-schema.org/draft/2020-12/schema", "oneOf": []}
        errors = validate_registry({}, schema)
        self.assertTrue(any("cannot be enforced" in e for e in errors))


class EvidenceRegression(TempRegistry):
    """P1-5: DONE requires structured, non-synthetic evidence."""

    def review_ticket(self) -> Path:
        task = make_task(1, status="IN_REVIEW")
        task["links"] = [{"label": "PR", "url": "https://github.com/o/r/pull/5", "sha": SHA_A}]
        task["execution"] = None
        return self.use_registry(make_registry([task]))

    def done(self, *extra: str) -> tuple[int, str]:
        return self.run_cli("transition", "TEON-0001-W", "--to", "DONE", "--actor", "reviewer",
                            "--reason", "accepted", "--expected-revision", "1", "--summary", "done",
                            "--evidence", "ci run 1", *extra)

    def test_zero_sha_and_placeholder_url_are_rejected(self) -> None:
        path = self.review_ticket()
        before = path.read_bytes()
        code, _ = self.done("--merged-sha", "0" * 40, "--pr-url", "https://github.com/o/r/pull/5")
        self.assertEqual(2, code)
        code, _ = self.done("--merged-sha", SHA_B, "--pr-url", "https://example.invalid/not-a-real-merge")
        self.assertEqual(2, code)
        self.assertEqual(before, path.read_bytes())

    def test_structural_done_is_labelled_structural(self) -> None:
        path = self.review_ticket()
        code, _ = self.done("--merged-sha", SHA_B, "--pr-url", "https://github.com/o/r/pull/5", "--self-accept")
        self.assertEqual(0, code)
        task = self.state(path)["tasks"][0]
        self.assertEqual("DONE", task["status"])
        self.assertEqual("STRUCTURAL", task["completionEvidence"]["level"])
        self.assertNotIn("verifiedBy", task["completionEvidence"])

    def test_github_verification_is_actually_checked(self) -> None:
        path = self.review_ticket()
        wrong = {"state": "MERGED", "mergeCommit": {"oid": SHA_A}}
        with mock.patch.object(tickets, "_gh_pr", return_value=wrong):
            code, message = self.done("--merged-sha", SHA_B, "--pr-url", "https://github.com/o/r/pull/5",
                                      "--self-accept", "--verify-github")
        self.assertEqual(2, code)
        self.assertEqual("IN_REVIEW", self.state(path)["tasks"][0]["status"])
        right = {"state": "MERGED", "mergeCommit": {"oid": SHA_B}}
        with mock.patch.object(tickets, "_gh_pr", return_value=right):
            code, _ = self.done("--merged-sha", SHA_B, "--pr-url", "https://github.com/o/r/pull/5",
                                "--self-accept", "--verify-github")
        self.assertEqual(0, code)
        evidence = self.state(path)["tasks"][0]["completionEvidence"]
        self.assertEqual("GITHUB_VERIFIED", evidence["level"])
        self.assertEqual("reviewer", evidence["verifiedBy"])

    def test_open_pr_cannot_be_verified_as_merged(self) -> None:
        self.review_ticket()
        with mock.patch.object(tickets, "_gh_pr", return_value={"state": "OPEN", "mergeCommit": None}):
            code, _ = self.done("--merged-sha", SHA_B, "--pr-url", "https://github.com/o/r/pull/5",
                                "--self-accept", "--verify-github")
        self.assertEqual(2, code)

    def test_implementer_cannot_silently_accept_own_work(self) -> None:
        task = make_task(1, status="IN_PROGRESS")
        task["execution"] = {"actor": "dev", "mode": "agent", "branch": "b", "worktree": "/w"}
        task["history"].append({"from": "OPEN", "to": "IN_PROGRESS", "at": "2026-01-02", "actor": "dev",
                                "reason": "c", "evidence": []})
        task["history"][0]["to"] = "OPEN"
        task["history"].insert(1, {"from": "OPEN", "to": "READY", "at": "2026-01-02", "actor": "dev",
                                   "reason": "r", "evidence": []})
        task["history"][2]["from"] = "READY"
        task["history"].append({"from": "IN_PROGRESS", "to": "IN_REVIEW", "at": "2026-01-03", "actor": "dev",
                                "reason": "pr", "evidence": []})
        task["status"] = "IN_REVIEW"
        task["execution"] = None
        task["links"] = [{"label": "PR", "url": "https://github.com/o/r/pull/5", "sha": SHA_A}]
        path = self.use_registry(make_registry([task]))
        code, message = self.run_cli("transition", "TEON-0001-W", "--to", "DONE", "--actor", "dev",
                                     "--reason", "ok", "--expected-revision", "4", "--summary", "s",
                                     "--evidence", "e", "--merged-sha", SHA_B,
                                     "--pr-url", "https://github.com/o/r/pull/5")
        self.assertEqual(2, code)
        self.assertEqual("IN_REVIEW", self.state(path)["tasks"][0]["status"])

    def test_registry_with_hand_edited_done_lacking_evidence_fails(self) -> None:
        registry = copy.deepcopy(REAL_REGISTRY)
        done = next(t for t in registry["tasks"] if t["status"] == "DONE")
        done.pop("completionEvidence")
        self.assertTrue(any("completionEvidence" in e for e in validate_registry(registry, SCHEMA)))
        done["completionEvidence"] = {"level": "STRUCTURAL", "prUrl": "https://github.com/o/r/pull/1",
                                      "mergeCommit": "0" * 40}
        self.assertTrue(validate_registry(registry, SCHEMA))


class StaleReferenceRegression(unittest.TestCase):
    """P2-1: recorded PR head SHAs are compared with the live head (never invented)."""

    def test_stale_head_is_reported_and_current_head_passes(self) -> None:
        task = make_task(1, status="IN_REVIEW")
        task["links"] = [{"label": "PR", "url": "https://github.com/o/r/pull/5", "sha": SHA_A}]
        registry = make_registry([task])
        with mock.patch.object(tickets, "_gh_pr", return_value={"headRefOid": SHA_B}):
            errors = tickets.check_github_references(registry)
        self.assertEqual(1, len(errors))
        self.assertIn("stale PR head SHA", errors[0])
        with mock.patch.object(tickets, "_gh_pr", return_value={"headRefOid": SHA_A}):
            self.assertEqual([], tickets.check_github_references(registry))

    def test_unreachable_github_is_an_error_not_a_pass(self) -> None:
        task = make_task(1, status="IN_REVIEW")
        task["links"] = [{"label": "PR", "url": "https://github.com/o/r/pull/5", "sha": SHA_A}]
        with mock.patch.object(tickets, "_gh_pr", side_effect=CommandError("gh unavailable")):
            self.assertEqual(1, len(tickets.check_github_references(make_registry([task]))))


class WorkflowUsability(TempRegistry):
    def test_available_list_show_and_note(self) -> None:
        a, b = make_task(1, status="DONE"), make_task(2, requires=[1], status="READY")
        a.update(mergedCommit=SHA_A, completionSummary="s", completionEvidence={
            "level": "STRUCTURAL", "prUrl": "https://github.com/o/r/pull/1", "mergeCommit": SHA_A})
        a["links"] = [{"label": "PR", "url": "https://github.com/o/r/pull/1", "sha": SHA_A}]
        a["history"] = [
            {"from": prev, "to": nxt, "at": "2026-01-01", "actor": "x", "reason": "r",
             "evidence": [f"merge:{SHA_A}"] if nxt == "DONE" else []}
            for prev, nxt in [(None, "OPEN"), ("OPEN", "READY"), ("READY", "IN_PROGRESS"),
                              ("IN_PROGRESS", "IN_REVIEW"), ("IN_REVIEW", "DONE")]
        ]
        a["execution"] = None
        c = make_task(3, requires=[2])
        registry = make_registry([a, b, c])
        path = self.use_registry(registry)
        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            tickets.main(["list", "--available"])
        self.assertEqual(["TEON-0002-W"], [line.split("\t")[0] for line in out.getvalue().splitlines()])
        code, _ = self.run_cli("note", "TEON-0002-W", "--actor", "dev", "--text", "halfway",
                               "--expected-revision", "1")
        self.assertEqual(0, code)
        self.assertEqual("halfway", self.state(path)["tasks"][1]["notes"][0]["text"])
        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            tickets.main(["show", "TEON-0003-W"])
        self.assertIn("claimable: no", out.getvalue())

    def test_claim_requires_existing_worktree_on_named_branch(self) -> None:
        self.use_registry(make_registry([make_task(1, status="READY")]))
        code, message = self.run_cli("claim", "TEON-0001-W", "--actor", "a", "--mode", "agent",
                                     "--branch", "nope", "--worktree", "/definitely/not/here",
                                     "--expected-revision", "1")
        self.assertEqual(2, code)
        self.assertIn("does not exist", message)

    def test_claim_refuses_when_upstream_disagrees(self) -> None:
        self.use_registry(make_registry([make_task(1, status="READY")]))
        upstream = make_registry([make_task(1, status="IN_PROGRESS")])
        with mock.patch.object(tickets, "_git", return_value=json.dumps(upstream)), \
                mock.patch.object(Path, "relative_to", return_value=Path("docs/project-management/ticket-registry.json")):
            code, message = self.run_cli("claim", "TEON-0001-W", "--actor", "a", "--mode", "agent",
                                         "--branch", "b", "--worktree", "/w", "--expected-revision", "1",
                                         "--upstream-ref", "origin/main", "--skip-worktree-check")
        self.assertEqual(tickets.EXIT_CONFLICT, code)
        self.assertIn("stale or diverged", message)


if __name__ == "__main__":
    unittest.main()
