#!/usr/bin/env bash
# Serves the production build the way the image does (`node server.js` from the standalone output), so CI
# measures the shipped server rather than `next start`, which `output: "standalone"` does not support.
# Usage: scripts/start-standalone.sh [port]  (run after `npm run build`)
set -euo pipefail

cd "$(dirname "${BASH_SOURCE[0]}")/.."
standalone=.next/standalone

rm -rf "$standalone/.next/static" "$standalone/public"
cp -R .next/static "$standalone/.next/static"
cp -R public "$standalone/public"

export PORT="${1:-3000}"
export HOSTNAME=127.0.0.1
export NODE_ENV=production
exec node "$standalone/server.js"
