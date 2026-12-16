#!/usr/bin/env python3
"""Validate, query and update the canonical TEON ticket registry."""

from __future__ import annotations

import argparse
from collections import deque
from datetime import date
import hashlib
import json
import os
import re
import subprocess
import sys
import tempfile
import time
from pathlib import Path
from typing import Any, Callable

try:
    from tools.project_management import minischema
except ImportError:  # executed as a script: python tools/project_management/tickets.py
    import minischema  # type: ignore[no-redef]


ROOT = Path(__file__).resolve().parents[2]
REGISTRY_PATH = ROOT / "docs" / "project-management" / "ticket-registry.json"
SCHEMA_PATH = ROOT / "docs" / "project-management" / "schemas" / "ticket-registry.schema.json"
DASHBOARD_PATH = ROOT / "docs" / "project-management" / "TICKETS.md"
ID_PATTERN = re.compile(r"^TEON-([0-9]{4,})-(LW|LR|W|R|H|M|S|D|T|A|F|P)$")
ID_POLICY_PATTERN = r"^TEON-[0-9]{4,}-(?:LW|LR|W|R|H|M|S|D|T|A|F|P)$"
SHA_PATTERN = re.compile(r"[0-9a-f]{40}")
PR_URL_PATTERN = re.compile(r"^https://github\.com/([A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+)/pull/([0-9]+)$")
LOCK_TIMEOUT_SECONDS = 10.0
EXIT_CONFLICT = 3
TASK_STATUSES = {
    "OPEN", "READY", "IN_PROGRESS", "IN_REVIEW", "DONE", "BLOCKED", "CANCELLED"
}
READINESS = {"SPECIFIED", "NEEDS_DEFINITION", "DEFERRED"}
PRIORITIES = {"P0", "P1", "P2", "P3"}
CATEGORIES = {"W", "LW", "R", "LR", "H", "M", "S", "D", "T", "A", "F", "P"}
TRANSITIONS = {
    "OPEN": {"READY", "BLOCKED", "CANCELLED"},
    "READY": {"IN_PROGRESS", "OPEN", "BLOCKED", "CANCELLED"},
    "IN_PROGRESS": {"IN_REVIEW", "READY", "BLOCKED", "CANCELLED"},
    "IN_REVIEW": {"DONE", "IN_PROGRESS", "BLOCKED", "OPEN"},
    "DONE": {"OPEN"},
    "BLOCKED": {"OPEN", "READY", "IN_PROGRESS", "CANCELLED"},
    "CANCELLED": {"OPEN"},
}


def load_json(path: Path) -> Any:
    try:
        with path.open(encoding="utf-8") as file:
            return json.load(file)
    except (OSError, json.JSONDecodeError) as error:
        raise ValueError(f"cannot read {path}: {error}") from error


def _is_text(value: Any) -> bool:
    return isinstance(value, str) and bool(value.strip())


def validate_registry(registry: Any, schema: Any) -> list[str]:
    errors: list[str] = []
    if not isinstance(schema, dict) or schema.get("$schema") != "https://json-schema.org/draft/2020-12/schema":
        return ["schema must be a JSON Schema Draft 2020-12 object"]
    try:
        schema_errors = minischema.validate(registry, schema)
    except minischema.UnsupportedSchemaError as error:
        return [f"schema cannot be enforced: {error}"]
    if schema_errors:
        return [f"schema: {error}" for error in schema_errors]
    for key in ("schemaVersion", "recordedOn", "idPolicy", "epics", "features", "tasks"):
        if key not in registry:
            errors.append(f"registry missing required field: {key}")
    if errors:
        return errors
    if registry["schemaVersion"] != 1:
        errors.append("schemaVersion must be 1")
    if not _is_text(registry["recordedOn"]):
        errors.append("recordedOn must be a non-empty date string")

    policy = registry["idPolicy"]
    if not isinstance(policy, dict) or policy.get("prefix") != "TEON":
        errors.append("idPolicy.prefix must be TEON")
    elif policy.get("pattern") != ID_POLICY_PATTERN:
        errors.append("idPolicy.pattern does not match the governed TEON ID format")
    if isinstance(policy, dict):
        categories = policy.get("categories")
        if not isinstance(categories, dict) or set(categories) != CATEGORIES:
            errors.append("idPolicy.categories must define every supported suffix exactly once")
        elif any(not _is_text(value) for value in categories.values()):
            errors.append("every ID category needs a non-empty description")
        if not _is_text(policy.get("allocation")):
            errors.append("idPolicy.allocation must describe the allocation process")

    epics = registry["epics"]
    features = registry["features"]
    tasks = registry["tasks"]
    if not isinstance(epics, list) or not isinstance(features, list) or not isinstance(tasks, list):
        return errors + ["epics, features and tasks must be arrays"]

    epic_ids: set[str] = set()
    feature_ids: set[str] = set()
    task_ids: set[str] = set()
    all_ids: set[str] = set()
    for index, epic in enumerate(epics):
        location = f"epics[{index}]"
        if not isinstance(epic, dict):
            errors.append(f"{location} must be an object")
            continue
        epic_id = epic.get("id")
        if not _is_text(epic_id):
            errors.append(f"{location}.id must be a non-empty string")
        else:
            epic_ids.add(epic_id)
            if epic_id in all_ids:
                errors.append(f"duplicate registry identifier: {epic_id}")
            all_ids.add(epic_id)
        for field in ("title", "objective"):
            if not _is_text(epic.get(field)):
                errors.append(f"{location}.{field} must be a non-empty string")
        if not isinstance(epic.get("sources"), list):
            errors.append(f"{location}.sources must be an array")

    for index, feature in enumerate(features):
        location = f"features[{index}]"
        if not isinstance(feature, dict):
            errors.append(f"{location} must be an object")
            continue
        feature_id = feature.get("id")
        if not _is_text(feature_id):
            errors.append(f"{location}.id must be a non-empty string")
        else:
            feature_ids.add(feature_id)
            if feature_id in all_ids:
                errors.append(f"duplicate registry identifier: {feature_id}")
            all_ids.add(feature_id)
        for field in ("title", "objective"):
            if not _is_text(feature.get(field)):
                errors.append(f"{location}.{field} must be a non-empty string")
        if not isinstance(feature.get("epicId"), str) or feature.get("epicId") not in epic_ids:
            errors.append(f"{location}.epicId references missing epic {feature.get('epicId')!r}")
        if not isinstance(feature.get("sources"), list):
            errors.append(f"{location}.sources must be an array")

    for index, task in enumerate(tasks):
        location = f"tasks[{index}]"
        if not isinstance(task, dict):
            errors.append(f"{location} must be an object")
            continue
        ticket_id = task.get("id")
        match = ID_PATTERN.fullmatch(ticket_id) if isinstance(ticket_id, str) else None
        if not match:
            errors.append(f"{location}.id must match TEON-NNNN-X (four or more digits)")
        else:
            task_ids.add(ticket_id)
            if ticket_id in all_ids:
                errors.append(f"duplicate registry identifier: {ticket_id}")
            all_ids.add(ticket_id)
            if task.get("category") != match.group(2):
                errors.append(f"{ticket_id}: category does not match its ID suffix")
        for field in ("title", "objective"):
            if not _is_text(task.get(field)):
                errors.append(f"{location}.{field} must be a non-empty string")
        if not isinstance(task.get("featureId"), str) or task.get("featureId") not in feature_ids:
            errors.append(f"{location}.featureId references missing feature {task.get('featureId')!r}")
        if not isinstance(task.get("status"), str) or task.get("status") not in TASK_STATUSES:
            errors.append(f"{location}.status is invalid")
        if not isinstance(task.get("readiness"), str) or task.get("readiness") not in READINESS:
            errors.append(f"{location}.readiness is invalid")
        if not isinstance(task.get("priority"), str) or task.get("priority") not in PRIORITIES:
            errors.append(f"{location}.priority is invalid")
        if not isinstance(task.get("category"), str) or task.get("category") not in CATEGORIES:
            errors.append(f"{location}.category is invalid")
        for field in ("scope", "acceptanceCriteria", "dependencies", "sources", "links", "history"):
            if not isinstance(task.get(field), list):
                errors.append(f"{location}.{field} must be an array")
        if not isinstance(task.get("scope"), list) or not task.get("scope"):
            errors.append(f"{location}.scope must contain at least one bounded item")
        if not isinstance(task.get("acceptanceCriteria"), list) or not task.get("acceptanceCriteria"):
            errors.append(f"{location}.acceptanceCriteria must not be empty")
        if task.get("readiness") == "DEFERRED" and not _is_text(task.get("trigger")):
            errors.append(f"{ticket_id}: deferred work requires an explicit trigger")
        if task.get("status") == "BLOCKED" and not _is_text(task.get("blockedReason")):
            errors.append(f"{ticket_id}: BLOCKED requires blockedReason")
        if task.get("status") == "IN_PROGRESS":
            execution = task.get("execution")
            if not isinstance(execution, dict) or not all(
                _is_text(execution.get(key)) for key in ("actor", "mode", "branch", "worktree")
            ):
                errors.append(f"{ticket_id}: IN_PROGRESS requires actor, mode, branch and worktree")
            elif execution.get("mode") not in {"human", "agent", "pair"}:
                errors.append(f"{ticket_id}: execution mode is invalid")
        elif task.get("execution") is not None and not isinstance(task.get("execution"), dict):
            errors.append(f"{ticket_id}: execution must be null or an object")
        if task.get("status") == "IN_REVIEW":
            if not any(
                isinstance(link, dict)
                and "github.com/" in str(link.get("url", ""))
                and "/pull/" in str(link.get("url", ""))
                and re.fullmatch(r"[0-9a-f]{40}", str(link.get("sha", "")))
                for link in task.get("links", [])
            ):
                errors.append(f"{ticket_id}: IN_REVIEW requires a PR link with the exact head SHA")
        if task.get("status") == "DONE":
            errors.extend(_check_completion_evidence(ticket_id, task))
            if not re.fullmatch(r"[0-9a-f]{40}", str(task.get("mergedCommit", ""))):
                errors.append(f"{ticket_id}: DONE requires a full mergedCommit SHA")
            if not _is_text(task.get("completionSummary")):
                errors.append(f"{ticket_id}: DONE requires completionSummary")
            elif isinstance(task.get("mergedCommit"), str) and not any(
                any(str(item).endswith(task["mergedCommit"]) for item in event.get("evidence", []))
                for event in task.get("history", [])
                if isinstance(event, dict) and isinstance(event.get("evidence"), list)
            ):
                errors.append(f"{ticket_id}: merge SHA must be retained in lifecycle evidence")
        if task.get("status") == "READY" and task.get("readiness") != "SPECIFIED":
            errors.append(f"{ticket_id}: only SPECIFIED work can be READY")

        history = task.get("history")
        if not isinstance(history, list) or not history:
            errors.append(f"{ticket_id}: lifecycle history must not be empty")
        else:
            previous: str | None = None
            for event_index, event in enumerate(history):
                event_location = f"{ticket_id}.history[{event_index}]"
                if not isinstance(event, dict):
                    errors.append(f"{event_location} must be an object")
                    continue
                destination = event.get("to")
                if not isinstance(destination, str) or destination not in TASK_STATUSES:
                    errors.append(f"{event_location}.to is invalid")
                if not _is_text(event.get("actor")) or not _is_text(event.get("reason")):
                    errors.append(f"{event_location} needs actor and reason")
                if not isinstance(event.get("evidence"), list):
                    errors.append(f"{event_location}.evidence must be an array")
                source = event.get("from")
                if event_index == 0:
                    if source is not None:
                        errors.append(f"{event_location}.from must be null for the first recorded event")
                else:
                    if source != previous:
                        errors.append(f"{event_location}.from does not match the previous lifecycle event")
                    if destination not in TRANSITIONS.get(str(source), set()):
                        errors.append(f"{event_location} has an invalid transition {source} -> {destination}")
                previous = destination if isinstance(destination, str) else previous
            if not isinstance(history[-1], dict) or history[-1].get("to") != task.get("status"):
                errors.append(f"{ticket_id}: last lifecycle event must match current status")

        dependencies = task.get("dependencies")
        if isinstance(dependencies, list):
            seen_relations: set[tuple[str, str]] = set()
            for dependency in dependencies:
                if not isinstance(dependency, dict):
                    errors.append(f"{ticket_id}: dependency must be an object")
                    continue
                target = dependency.get("taskId")
                relation = dependency.get("relation")
                key = (str(target), str(relation))
                if key in seen_relations:
                    errors.append(f"{ticket_id}: duplicate dependency {target} ({relation})")
                seen_relations.add(key)
                if not isinstance(target, str) or (target not in task_ids and not any(
                    isinstance(candidate, dict) and candidate.get("id") == target for candidate in tasks
                )):
                    errors.append(f"{ticket_id}: dependency references missing task {target!r}")
                if not isinstance(relation, str) or relation not in {"requires", "related"}:
                    errors.append(f"{ticket_id}: dependency relation must be requires or related")
                if not _is_text(dependency.get("reason")):
                    errors.append(f"{ticket_id}: dependency requires a reason")

    if task_ids:
        numbers = sorted(int(match.group(1)) for ticket_id in task_ids if (match := ID_PATTERN.fullmatch(ticket_id)))
        if len(numbers) != len(set(numbers)):
            errors.append("task sequence numbers must be globally unique regardless of category")
        elif numbers != list(range(1, numbers[-1] + 1)):
            errors.append("task sequence has a gap; retain cancelled records and never delete or reuse IDs")

    tasks_by_id = {task.get("id"): task for task in tasks if isinstance(task, dict) and isinstance(task.get("id"), str)}
    for task in tasks_by_id.values():
        for dependency in task.get("dependencies", []):
            if (
                isinstance(dependency, dict)
                and dependency.get("relation") == "requires"
                and isinstance(dependency.get("taskId"), str)
                and dependency.get("taskId") in tasks_by_id
                and task.get("status") == "READY"
                and tasks_by_id[dependency["taskId"]].get("status") != "DONE"
            ):
                errors.append(f"{task['id']}: cannot be READY while required task {dependency['taskId']} is not DONE")

    graph: dict[str, list[str]] = {
        ticket_id: [
            dependency["taskId"]
            for dependency in task.get("dependencies", [])
            if isinstance(dependency, dict) and dependency.get("relation") == "requires"
            and isinstance(dependency.get("taskId"), str)
            and dependency.get("taskId") in tasks_by_id
        ]
        for ticket_id, task in tasks_by_id.items()
    }
    errors.extend(_find_cycles(graph))
    return errors


def _find_cycles(graph: dict[str, list[str]]) -> list[str]:
    """Kahn's algorithm: iterative, so dependency depth is not limited by the call stack."""
    pending = {node: 0 for node in graph}
    dependents: dict[str, list[str]] = {node: [] for node in graph}
    for node, prerequisites in graph.items():
        for prerequisite in set(prerequisites):
            pending[node] += 1
            dependents[prerequisite].append(node)
    ready = deque(node for node, count in pending.items() if count == 0)
    resolved = 0
    while ready:
        node = ready.popleft()
        resolved += 1
        for dependent in dependents[node]:
            pending[dependent] -= 1
            if pending[dependent] == 0:
                ready.append(dependent)
    if resolved == len(graph):
        return []
    return [f"dependency cycle includes {node}" for node in sorted(graph) if pending[node] > 0]


def _check_completion_evidence(ticket_id: str, task: dict[str, Any]) -> list[str]:
    errors: list[str] = []
    evidence = task.get("completionEvidence")
    merged = task.get("mergedCommit")
    if not isinstance(evidence, dict):
        return [f"{ticket_id}: DONE requires completionEvidence (PR URL, merge commit, verification level)"]
    if evidence.get("mergeCommit") != merged:
        errors.append(f"{ticket_id}: completionEvidence.mergeCommit must equal mergedCommit")
    if isinstance(merged, str) and merged and set(merged) == {"0"}:
        errors.append(f"{ticket_id}: all-zero merge SHA is not valid evidence")
    url = str(evidence.get("prUrl", ""))
    if re.search(r"(\.invalid|example\.(com|org|net))(/|$)", url):
        errors.append(f"{ticket_id}: completion evidence URL is a placeholder host")
    if not any(isinstance(link, dict) and link.get("url") == url for link in task.get("links", [])):
        errors.append(f"{ticket_id}: completionEvidence.prUrl must also appear in links")
    if evidence.get("level") == "GITHUB_VERIFIED" and not (evidence.get("verifiedOn") and evidence.get("verifiedBy")):
        errors.append(f"{ticket_id}: GITHUB_VERIFIED evidence requires verifiedOn and verifiedBy")
    return errors


def _task_sort_key(task: dict[str, Any]) -> tuple[int, str]:
    match = ID_PATTERN.fullmatch(str(task.get("id", "")))
    return (int(match.group(1)) if match else sys.maxsize, str(task.get("id", "")))


def render_dashboard(registry: dict[str, Any]) -> str:
    epics = {epic["id"]: epic for epic in registry["epics"]}
    features = {feature["id"]: feature for feature in registry["features"]}
    counts = {status: 0 for status in sorted(TASK_STATUSES)}
    for task in registry["tasks"]:
        counts[task["status"]] += 1
    lines = [
        "<!-- Generated by tools/project_management/tickets.py; edit ticket-registry.json. -->",
        "# TEON work dashboard",
        "",
        f"Registry snapshot recorded {registry['recordedOn']}. This is a generated view; "
        "the JSON registry is authoritative.",
        "",
        "## Status totals",
        "",
        "| Status | Tickets |",
        "|---|---:|",
    ]
    for status, count in counts.items():
        lines.append(f"| {status} | {count} |")
    lines.extend(["", "## Work inventory", ""])
    for epic_id, epic in epics.items():
        lines.extend([f"### {epic['title']} (`{epic_id}`)", "", epic["objective"], ""])
        epic_features = [feature for feature in registry["features"] if feature["epicId"] == epic_id]
        for feature in epic_features:
            feature_tasks = sorted(
                (task for task in registry["tasks"] if task["featureId"] == feature["id"]),
                key=_task_sort_key,
            )
            if not feature_tasks:
                continue
            lines.extend([f"#### {feature['title']} (`{feature['id']}`)", ""])
            lines.extend(["| ID | Status | Ready | Priority | Title |", "|---|---|---|---|---|"])
            for task in feature_tasks:
                title = task["title"].replace("|", "\\|").replace("\n", " ")
                lines.append(
                    f"| `{task['id']}` | {task['status']} | {task['readiness']} | "
                    f"{task['priority']} | {title} |"
                )
            lines.append("")
    lines.extend([
        "## Operating rules",
        "",
        "- `IN_REVIEW` is not merged; green checks do not imply `DONE`.",
        "- `DEFERRED` tasks require their recorded trigger before becoming actionable.",
        "- See [ticket governance](TICKET_GOVERNANCE.md) and [migration notes](MIGRATION.md).",
        ""
    ])
    return "\n".join(lines)


def write_atomic(path: Path, content: str) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    file_descriptor, temporary_name = tempfile.mkstemp(
        prefix=f".{path.name}.", suffix=".tmp", dir=path.parent, text=True
    )
    try:
        with os.fdopen(file_descriptor, "w", encoding="utf-8", newline="\n") as file:
            file.write(content)
        os.replace(temporary_name, path)
    except Exception:
        try:
            os.unlink(temporary_name)
        except FileNotFoundError:
            pass
        raise


def _load_valid() -> tuple[dict[str, Any], dict[str, Any]]:
    registry = load_json(REGISTRY_PATH)
    schema = load_json(SCHEMA_PATH)
    errors = validate_registry(registry, schema)
    if errors:
        raise CommandError("registry is invalid:\n" + "\n".join(f"  {error}" for error in errors), 1)
    return registry, schema


def command_validate(args: argparse.Namespace) -> int:
    try:
        registry = load_json(REGISTRY_PATH)
        schema = load_json(SCHEMA_PATH)
    except ValueError as error:
        print(error, file=sys.stderr)
        return 1
    errors = validate_registry(registry, schema)
    check_github = getattr(args, "check_github", False)
    if not errors and check_github:
        errors = check_github_references(registry)
    if errors:
        for error in errors:
            print(f"ERROR: {error}", file=sys.stderr)
        return 1
    suffix = " GitHub references verified." if check_github else ""
    print(f"Ticket registry valid: {len(registry['tasks'])} tasks, {len(registry['features'])} features, {len(registry['epics'])} epics.{suffix}")
    return 0


def _unmet_requirements(registry: dict[str, Any], task: dict[str, Any]) -> list[str]:
    by_id = {item["id"]: item for item in registry["tasks"]}
    return [
        dependency["taskId"]
        for dependency in task["dependencies"]
        if dependency["relation"] == "requires" and by_id[dependency["taskId"]]["status"] != "DONE"
    ]


def command_list(args: argparse.Namespace) -> int:
    try:
        registry = load_json(REGISTRY_PATH)
    except ValueError as error:
        print(error, file=sys.stderr)
        return 1
    tasks = sorted(registry["tasks"], key=_task_sort_key)
    if args.status:
        tasks = [task for task in tasks if task["status"] == args.status]
    if args.feature:
        tasks = [task for task in tasks if task["featureId"] == args.feature]
    if args.priority:
        tasks = [task for task in tasks if task["priority"] == args.priority]
    if args.readiness:
        tasks = [task for task in tasks if task["readiness"] == args.readiness]
    if args.category:
        tasks = [task for task in tasks if task["category"] == args.category]
    if args.assignee:
        tasks = [task for task in tasks if (task.get("execution") or {}).get("actor") == args.assignee]
    if args.available:
        tasks = [
            task for task in tasks
            if task["status"] == "READY" and not _unmet_requirements(registry, task)
        ]
    for task in tasks:
        print(f"{task['id']}\t{task['status']}\t{task['readiness']}\t{task['priority']}\t{task['title']}")
    return 0


def command_show(args: argparse.Namespace) -> int:
    try:
        registry = load_json(REGISTRY_PATH)
    except ValueError as error:
        print(error, file=sys.stderr)
        return 1
    task = next((item for item in registry["tasks"] if item["id"] == args.ticket_id), None)
    if task is None:
        print(f"ERROR: unknown ticket {args.ticket_id}", file=sys.stderr)
        return 2
    if args.json:
        print(json.dumps(task, indent=2, ensure_ascii=False))
        return 0
    by_id = {item["id"]: item for item in registry["tasks"]}
    print(f"{task['id']}  {task['title']}")
    print(f"status={task['status']} readiness={task['readiness']} priority={task['priority']} feature={task['featureId']}")
    print(f"revision={len(task['history'])}  (pass as --expected-revision to claim/transition/note)")
    print(f"objective: {task['objective']}")
    for label, key in (("scope", "scope"), ("out of scope", "outOfScope"), ("acceptance", "acceptanceCriteria")):
        for item in task[key]:
            print(f"  {label}: {item}")
    for dependency in task["dependencies"]:
        target = by_id[dependency["taskId"]]
        print(f"  {dependency['relation']}: {target['id']} [{target['status']}] {dependency['reason']}")
    unmet = _unmet_requirements(registry, task)
    print("claimable: " + ("yes" if task["status"] == "READY" and not unmet else f"no (status={task['status']}, unmet={unmet})"))
    if task.get("execution"):
        print(f"execution: {task['execution']}")
    for note in task.get("notes", []):
        print(f"  note {note['at']} {note['actor']}: {note['text']}")
    return 0


def command_next_id(args: argparse.Namespace) -> int:
    if args.category not in CATEGORIES:
        print(f"ERROR: unknown category {args.category!r}; choose from {', '.join(sorted(CATEGORIES))}", file=sys.stderr)
        return 2
    try:
        registry = load_json(REGISTRY_PATH)
        schema = load_json(SCHEMA_PATH)
    except ValueError as error:
        print(error, file=sys.stderr)
        return 1
    errors = validate_registry(registry, schema)
    if errors:
        for error in errors:
            print(f"ERROR: {error}", file=sys.stderr)
        return 1
    numbers = [
        int(match.group(1))
        for task in registry["tasks"]
        if isinstance(task, dict)
        and (match := ID_PATTERN.fullmatch(str(task.get("id", ""))))
    ]
    candidate = max(numbers, default=0) + 1
    print(f"TEON-{candidate:04d}-{args.category}")
    print("Candidate only; steward assigns it in the canonical registry.", file=sys.stderr)
    return 0


def command_render(args: argparse.Namespace) -> int:
    try:
        registry = load_json(REGISTRY_PATH)
        schema = load_json(SCHEMA_PATH)
    except ValueError as error:
        print(error, file=sys.stderr)
        return 1
    errors = validate_registry(registry, schema)
    if errors:
        for error in errors:
            print(f"ERROR: {error}", file=sys.stderr)
        return 1
    rendered = render_dashboard(registry)
    if args.check:
        try:
            current = DASHBOARD_PATH.read_text(encoding="utf-8")
        except OSError as error:
            print(f"ERROR: cannot read generated dashboard: {error}", file=sys.stderr)
            return 1
        if current != rendered:
            print("ERROR: TICKETS.md is stale; run `python tools/project_management/tickets.py render`.", file=sys.stderr)
            return 1
        print("Generated ticket dashboard is current.")
        return 0
    write_atomic(DASHBOARD_PATH, rendered)
    print(f"Rendered {DASHBOARD_PATH.relative_to(ROOT)}.")
    return 0


class CommandError(Exception):
    def __init__(self, message: str, code: int = 2) -> None:
        super().__init__(message)
        self.code = code


class _RegistryLock:
    """Exclusive advisory lock for read-modify-write within one checkout (O_EXCL lock file)."""

    def __init__(self, path: Path) -> None:
        self.path = path.with_name(path.name + ".lock")

    def __enter__(self) -> "_RegistryLock":
        deadline = time.monotonic() + LOCK_TIMEOUT_SECONDS
        while True:
            try:
                descriptor = os.open(self.path, os.O_CREAT | os.O_EXCL | os.O_WRONLY)
            except FileExistsError:
                if time.monotonic() >= deadline:
                    raise CommandError(
                        f"registry lock {self.path.name} is held; if no ticket command is running, "
                        "remove the stale lock file manually", EXIT_CONFLICT)
                time.sleep(0.02)
                continue
            os.write(descriptor, str(os.getpid()).encode())
            os.close(descriptor)
            return self

    def __exit__(self, *_: object) -> None:
        try:
            os.unlink(self.path)
        except FileNotFoundError:
            pass


def _file_digest(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def _mutate(apply: Callable[[dict[str, Any]], str]) -> int:
    """Serialized, validated read-modify-write with compare-and-swap on the file digest."""
    try:
        with _RegistryLock(REGISTRY_PATH):
            registry, schema = _load_valid()
            digest = _file_digest(REGISTRY_PATH)
            message = apply(registry)
            errors = validate_registry(registry, schema)
            if errors:
                raise CommandError("change would make the registry invalid:\n" + "\n".join(f"  {e}" for e in errors), 1)
            if _file_digest(REGISTRY_PATH) != digest:
                raise CommandError("registry changed on disk during the operation; nothing written", EXIT_CONFLICT)
            write_atomic(REGISTRY_PATH, json.dumps(registry, indent=2, ensure_ascii=False) + "\n")
    except (CommandError, ValueError) as error:
        print(f"ERROR: {error}", file=sys.stderr)
        return error.code if isinstance(error, CommandError) else 1
    print(message)
    return 0


def _find_task(registry: dict[str, Any], ticket_id: str) -> dict[str, Any]:
    task = next((item for item in registry["tasks"] if item["id"] == ticket_id), None)
    if task is None:
        raise CommandError(f"unknown ticket {ticket_id}")
    return task


def _require_revision(task: dict[str, Any], expected: int) -> None:
    actual = len(task["history"])
    if actual != expected:
        raise CommandError(
            f"stale state for {task['id']}: expected revision {expected}, registry is at {actual} "
            f"(status {task['status']}). Re-read with `show` and retry.", EXIT_CONFLICT)


def _git(*arguments: str, cwd: Path | None = None) -> str:
    try:
        result = subprocess.run(["git", *arguments], cwd=cwd or ROOT, capture_output=True, text=True, check=False)
    except OSError as error:
        raise CommandError(f"git is unavailable: {error}") from error
    if result.returncode != 0:
        raise CommandError(f"git {' '.join(arguments)} failed: {result.stderr.strip()}")
    return result.stdout


def _check_upstream(ticket_id: str, expected_status: str, revision: int, ref: str) -> None:
    relative = REGISTRY_PATH.relative_to(ROOT).as_posix()
    try:
        upstream = json.loads(_git("show", f"{ref}:{relative}"))
    except json.JSONDecodeError as error:
        raise CommandError(f"{ref}:{relative} is not valid JSON: {error}") from error
    task = next((item for item in upstream.get("tasks", []) if item.get("id") == ticket_id), None)
    if task is None:
        raise CommandError(f"{ticket_id} does not exist in {ref}; refusing to claim an unpublished ticket", EXIT_CONFLICT)
    if task.get("status") != expected_status or len(task.get("history", [])) != revision:
        raise CommandError(
            f"{ref} has {ticket_id} at status {task.get('status')} revision {len(task.get('history', []))}; "
            "local registry is stale or diverged. Fetch and rebase first.", EXIT_CONFLICT)


def _verify_worktree(worktree: str, branch: str) -> None:
    path = Path(worktree)
    if not path.is_dir():
        raise CommandError(f"worktree {worktree} does not exist; create it with `git worktree add` first")
    current = _git("rev-parse", "--abbrev-ref", "HEAD", cwd=path).strip()
    if current != branch:
        raise CommandError(f"worktree {worktree} is on branch {current!r}, not {branch!r}")


def _append_history(task: dict[str, Any], new_status: str, actor: str, reason: str, evidence: list[str]) -> None:
    old_status = task["status"]
    if new_status not in TRANSITIONS.get(old_status, set()):
        raise CommandError(f"transition {old_status} -> {new_status} is not allowed")
    today = date.today().isoformat()
    task["history"].append({
        "from": old_status, "to": new_status, "at": today,
        "actor": actor, "reason": reason, "evidence": evidence,
    })
    task["status"] = new_status
    task["updatedOn"] = today


def _gh_pr(url: str) -> dict[str, Any]:
    match = PR_URL_PATTERN.fullmatch(url)
    if not match:
        raise CommandError(f"not a GitHub pull request URL: {url}")
    try:
        result = subprocess.run(
            ["gh", "pr", "view", match.group(2), "--repo", match.group(1), "--json",
             "state,headRefOid,mergeCommit,commits"],
            capture_output=True, text=True, check=False)
    except OSError as error:
        raise CommandError(f"gh CLI unavailable, cannot verify {url}: {error}") from error
    if result.returncode != 0:
        raise CommandError(f"gh could not read {url}: {result.stderr.strip()}")
    return json.loads(result.stdout)


def _verify_merged(url: str, merge_sha: str) -> None:
    pr = _gh_pr(url)
    actual = (pr.get("mergeCommit") or {}).get("oid")
    if pr.get("state") != "MERGED" or actual != merge_sha:
        raise CommandError(f"GitHub says {url} is {pr.get('state')} with merge commit {actual}; not {merge_sha}")


def check_github_references(registry: dict[str, Any]) -> list[str]:
    """Network check: IN_REVIEW SHAs equal the live PR head; DONE merges match GitHub."""
    errors: list[str] = []
    for task in registry["tasks"]:
        try:
            if task["status"] == "IN_REVIEW":
                for link in task["links"]:
                    if PR_URL_PATTERN.fullmatch(link["url"]) and "sha" in link:
                        head = _gh_pr(link["url"]).get("headRefOid")
                        if head != link["sha"]:
                            errors.append(f"{task['id']}: stale PR head SHA {link['sha']} (live head {head}) in {link['url']}")
            elif task["status"] == "DONE":
                evidence = task["completionEvidence"]
                _verify_merged(evidence["prUrl"], evidence["mergeCommit"])
        except CommandError as error:
            errors.append(f"{task['id']}: {error}")
    return errors


def command_claim(args: argparse.Namespace) -> int:
    def apply(registry: dict[str, Any]) -> str:
        task = _find_task(registry, args.ticket_id)
        _require_revision(task, args.expected_revision)
        if task["status"] != "READY":
            raise CommandError(f"only READY tickets can be claimed (current: {task['status']}).")
        unmet = _unmet_requirements(registry, task)
        if unmet:
            raise CommandError(f"required tickets are not DONE: {', '.join(unmet)}")
        if args.upstream_ref:
            _check_upstream(task["id"], "READY", args.expected_revision, args.upstream_ref)
        if not args.skip_worktree_check:
            _verify_worktree(args.worktree, args.branch)
        task["execution"] = {"actor": args.actor, "mode": args.mode, "branch": args.branch, "worktree": args.worktree}
        _append_history(task, "IN_PROGRESS", args.actor, "Claimed for isolated execution.", [])
        return (f"Claimed {args.ticket_id} for {args.actor} (local to this checkout). The claim is authoritative "
                "only once merged into the canonical branch.")
    return _mutate(apply)


def command_note(args: argparse.Namespace) -> int:
    def apply(registry: dict[str, Any]) -> str:
        task = _find_task(registry, args.ticket_id)
        _require_revision(task, args.expected_revision)
        task.setdefault("notes", []).append({"at": date.today().isoformat(), "actor": args.actor, "text": args.text})
        return f"Recorded progress note on {args.ticket_id}."
    return _mutate(apply)


def command_create(args: argparse.Namespace) -> int:
    def apply(registry: dict[str, Any]) -> str:
        if args.category not in CATEGORIES:
            raise CommandError(f"unknown category {args.category!r}; choose from {', '.join(sorted(CATEGORIES))}")
        number = max(
            (int(m.group(1)) for t in registry["tasks"] if (m := ID_PATTERN.fullmatch(t["id"]))), default=0) + 1
        ticket_id = f"TEON-{number:04d}-{args.category}"
        today = date.today().isoformat()
        registry["tasks"].append({
            "id": ticket_id, "title": args.title, "featureId": args.feature, "category": args.category,
            "status": "OPEN", "readiness": args.readiness, "priority": args.priority,
            "objective": args.objective, "scope": args.scope, "outOfScope": args.out_of_scope or [],
            "acceptanceCriteria": args.acceptance,
            "dependencies": [
                {"taskId": target, "relation": "requires", "reason": "declared at creation"}
                for target in args.requires or []
            ],
            "sources": args.source or [], "links": [], "execution": None,
            "history": [{"from": None, "to": "OPEN", "at": today, "actor": args.actor,
                         "reason": "Ticket created.", "evidence": []}],
            "createdOn": today, "updatedOn": today, "recordedOn": today,
        })
        if args.readiness == "DEFERRED":
            registry["tasks"][-1]["trigger"] = args.trigger or ""
        return f"Created {ticket_id}."
    return _mutate(apply)


def command_transition(args: argparse.Namespace) -> int:
    def apply(registry: dict[str, Any]) -> str:
        task = _find_task(registry, args.ticket_id)
        _require_revision(task, args.expected_revision)
        target = args.to
        evidence = list(args.evidence or [])
        if target == "READY":
            if task["readiness"] != "SPECIFIED":
                raise CommandError("only SPECIFIED tickets can become READY.")
            unmet = _unmet_requirements(registry, task)
            if unmet:
                raise CommandError(f"prerequisite {', '.join(unmet)} is not DONE.")
        if target == "IN_REVIEW":
            if not args.pr_url or not SHA_PATTERN.fullmatch(args.head_sha or ""):
                raise CommandError("IN_REVIEW requires --pr-url and a full --head-sha.")
            if not PR_URL_PATTERN.fullmatch(args.pr_url):
                raise CommandError("--pr-url must be https://github.com/<owner>/<repo>/pull/<n>.")
            if args.verify_github:
                head = _gh_pr(args.pr_url).get("headRefOid")
                if head != args.head_sha:
                    raise CommandError(f"--head-sha is stale: GitHub head is {head}", EXIT_CONFLICT)
                evidence.append(f"github-verified-head:{args.head_sha}")
            link = next((item for item in task["links"] if item["url"] == args.pr_url), None)
            if link is None:
                task["links"].append({"label": "PR under review", "url": args.pr_url, "sha": args.head_sha})
            else:
                link["sha"] = args.head_sha
        if target == "DONE":
            if task["status"] != "IN_REVIEW":
                raise CommandError("only IN_REVIEW work can become DONE.")
            if not SHA_PATTERN.fullmatch(args.merged_sha or "") or set(args.merged_sha) == {"0"}:
                raise CommandError("DONE requires a real 40-character --merged-sha.")
            if not args.pr_url or not PR_URL_PATTERN.fullmatch(args.pr_url):
                raise CommandError("DONE requires --pr-url of the merged GitHub pull request.")
            if not evidence or not args.summary:
                raise CommandError("DONE requires --summary and at least one --evidence reference.")
            claimant = next((e["actor"] for e in reversed(task["history"]) if e["to"] == "IN_PROGRESS"), None)
            if claimant == args.actor and not args.self_accept:
                raise CommandError(f"{args.actor} implemented this ticket; acceptance needs a different actor "
                                   "(or --self-accept, which is recorded as such).")
            if claimant == args.actor:
                evidence.append(f"self-accepted:{args.actor}")
            level = "STRUCTURAL"
            if args.verify_github:
                _verify_merged(args.pr_url, args.merged_sha)
                level = "GITHUB_VERIFIED"
            completion: dict[str, Any] = {"level": level, "prUrl": args.pr_url, "mergeCommit": args.merged_sha}
            if level == "GITHUB_VERIFIED":
                completion.update({"verifiedOn": date.today().isoformat(), "verifiedBy": args.actor})
            task["completionEvidence"] = completion
            task["mergedCommit"] = args.merged_sha
            task["completionSummary"] = args.summary
            if not any(link["url"] == args.pr_url for link in task["links"]):
                task["links"].append({"label": "Merged pull request", "url": args.pr_url, "sha": args.merged_sha})
            evidence.append(f"merge:{args.merged_sha}")
        if target == "BLOCKED":
            if not args.blocker:
                raise CommandError("BLOCKED requires --blocker with the concrete reason or blocker ticket.")
            task["blockedReason"] = args.blocker
        else:
            task.pop("blockedReason", None)
        if target in {"OPEN", "READY", "DONE", "CANCELLED"}:
            task["execution"] = None
        _append_history(task, target, args.actor, args.reason, evidence)
        return f"Moved {args.ticket_id} to {target}."
    return _mutate(apply)


def build_parser() -> argparse.ArgumentParser:
    parser = argparse.ArgumentParser(description=__doc__)
    subparsers = parser.add_subparsers(dest="command", required=True)
    validate_parser = subparsers.add_parser("validate", help="validate registry against schema and rules")
    validate_parser.add_argument("--check-github", action="store_true",
                                 help="also verify PR heads and merges against GitHub (needs gh)")
    validate_parser.set_defaults(func=command_validate)
    list_parser = subparsers.add_parser("list", help="list tickets")
    list_parser.add_argument("--status", choices=sorted(TASK_STATUSES))
    list_parser.add_argument("--feature")
    list_parser.add_argument("--priority", choices=sorted(PRIORITIES))
    list_parser.add_argument("--readiness", choices=sorted(READINESS))
    list_parser.add_argument("--category", choices=sorted(CATEGORIES))
    list_parser.add_argument("--assignee")
    list_parser.add_argument("--available", action="store_true", help="READY tickets whose required tickets are all DONE")
    list_parser.set_defaults(func=command_list)
    show_parser = subparsers.add_parser("show", help="inspect one ticket with dependency state and revision")
    show_parser.add_argument("ticket_id")
    show_parser.add_argument("--json", action="store_true")
    show_parser.set_defaults(func=command_show)
    next_parser = subparsers.add_parser("next-id", help="show the next unallocated ID candidate")
    next_parser.add_argument("--category", required=True)
    next_parser.set_defaults(func=command_next_id)
    render_parser = subparsers.add_parser("render", help="render or check TICKETS.md")
    render_parser.add_argument("--check", action="store_true")
    render_parser.set_defaults(func=command_render)

    create_parser = subparsers.add_parser("create", help="create an OPEN ticket with the next sequence number")
    create_parser.add_argument("--title", required=True)
    create_parser.add_argument("--feature", required=True)
    create_parser.add_argument("--category", required=True)
    create_parser.add_argument("--priority", choices=sorted(PRIORITIES), default="P2")
    create_parser.add_argument("--readiness", choices=sorted(READINESS), default="NEEDS_DEFINITION")
    create_parser.add_argument("--objective", required=True)
    create_parser.add_argument("--scope", action="append", required=True)
    create_parser.add_argument("--out-of-scope", action="append")
    create_parser.add_argument("--acceptance", action="append", required=True)
    create_parser.add_argument("--requires", action="append", help="prerequisite ticket ID (repeatable)")
    create_parser.add_argument("--source", action="append")
    create_parser.add_argument("--trigger")
    create_parser.add_argument("--actor", required=True)
    create_parser.set_defaults(func=command_create)

    claim_parser = subparsers.add_parser("claim", help="claim a READY task for an existing isolated worktree")
    claim_parser.add_argument("ticket_id")
    claim_parser.add_argument("--actor", required=True)
    claim_parser.add_argument("--mode", choices=["human", "agent", "pair"], required=True)
    claim_parser.add_argument("--branch", required=True)
    claim_parser.add_argument("--worktree", required=True)
    claim_parser.add_argument("--expected-revision", type=int, required=True,
                              help="ticket revision from `show`; the claim fails if the registry moved on")
    claim_parser.add_argument("--upstream-ref", help="e.g. origin/main: refuse if that ref disagrees about the ticket")
    claim_parser.add_argument("--skip-worktree-check", action="store_true")
    claim_parser.set_defaults(func=command_claim)

    note_parser = subparsers.add_parser("note", help="append a progress note without changing status")
    note_parser.add_argument("ticket_id")
    note_parser.add_argument("--actor", required=True)
    note_parser.add_argument("--text", required=True)
    note_parser.add_argument("--expected-revision", type=int, required=True)
    note_parser.set_defaults(func=command_note)

    transition_parser = subparsers.add_parser("transition", help="apply a validated lifecycle transition")
    transition_parser.add_argument("ticket_id")
    transition_parser.add_argument("--to", choices=sorted(TASK_STATUSES - {"IN_PROGRESS"}), required=True)
    transition_parser.add_argument("--actor", required=True)
    transition_parser.add_argument("--reason", required=True)
    transition_parser.add_argument("--expected-revision", type=int, required=True)
    transition_parser.add_argument("--evidence", action="append")
    transition_parser.add_argument("--pr-url")
    transition_parser.add_argument("--head-sha")
    transition_parser.add_argument("--merged-sha")
    transition_parser.add_argument("--summary")
    transition_parser.add_argument("--blocker")
    transition_parser.add_argument("--verify-github", action="store_true",
                                   help="check PR head (IN_REVIEW) or merge commit (DONE) via gh")
    transition_parser.add_argument("--self-accept", action="store_true",
                                   help="allow the implementing actor to accept; recorded in evidence")
    transition_parser.set_defaults(func=command_transition)
    return parser


def main(argv: list[str] | None = None) -> int:
    args = build_parser().parse_args(argv)
    return args.func(args)


if __name__ == "__main__":
    raise SystemExit(main())
