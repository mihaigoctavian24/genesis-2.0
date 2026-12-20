#!/usr/bin/env bash
# Lints GitHub Actions workflows with actionlint from an image pinned by version and digest.
# Bump IMAGE by hand when a new actionlint release is wanted; Dependabot does not watch this file.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
IMAGE="rhysd/actionlint:1.7.12@sha256:b1934ee5f1c509618f2508e6eb47ee0d3520686341fec936f3b79331f9315667"

cd "$ROOT"
if [ "$#" -eq 0 ]; then
  set -- .github/workflows/*.yml
fi

docker run --rm -v "$ROOT:/repo" -w /repo "$IMAGE" "$@"
