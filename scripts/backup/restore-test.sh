#!/usr/bin/env bash
# Automated restore test (F4-0098): proves the backup PROCEDURE end to end on synthetic data, with the same helpers the daily backup uses.
#   migrate + seed a database -> pg_dump -> encrypt (age) -> decrypt -> pg_restore into a SECOND, fresh server -> run the migrator -> check
#   schema_migrations with hashes, RLS with the application credential, the audit chain of each organization and the row counts.
# Usage:   scripts/backup/restore-test.sh                 one clean run
#          scripts/backup/restore-test.sh --fault NAME    one run with a damaged copy (it must FAIL): flip-ciphertext, truncate-ciphertext,
#                                                          corrupt-dump, truncate-dump, tamper-audit, disable-rls, null-checksum
#          scripts/backup/restore-test.sh --self-test     the clean run (must pass) + every fault (each must fail at the expected step)
# Needs: docker, dotnet (the SDK of global.json), bash. Nothing else is installed: PostgreSQL and age run from pinned images.
# Exit: 0 = passed (for --fault: 0 would be a BUG, the damaged copy was accepted), 1 = failed, 2 = bad usage.
# The databases, the age key and the dumps are synthetic and live in a temp directory that is removed at the end. No real data, no real secret.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
# shellcheck source=lib.sh
. "$ROOT/scripts/backup/lib.sh"

FAULTS=(flip-ciphertext truncate-ciphertext corrupt-dump truncate-dump tamper-audit disable-rls null-checksum)
MODE=run
FAULT=none
case "${1:-}" in
  '') ;;
  --self-test) MODE=self-test ;;
  --fault) MODE=run; FAULT="${2:-}"; [[ " ${FAULTS[*]} " == *" $FAULT "* ]] || { echo "unknown fault '$FAULT' (one of: ${FAULTS[*]})" >&2; exit 2; } ;;
  *) echo "usage: $0 [--fault NAME | --self-test]" >&2; exit 2 ;;
esac

WORK="$(mktemp -d)"
RUN_ID="f4t-restore-$$"
STARTED=()
cleanup() {
  for name in "${STARTED[@]:-}"; do [ -n "$name" ] && docker rm -f "$name" >/dev/null 2>&1 || true; done
  rm -rf "$WORK"
}
trap cleanup EXIT

PASSWORD="$(openssl rand -hex 16)"
APP_PASSWORD="$(openssl rand -hex 16)"
OPERATOR_PASSWORD="$(openssl rand -hex 16)"

start_server() { # name -> sets <name>_PORT
  local name="$1"
  docker run -d --name "$name" -e POSTGRES_PASSWORD="$PASSWORD" -p 127.0.0.1::5432 "$PG_IMAGE" >/dev/null
  STARTED+=("$name")
  for _ in $(seq 1 60); do
    docker exec "$name" pg_isready -U postgres -h 127.0.0.1 >/dev/null 2>&1 && return 0
    sleep 1
  done
  echo "server $name did not become ready" >&2; return 1
}
host_port() { docker port "$1" 5432/tcp | head -1 | sed 's/.*://'; }
psql_in() { docker exec -e PGPASSWORD="$PASSWORD" "$1" psql -X -q -v ON_ERROR_STOP=1 -h 127.0.0.1 -U postgres -d "$2" -c "$3"; }

echo "build: compiling the migrator and the check console"
BIN="$WORK/bin"
dotnet build "$ROOT/backend/src/Infrastructure/Migrator/Flow4Tech.Infrastructure.Migrator.csproj" -c Release -o "$BIN/migrator" -m:2 -v q --nologo >/dev/null
dotnet publish "$ROOT/backend/src/Api/Flow4Tech.Api.csproj" -c Release -o "$BIN/api" -m:2 -v q --nologo >/dev/null
dotnet build "$ROOT/backend/tests/RestoreCheck/Flow4Tech.RestoreCheck.csproj" -c Release -o "$BIN/check" -m:2 -v q --nologo >/dev/null
build_age_image
docker run --rm "$AGE_TAG" -c 'age-keygen' >"$WORK/identity.txt" 2>/dev/null
RECIPIENT="$(docker run --rm -i "$AGE_TAG" -c 'age-keygen -y' <"$WORK/identity.txt")"

start_server "$RUN_ID-src"
start_server "$RUN_ID-dst"
SRC_PORT="$(host_port "$RUN_ID-src")"; DST_PORT="$(host_port "$RUN_ID-dst")"
export MIGRATIONS_DIR="$ROOT/backend/migrations"

CURRENT_STEP=setup
step() { CURRENT_STEP="$1"; echo "step: $1"; }

# run_case <fault> <index>: one full cycle in fresh databases. Prints "FAILED_STEP=<step>" on failure.
run_case() {
  local fault="$1" n="$2" db="flow4tech_$2" dir="$WORK/case-$2"
  mkdir -p "$dir"
  local t0; t0="$(now)"
  # Owner credential = the cluster superuser, like Railway's `postgres` (pg_dump and pg_restore must see and write FORCE RLS tables, which only a role with BYPASSRLS does).
  local src_owner="postgres://postgres:$PASSWORD@127.0.0.1:$SRC_PORT/$db" src_app="postgres://flow4tech_app:$APP_PASSWORD@127.0.0.1:$SRC_PORT/$db"
  local dst_owner="postgres://postgres:$PASSWORD@127.0.0.1:$DST_PORT/$db" dst_app="postgres://flow4tech_app:$APP_PASSWORD@127.0.0.1:$DST_PORT/$db"

  step "prepare source (migrate, seed)"
  psql_in "$RUN_ID-src" postgres "CREATE DATABASE $db"
  MIGRATION_DATABASE_URL="$src_owner" DATABASE_URL="$src_app" APP_DB_PASSWORD="$APP_PASSWORD" OPERATOR_DB_PASSWORD="$OPERATOR_PASSWORD" dotnet "$BIN/migrator/Flow4Tech.Migrator.dll" >"$dir/migrate-src.log"
  RESTORE_SEED_OWNER_URL="$src_owner" RESTORE_SEED_APP_URL="$src_app" dotnet "$BIN/check/Flow4Tech.RestoreCheck.dll" seed
  if [ "$fault" = tamper-audit ]; then
    psql_in "$RUN_ID-src" "$db" "UPDATE auditoria_registros SET resultado = 'falha' WHERE sequencia = 3 AND organizacao_id = '0197c000-0000-7000-8000-00000000000a'"
  fi

  step "dump"
  local t_dump; t_dump="$(now)"
  PG_NETWORK_ARGS=(--network "container:$RUN_ID-src")
  SRC_URL="postgres://postgres:$PASSWORD@127.0.0.1:5432/$db" # seen from inside the container's network namespace
  check_server_major SRC_URL
  dump_database SRC_URL "$dir/db.dump"

  step "encrypt"
  age_encrypt "$RECIPIENT" "$dir/db.dump" "$dir/db.dump.age"
  case "$fault" in
    flip-ciphertext) printf '\377\377\377\377' | dd of="$dir/db.dump.age" bs=1 seek=$(( $(wc -c <"$dir/db.dump.age") / 2 )) conv=notrunc 2>/dev/null ;;
    truncate-ciphertext) head -c $(( $(wc -c <"$dir/db.dump.age") / 2 )) "$dir/db.dump.age" >"$dir/cut" && mv "$dir/cut" "$dir/db.dump.age" ;;
  esac
  rm -f "$dir/db.dump"

  step "decrypt"
  age_decrypt "$WORK/identity.txt" "$dir/db.dump.age" "$dir/restored.dump"
  case "$fault" in
    corrupt-dump) printf '\377\377\377\377\377\377\377\377' | dd of="$dir/restored.dump" bs=1 seek=$(( $(wc -c <"$dir/restored.dump") / 2 )) conv=notrunc 2>/dev/null ;;
    truncate-dump) head -c $(( $(wc -c <"$dir/restored.dump") / 2 )) "$dir/restored.dump" >"$dir/cut" && mv "$dir/cut" "$dir/restored.dump" ;;
  esac

  step "restore into a fresh server"
  local t_restore; t_restore="$(now)"
  psql_in "$RUN_ID-dst" postgres "CREATE DATABASE $db"
  # The dump has no roles: the roles the grants point at (application and operator console, F4-0250) are created first (migration 0001 would do it on a database that is migrated, not restored).
  psql_in "$RUN_ID-dst" "$db" "DO \$\$ BEGIN IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'flow4tech_app') THEN CREATE ROLE flow4tech_app NOLOGIN; END IF; IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'flow4tech_operador') THEN CREATE ROLE flow4tech_operador NOLOGIN; END IF; END \$\$"
  PG_NETWORK_ARGS=(--network "container:$RUN_ID-dst")
  DST_URL="postgres://postgres:$PASSWORD@127.0.0.1:5432/$db"
  # shellcheck disable=SC2016 # the variable must expand inside the container, from its environment
  pg_url_run DST_URL sh -c 'exec pg_restore --no-owner --exit-on-error --dbname "$PGDATABASE"' <"$dir/restored.dump"
  case "$fault" in
    # RLS switched off on a table the checks do not probe with data (it is empty: only the flags and policies reveal it).
    disable-rls) psql_in "$RUN_ID-dst" "$db" "ALTER TABLE comandas DISABLE ROW LEVEL SECURITY" ;;
    # The migrator FILLS a missing checksum from the file on first sight, so it would hide this: only the journal step before it can see it.
    null-checksum) psql_in "$RUN_ID-dst" "$db" "UPDATE schema_migrations SET checksum = NULL WHERE version = '0260_resumo_do_dia'" ;;
  esac

  step "journal compared with the source BEFORE the migrator"
  RESTORE_SOURCE_OWNER_URL="$src_owner" RESTORE_TARGET_OWNER_URL="$dst_owner" dotnet "$BIN/check/Flow4Tech.RestoreCheck.dll" journal

  step "migrator run on the copy"
  MIGRATION_DATABASE_URL="$dst_owner" DATABASE_URL="$dst_app" APP_DB_PASSWORD="$APP_PASSWORD" OPERATOR_DB_PASSWORD="$OPERATOR_PASSWORD" dotnet "$BIN/migrator/Flow4Tech.Migrator.dll"

  # The dump carries no role memberships: the console works on the copy only if the migrator gave flow4tech_operador back its membership in flow4tech_app (F4-0250).
  step "operator console on the copy"
  OPERATOR_DATABASE_URL="postgres://flow4tech_operador:$OPERATOR_PASSWORD@127.0.0.1:$DST_PORT/$db" ASPNETCORE_ENVIRONMENT=Testing Flow4Tech__Tokens__AppKey="$APP_PASSWORD$APP_PASSWORD" \
    dotnet "$BIN/api/Flow4Tech.Api.dll" operar reativar-organizacao --operador restore.test --organizacao 0197c000-0000-7000-8000-00000000000a

  step "verify (migrations, RLS, audit chain, row counts)"
  RESTORE_SOURCE_OWNER_URL="$src_owner" RESTORE_TARGET_OWNER_URL="$dst_owner" RESTORE_TARGET_APP_URL="$dst_app" dotnet "$BIN/check/Flow4Tech.RestoreCheck.dll" verify

  local t1; t1="$(now)"
  echo "timing: dump+encrypt+decrypt $(( t_restore - t_dump ))s, restore+migrator+verify $(( t1 - t_restore ))s, whole cycle $(( t1 - t0 ))s; dump $(wc -c <"$dir/restored.dump") bytes, encrypted $(wc -c <"$dir/db.dump.age") bytes"
}

# Runs one case in a subshell and leaves its exit status in RC and the failing step in $WORK/failed-step. Never call it inside `if`/`||`/`&&`:
# bash ignores `set -e` for everything below a condition, and a failing step would not stop the case.
attempt() {
  rm -f "$WORK/failed-step"
  set +e
  ( set -eE; trap 'echo "$CURRENT_STEP" >"$WORK/failed-step"' ERR; run_case "$1" "$2" )
  RC=$?
  set -e
}

if [ "$MODE" = run ]; then
  attempt "$FAULT" 1
  if [ "$RC" -eq 0 ]; then
    [ "$FAULT" = none ] && { echo "restore test: PASSED"; exit 0; }
    echo "restore test: BUG, the damaged copy ($FAULT) was ACCEPTED" >&2; exit 1
  fi
  echo "restore test: FAILED at step '$(cat "$WORK/failed-step" 2>/dev/null || echo unknown)' (fault: $FAULT)"
  exit 1
fi

# --self-test: the clean run passes; every fault fails, at the step that is supposed to catch it.
# Step expected to catch each fault (a regex). A function, not an associative array: macOS ships bash 3.2.
expected_step() {
  case "$1" in
    flip-ciphertext | truncate-ciphertext) echo '^decrypt' ;;
    corrupt-dump | truncate-dump) echo '^restore into' ;;
    disable-rls) echo '^verify' ;;
    null-checksum) echo '^journal' ;;
    tamper-audit) echo '^verify' ;;
  esac
}
T0="$(now)"
attempt none 0
[ "$RC" -eq 0 ] || { echo "self-test: the CLEAN run failed at '$(cat "$WORK/failed-step" 2>/dev/null)'" >&2; exit 1; }
CLEAN_SECONDS=$(( $(now) - T0 ))
i=1
for fault in "${FAULTS[@]}"; do
  attempt "$fault" "$i" >"$WORK/fault-$i.log" 2>&1
  if [ "$RC" -eq 0 ]; then
    echo "self-test: fault '$fault' was ACCEPTED, the restore test cannot catch it" >&2; exit 1
  fi
  failed="$(cat "$WORK/failed-step" 2>/dev/null || echo unknown)"
  want="$(expected_step "$fault")"
  if ! [[ "$failed" =~ $want ]]; then
    echo "self-test: fault '$fault' failed at '$failed', expected '$want'" >&2; tail -5 "$WORK/fault-$i.log" >&2; exit 1
  fi
  echo "self-test: fault '$fault' rejected at step '$failed' (as expected)"
  i=$((i + 1))
done
echo "self-test: PASSED (clean cycle ${CLEAN_SECONDS}s, ${#FAULTS[@]} damaged copies rejected, total $(( $(now) - T0 ))s)"
