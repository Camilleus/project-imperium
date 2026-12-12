#!/usr/bin/env bash
# Usage: ./run.sh [godot args after --]   e.g. ./run.sh --shot=out.png --view=B --profile=beyond
# Env: GODOT (path to Godot 4.7.2 mono binary), DOTNET_ROOT (if dotnet is not on PATH)
set -euo pipefail
cd "$(dirname "$0")"
GODOT="${GODOT:-$HOME/imperium-tools/godot-4.7.2/Godot_v4.7.2-stable_mono_linux_x86_64/Godot_v4.7.2-stable_mono_linux.x86_64}"
dotnet build -v q --nologo >/dev/null
exec "$GODOT" --path . --resolution 1600x900 -- "$@"
