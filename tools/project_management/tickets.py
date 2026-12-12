#!/usr/bin/env python3
"""Validate, query and update the canonical TEON ticket registry."""

from __future__ import annotations

import argparse
from datetime import date
import json
import os
import re
import sys
import tempfile
from pathlib import Path
from typing import Any


ROOT = Path(__file__).resolve().parents[2]
REGISTRY_PATH = ROOT / "docs" / "project-management" / "ticket-registry.json"
SCHEMA_PATH = ROOT / "docs" / "project-management" / "schemas" / "ticket-registry.schema.json"
DASHBOARD_PATH = ROOT / "docs" / "project-management" / "TICKETS.md"
ID_PATTERN = re.compile(r"^TEON-([0-9]{4})-(LW|LR|W|R|H|M|S|D|T|A|F|P)$")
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
    if not isinstance(registry, dict):
        return ["registry root must be an object"]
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
    elif policy.get("pattern") != r"^TEON-[0-9]{4}-(?:LW|LR|W|R|H|M|S|D|T|A|F|P)$":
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
            errors.append(f"{location}.id must match TEON-NNNN-X")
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
    visited: set[str] = set()
    active: set[str] = set()

    def visit(ticket_id: str) -> None:
        if ticket_id in active:
            errors.append(f"dependency cycle includes {ticket_id}")
            return
        if ticket_id in visited:
            return
        active.add(ticket_id)
        for prerequisite in graph.get(ticket_id, []):
            visit(prerequisite)
        active.remove(ticket_id)
        visited.add(ticket_id)

    for ticket_id in graph:
        visit(ticket_id)
    return errors


def _task_sort_key(task: dict[str, Any]) -> tuple[int, str]:
    match = ID_PATTERN.fullmatch(str(task.get("id", "")))
    return (int(match.group(1)) if match else 10000, str(task.get("id", "")))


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


def command_validate(_: argparse.Namespace) -> int:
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
    print(f"Ticket registry valid: {len(registry['tasks'])} tasks, {len(registry['features'])} features, {len(registry['epics'])} epics.")
    return 0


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
    for task in tasks:
        print(f"{task['id']}\t{task['status']}\t{task['readiness']}\t{task['priority']}\t{task['title']}")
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
    if candidate > 9999:
        print("ERROR: TEON task ID sequence is exhausted.", file=sys.stderr)
        return 1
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


def _append_history(task: dict[str, Any], new_status: str, actor: str, reason: str, evidence: list[str]) -> None:
    old_status = task["status"]
    if new_status not in TRANSITIONS.get(old_status, set()):
        raise ValueError(f"transition {old_status} -> {new_status} is not allowed")
    task["history"].append({
        "from": old_status,
        "to": new_status,
        "at": date.today().isoformat(),
        "actor": actor,
        "reason": reason,
        "evidence": evidence,
    })
    task["status"] = new_status
    task["updatedOn"] = date.today().isoformat()


def command_claim(args: argparse.Namespace) -> int:
    try:
        registry = load_json(REGISTRY_PATH)
        schema = load_json(SCHEMA_PATH)
    except ValueError as error:
        print(error, file=sys.stderr)
        return 1
    errors = validate_registry(registry, schema)
    if errors:
        print("ERROR: registry is invalid; refusing to modify it.", file=sys.stderr)
        for error in errors:
            print(f"  {error}", file=sys.stderr)
        return 1
    task = next((item for item in registry["tasks"] if item["id"] == args.ticket_id), None)
    if task is None:
        print(f"ERROR: unknown ticket {args.ticket_id}", file=sys.stderr)
        return 2
    if task["status"] != "READY":
        print(f"ERROR: only READY tickets can be claimed (current: {task['status']}).", file=sys.stderr)
        return 2
    blocked = [
        dependency["taskId"]
        for dependency in task["dependencies"]
        if dependency["relation"] == "requires"
        and next(item for item in registry["tasks"] if item["id"] == dependency["taskId"])["status"] != "DONE"
    ]
    if blocked:
        print(f"ERROR: required tickets are not DONE: {', '.join(blocked)}", file=sys.stderr)
        return 2
    task["execution"] = {
        "actor": args.actor,
        "mode": args.mode,
        "branch": args.branch,
        "worktree": args.worktree,
    }
    try:
        _append_history(task, "IN_PROGRESS", args.actor, "Claimed for isolated execution.", [])
    except ValueError as error:
        print(f"ERROR: {error}", file=sys.stderr)
        return 2
    errors = validate_registry(registry, schema)
    if errors:
        print("ERROR: claim would make the registry invalid.", file=sys.stderr)
        for error in errors:
            print(f"  {error}", file=sys.stderr)
        return 1
    write_atomic(REGISTRY_PATH, json.dumps(registry, indent=2, ensure_ascii=False) + "\n")
    print(f"Claimed {args.ticket_id} for {args.actor}.")
    return 0


def command_transition(args: argparse.Namespace) -> int:
    try:
        registry = load_json(REGISTRY_PATH)
        schema = load_json(SCHEMA_PATH)
    except ValueError as error:
        print(error, file=sys.stderr)
        return 1
    errors = validate_registry(registry, schema)
    if errors:
        print("ERROR: registry is invalid; refusing to modify it.", file=sys.stderr)
        for error in errors:
            print(f"  {error}", file=sys.stderr)
        return 1
    task = next((item for item in registry["tasks"] if item["id"] == args.ticket_id), None)
    if task is None:
        print(f"ERROR: unknown ticket {args.ticket_id}", file=sys.stderr)
        return 2
    target = args.to
    if target == "IN_PROGRESS":
        print("ERROR: use `claim` to enter IN_PROGRESS with execution metadata.", file=sys.stderr)
        return 2
    evidence = args.evidence or []
    if target == "READY":
        if task["readiness"] != "SPECIFIED":
            print("ERROR: only SPECIFIED tickets can become READY.", file=sys.stderr)
            return 2
        for dependency in task["dependencies"]:
            if dependency["relation"] == "requires":
                prerequisite = next(item for item in registry["tasks"] if item["id"] == dependency["taskId"])
                if prerequisite["status"] != "DONE":
                    print(f"ERROR: prerequisite {prerequisite['id']} is not DONE.", file=sys.stderr)
                    return 2
    if target == "IN_REVIEW":
        if not args.pr_url or not re.fullmatch(r"[0-9a-f]{40}", args.head_sha or ""):
            print("ERROR: IN_REVIEW requires --pr-url and a full --head-sha.", file=sys.stderr)
            return 2
        if not any(link.get("url") == args.pr_url for link in task["links"]):
            task["links"].append({"label": "PR under review", "url": args.pr_url, "sha": args.head_sha})
        else:
            for link in task["links"]:
                if link.get("url") == args.pr_url:
                    link["sha"] = args.head_sha
    if target == "DONE":
        if task["status"] != "IN_REVIEW":
            print("ERROR: only IN_REVIEW work can become DONE.", file=sys.stderr)
            return 2
        if not re.fullmatch(r"[0-9a-f]{40}", args.merged_sha or "") or not evidence:
            print("ERROR: DONE requires --merged-sha and at least one --evidence reference.", file=sys.stderr)
            return 2
        task["mergedCommit"] = args.merged_sha
        task["completionSummary"] = args.summary or args.reason
        task["links"].append({"label": "Integrated merge commit", "url": evidence[0], "sha": args.merged_sha})
        evidence.append(f"merge:{args.merged_sha}")
    if target == "BLOCKED":
        if not args.blocker:
            print("ERROR: BLOCKED requires --blocker with the concrete reason or blocker ticket.", file=sys.stderr)
            return 2
        task["blockedReason"] = args.blocker
    if target != "BLOCKED":
        task.pop("blockedReason", None)
    if target in {"OPEN", "READY", "DONE", "CANCELLED"}:
        task["execution"] = None
    try:
        _append_history(task, target, args.actor, args.reason, evidence)
    except ValueError as error:
        print(f"ERROR: {error}", file=sys.stderr)
        return 2
    errors = validate_registry(registry, schema)
    if errors:
        print("ERROR: transition would make the registry invalid.", file=sys.stderr)
        for error in errors:
            print(f"  {error}", file=sys.stderr)
        return 1
    write_atomic(REGISTRY_PATH, json.dumps(registry, indent=2, ensure_ascii=False) + "\n")
    print(f"Moved {args.ticket_id} to {target}.")
    return 0


def build_parser() -> argparse.ArgumentParser:
    parser = argparse.ArgumentParser(description=__doc__)
    subparsers = parser.add_subparsers(dest="command", required=True)
    validate_parser = subparsers.add_parser("validate", help="validate registry and schema")
    validate_parser.set_defaults(func=command_validate)
    list_parser = subparsers.add_parser("list", help="list tickets")
    list_parser.add_argument("--status", choices=sorted(TASK_STATUSES))
    list_parser.add_argument("--feature")
    list_parser.add_argument("--priority", choices=sorted(PRIORITIES))
    list_parser.set_defaults(func=command_list)
    next_parser = subparsers.add_parser("next-id", help="show the next unallocated ID candidate")
    next_parser.add_argument("--category", required=True)
    next_parser.set_defaults(func=command_next_id)
    render_parser = subparsers.add_parser("render", help="render or check TICKETS.md")
    render_parser.add_argument("--check", action="store_true")
    render_parser.set_defaults(func=command_render)
    claim_parser = subparsers.add_parser("claim", help="claim a READY task in an isolated worktree")
    claim_parser.add_argument("ticket_id")
    claim_parser.add_argument("--actor", required=True)
    claim_parser.add_argument("--mode", choices=["human", "agent", "pair"], required=True)
    claim_parser.add_argument("--branch", required=True)
    claim_parser.add_argument("--worktree", required=True)
    claim_parser.set_defaults(func=command_claim)
    transition_parser = subparsers.add_parser("transition", help="apply a validated lifecycle transition")
    transition_parser.add_argument("ticket_id")
    transition_parser.add_argument("--to", choices=sorted(TASK_STATUSES - {"IN_PROGRESS"}), required=True)
    transition_parser.add_argument("--actor", required=True)
    transition_parser.add_argument("--reason", required=True)
    transition_parser.add_argument("--evidence", action="append")
    transition_parser.add_argument("--pr-url")
    transition_parser.add_argument("--head-sha")
    transition_parser.add_argument("--merged-sha")
    transition_parser.add_argument("--summary")
    transition_parser.add_argument("--blocker")
    transition_parser.set_defaults(func=command_transition)
    return parser


def main(argv: list[str] | None = None) -> int:
    args = build_parser().parse_args(argv)
    return args.func(args)


if __name__ == "__main__":
    raise SystemExit(main())
