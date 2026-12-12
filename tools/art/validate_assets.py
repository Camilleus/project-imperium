#!/usr/bin/env python3
"""Validates runtime art assets against docs/ASSET_PIPELINE.md (naming, placement, sidecar, texture size)."""
import json
import re
import struct
import sys
from pathlib import Path

PREFIXES = {"bld", "lmk", "prp", "unt", "mat", "tex", "vfx"}
NAME_RE = re.compile(r"^(" + "|".join(sorted(PREFIXES)) + r")_[a-z0-9]+(_[a-z0-9]+)*$")
FORBIDDEN = {".fbx", ".blend", ".psd", ".kra", ".obj", ".tga", ".jpg", ".jpeg"}
MESH_EXT = {".glb"}
REQUIRED = {"id", "world", "class", "provenance", "source"}
PROVENANCE = {"handmade", "ai-assisted", "purchased", "cc0"}
MAX_TEXTURE = 2048


def png_size(path: Path) -> tuple[int, int]:
    with path.open("rb") as f:
        head = f.read(24)
    if head[:8] != b"\x89PNG\r\n\x1a\n":
        raise ValueError("not a PNG")
    return struct.unpack(">II", head[16:24])


def validate(root: Path) -> list[str]:
    errors: list[str] = []
    runtime = root / "assets" / "runtime"
    if not runtime.exists():
        runtime = root / "client" / "Imperium.Client" / "assets" / "runtime"
    if not runtime.exists():
        return errors
    for path in sorted(p for p in runtime.rglob("*") if p.is_file()):
        rel = path.relative_to(runtime).as_posix()
        stem = path.name.split(".")[0]
        suffix = path.suffix.lower()
        if path.name.endswith((".import", ".uid")) or path.name in {"library.tres", "profile.tres"}:
            continue
        if suffix in FORBIDDEN:
            errors.append(f"{rel}: format {suffix} is not allowed in runtime")
            continue
        if path.name.endswith(".asset.json"):
            try:
                meta = json.loads(path.read_text(encoding="utf-8"))
            except json.JSONDecodeError as e:
                errors.append(f"{rel}: invalid JSON ({e})")
                continue
            missing = REQUIRED - meta.keys()
            if missing:
                errors.append(f"{rel}: missing fields {sorted(missing)}")
            if meta.get("provenance") not in PROVENANCE:
                errors.append(f"{rel}: provenance must be one of {sorted(PROVENANCE)}")
            continue
        if not NAME_RE.match(re.sub(r"(_lod\d)$", "", stem)):
            errors.append(f"{rel}: name must be <prefix>_<snake_case> with prefix in {sorted(PREFIXES)}")
        if suffix in MESH_EXT and not path.with_name(stem + ".asset.json").exists():
            errors.append(f"{rel}: missing sidecar {stem}.asset.json")
        if suffix == ".png":
            try:
                w, h = png_size(path)
            except ValueError as e:
                errors.append(f"{rel}: {e}")
                continue
            if max(w, h) > MAX_TEXTURE:
                errors.append(f"{rel}: texture {w}x{h} exceeds {MAX_TEXTURE}")
    return errors


if __name__ == "__main__":
    problems = validate(Path(sys.argv[1] if len(sys.argv) > 1 else "."))
    for p in problems:
        print(p)
    print(f"{len(problems)} problem(s)")
    sys.exit(1 if problems else 0)
