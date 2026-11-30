#!/usr/bin/env bash
# Full clean re-capture: resets ONLY the f4visual stack, re-seeds, rebuilds the front, shoots every pair and rewrites manifest.json.
#   recapture.sh            full run
#   recapture.sh 20- 45-    only those ids, on the data already there (screens 110+ change data: they need a full run)
set -euo pipefail
S="$(cd "$(dirname "$0")" && pwd)"
export F4V_OUT="${F4V_OUT:-${TMPDIR:-/tmp}/f4visual}"
F4V_OUT="${F4V_OUT%/}"
mkdir -p "$F4V_OUT/seed-out"
if [ $# -eq 0 ]; then
  "$S/stack.sh" down
  "$S/stack.sh" up
  "$S/preview.sh" stop 2>/dev/null || true
  "$S/preview.sh" build
  "$S/preview.sh" start
  curl -sf --retry 20 --retry-delay 1 --retry-connrefused -o /dev/null http://127.0.0.1:4399/salao
  (cd "$S" && node seed-data.mjs)
  rm -rf "$F4V_OUT/results.json" "$F4V_OUT/app" "$F4V_OUT/proto"
fi
(cd "$S" && node capture.mjs "$@" && node sheet.mjs d light 4 && node sheet.mjs p light 6 && node sheet.mjs d dark 4 && node sheet.mjs p dark 6)
