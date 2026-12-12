#!/usr/bin/env bash
# Applies tools/ci/branch-protection-main.json to main (requires repository admin).
# Single-owner configuration: a pull request and all CI checks are required, but no approving review and no code-owner review
# (GitHub does not let an author approve their own PR). When a second maintainer exists, set required_approving_review_count to 1
# and require_code_owner_reviews to true so .github/CODEOWNERS is enforced.
set -euo pipefail
repo="${1:-Camilleus/project-imperium}"
gh api -X PUT "repos/${repo}/branches/main/protection" --input "$(dirname "$0")/branch-protection-main.json"
