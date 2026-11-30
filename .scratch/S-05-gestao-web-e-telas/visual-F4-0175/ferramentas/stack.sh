#!/usr/bin/env bash
# Throwaway visual-audit stack. Usage: stack.sh up|down|ps|logs [service]
set -euo pipefail
S="$(cd "$(dirname "$0")" && pwd)"
export F4V_OUT="${F4V_OUT:-${TMPDIR:-/tmp}/f4visual}"
F4V_OUT="${F4V_OUT%/}"
mkdir -p "$F4V_OUT/seed-out"
cd "$S/../../../.."
dc() { docker compose -p f4visual -f docker-compose.yml -f "$S/compose.f4visual.yml" --profile e2e "$@"; }
case "${1:-up}" in
  up)   dc up -d --build api && dc build seed && dc run --rm seed ;;
  down) dc down -v ;;
  ps)   dc ps -a ;;
  logs) dc logs --tail 100 "${2:-api}" ;;
  *)    dc "$@" ;;
esac
