"""Small JSON Schema (Draft 2020-12 subset) validator using only the standard library.

Unsupported keywords raise ``UnsupportedSchemaError`` so a schema can never be
silently under-enforced.
"""

from __future__ import annotations

from datetime import date
import re
from typing import Any

ANNOTATIONS = {"$schema", "$id", "title", "description", "$defs"}
SUPPORTED = ANNOTATIONS | {
    "type", "enum", "const", "pattern", "minLength", "minItems", "items",
    "properties", "required", "additionalProperties", "$ref", "anyOf", "format",
    "uniqueItems", "minimum",
}
DATE_PATTERN = re.compile(r"[0-9]{4}-[0-9]{2}-[0-9]{2}")


class UnsupportedSchemaError(ValueError):
    pass


def _type_matches(value: Any, name: str) -> bool:
    if name == "object":
        return isinstance(value, dict)
    if name == "array":
        return isinstance(value, list)
    if name == "string":
        return isinstance(value, str)
    if name == "integer":
        return isinstance(value, int) and not isinstance(value, bool)
    if name == "number":
        return isinstance(value, (int, float)) and not isinstance(value, bool)
    if name == "boolean":
        return isinstance(value, bool)
    if name == "null":
        return value is None
    raise UnsupportedSchemaError(f"unsupported type {name!r}")


def _resolve(root: dict[str, Any], reference: str) -> Any:
    if not reference.startswith("#/"):
        raise UnsupportedSchemaError(f"unsupported $ref {reference!r}")
    node: Any = root
    for part in reference[2:].split("/"):
        if not isinstance(node, dict) or part not in node:
            raise UnsupportedSchemaError(f"unresolvable $ref {reference!r}")
        node = node[part]
    return node


def _strict_end(pattern: str) -> str:
    """Python's ``$`` also matches before a trailing newline; JSON Schema's does not."""
    return pattern[:-1] + r"\Z" if pattern.endswith("$") and not pattern.endswith("\\$") else pattern


def _valid_date(text: str) -> bool:
    if not DATE_PATTERN.fullmatch(text):
        return False
    try:
        date.fromisoformat(text)
    except ValueError:
        return False
    return True


def validate(instance: Any, schema: dict[str, Any], root: dict[str, Any] | None = None,
             path: str = "$") -> list[str]:
    root = root if root is not None else schema
    errors: list[str] = []
    unknown = set(schema) - SUPPORTED
    if unknown:
        raise UnsupportedSchemaError(f"unsupported schema keywords at {path}: {sorted(unknown)}")
    if "$ref" in schema:
        errors.extend(validate(instance, _resolve(root, schema["$ref"]), root, path))
    if "anyOf" in schema:
        branches = [validate(instance, branch, root, path) for branch in schema["anyOf"]]
        if all(branches):
            errors.append(f"{path}: does not match any allowed shape")
    if "type" in schema:
        names = schema["type"] if isinstance(schema["type"], list) else [schema["type"]]
        if not any(_type_matches(instance, name) for name in names):
            errors.append(f"{path}: expected type {'|'.join(names)}, got {type(instance).__name__}")
            return errors
    if "const" in schema and (instance != schema["const"] or type(instance) is not type(schema["const"])):
        errors.append(f"{path}: must equal {schema['const']!r}")
    if "enum" in schema and not any(
        instance == option and type(instance) is type(option) for option in schema["enum"]
    ):
        errors.append(f"{path}: {instance!r} is not one of {schema['enum']}")
    if isinstance(instance, str):
        if "minLength" in schema and len(instance.strip()) < schema["minLength"]:
            errors.append(f"{path}: must contain at least {schema['minLength']} non-blank characters")
        if "pattern" in schema and not re.search(_strict_end(schema["pattern"]), instance):
            errors.append(f"{path}: {instance!r} does not match {schema['pattern']}")
        if schema.get("format") == "date" and not _valid_date(instance):
            errors.append(f"{path}: {instance!r} is not a valid YYYY-MM-DD date")
        elif schema.get("format") not in (None, "date"):
            raise UnsupportedSchemaError(f"unsupported format {schema['format']!r}")
    if isinstance(instance, (int, float)) and not isinstance(instance, bool) and "minimum" in schema:
        if instance < schema["minimum"]:
            errors.append(f"{path}: must be >= {schema['minimum']}")
    if isinstance(instance, list):
        if "minItems" in schema and len(instance) < schema["minItems"]:
            errors.append(f"{path}: must contain at least {schema['minItems']} item(s)")
        if schema.get("uniqueItems"):
            seen: set[str] = set()
            for item in instance:
                marker = repr(item)
                if marker in seen:
                    errors.append(f"{path}: contains duplicate items")
                    break
                seen.add(marker)
        if "items" in schema:
            for index, item in enumerate(instance):
                errors.extend(validate(item, schema["items"], root, f"{path}[{index}]"))
    if isinstance(instance, dict):
        for key in schema.get("required", []):
            if key not in instance:
                errors.append(f"{path}: missing required property {key!r}")
        properties = schema.get("properties", {})
        for key, value in instance.items():
            if key in properties:
                errors.extend(validate(value, properties[key], root, f"{path}.{key}"))
            elif schema.get("additionalProperties") is False:
                errors.append(f"{path}: unexpected property {key!r}")
            elif isinstance(schema.get("additionalProperties"), dict):
                errors.extend(validate(value, schema["additionalProperties"], root, f"{path}.{key}"))
    return errors
