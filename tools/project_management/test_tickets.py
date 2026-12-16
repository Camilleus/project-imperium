"""Focused tests for ticket registry validation and lifecycle rules."""

from __future__ import annotations

import copy
import unittest

from tools.project_management.tickets import (
    SCHEMA_PATH,
    REGISTRY_PATH,
    load_json,
    render_dashboard,
    validate_registry,
)


class TicketRegistryTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.registry = load_json(REGISTRY_PATH)
        cls.schema = load_json(SCHEMA_PATH)

    def test_initial_registry_is_valid_and_dashboard_is_deterministic(self) -> None:
        self.assertEqual([], validate_registry(self.registry, self.schema))
        rendered = render_dashboard(self.registry)
        self.assertIn("TEON-0010-W", rendered)
        self.assertIn("IN_REVIEW", rendered)
        self.assertIn("OPEN", rendered)
        self.assertEqual(rendered, render_dashboard(copy.deepcopy(self.registry)))

    def test_duplicate_task_ids_are_rejected(self) -> None:
        registry = copy.deepcopy(self.registry)
        registry["tasks"][1]["id"] = registry["tasks"][0]["id"]
        errors = validate_registry(registry, self.schema)
        self.assertTrue(any("duplicate registry identifier" in error for error in errors))

    def test_deleted_sequence_number_is_rejected(self) -> None:
        registry = copy.deepcopy(self.registry)
        registry["tasks"] = [
            task for task in registry["tasks"] if task["id"] != "TEON-0002-T"
        ]
        errors = validate_registry(registry, self.schema)
        self.assertTrue(any("task sequence has a gap" in error for error in errors))

    def test_missing_dependency_is_rejected(self) -> None:
        registry = copy.deepcopy(self.registry)
        registry["tasks"][0]["dependencies"].append({
            "taskId": "TEON-9999-W",
            "relation": "requires",
            "reason": "test fixture",
        })
        errors = validate_registry(registry, self.schema)
        self.assertTrue(any("references missing task" in error for error in errors))

    def test_dependency_cycle_is_rejected(self) -> None:
        registry = copy.deepcopy(self.registry)
        registry["tasks"][0]["dependencies"].append({
            "taskId": "TEON-0002-T",
            "relation": "requires",
            "reason": "invalid cycle fixture",
        })
        errors = validate_registry(registry, self.schema)
        self.assertTrue(any("dependency cycle" in error for error in errors))

    def test_done_ticket_requires_merge_evidence(self) -> None:
        registry = copy.deepcopy(self.registry)
        registry["tasks"][0].pop("mergedCommit")
        errors = validate_registry(registry, self.schema)
        self.assertTrue(any("DONE requires a full mergedCommit SHA" in error for error in errors))

    def test_deferred_task_requires_trigger(self) -> None:
        registry = copy.deepcopy(self.registry)
        deferred = next(task for task in registry["tasks"] if task["readiness"] == "DEFERRED")
        deferred.pop("trigger")
        errors = validate_registry(registry, self.schema)
        self.assertTrue(any("deferred work requires an explicit trigger" in error for error in errors))

    def test_malformed_enum_and_dependency_values_are_reported(self) -> None:
        registry = copy.deepcopy(self.registry)
        registry["tasks"][0]["status"] = []
        registry["tasks"][0]["dependencies"].append({
            "taskId": [],
            "relation": [],
            "reason": "malformed fixture",
        })
        errors = validate_registry(registry, self.schema)
        self.assertTrue(any("status is invalid" in error for error in errors))
        self.assertTrue(any("dependency references missing task" in error for error in errors))
        self.assertTrue(any("relation must be requires or related" in error for error in errors))


if __name__ == "__main__":
    unittest.main()
