#!/usr/bin/env bash
# Applies tools/ci/branch-protection-main.json to main. Requires repository admin; run manually, after the first green CI run
# (required checks must exist). With a single owner, "required_approving_review_count": 1 blocks self-merge unless a second
# collaborator exists or enforce_admins is set to false; decide that before applying.
set -euo pipefail
repo="${1:-Camilleus/project-imperium}"
gh api -X PUT "repos/${repo}/branches/main/protection" --input "$(dirname "$0")/branch-protection-main.json"
