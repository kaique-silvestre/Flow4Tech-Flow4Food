#!/usr/bin/env bash
# Rehearsal of the system OUTSIDE Railway, from an encrypted backup copy (F4-0258, runbook docs/runbooks/outra-nuvem.md).
#   synthetic source (migrated, owner that can log in + audit chains) -> pg_dump -> age -> [copy] -> decrypt -> fresh PostgreSQL -> roles -> pg_restore
#   -> journal check -> migrator (repository image) -> RestoreCheck verify -> API + front (repository images) + local TLS edge -> /health/ready,
#   the front, and a real login + refresh through the front's https origin.
# Usage:   scripts/outra-nuvem/ensaio.sh [--skip-build] [--keep]
#            --skip-build  reuse the images built by a previous run (flow4tech-ensaio-*:local); faster, but not a proof of the current commit
#            --keep        leave the stack running and print the https origin and how to remove it (the throwaway CA root is kept in the printed directory)
# Needs: docker (with compose v2), dotnet (the SDK of global.json, only to run the RestoreCheck console), curl, jq, openssl, bash. PostgreSQL and age run from
# the pinned images of scripts/backup/lib.sh. Nothing is installed on the host. No remote service, no Railway, no real data: every secret is generated per run.
# Own compose project (f4t-outra-nuvem) and no fixed host port: it can run beside the dev stack and beside another run of anything else.
# Exit: 0 = every check passed, 1 = a check failed, 2 = bad usage.
set -euo pipefail

HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ROOT="$(cd "$HERE/../.." && pwd)"
# shellcheck source=../backup/lib.sh
. "$ROOT/scripts/backup/lib.sh"

SKIP_BUILD=0
KEEP=0
for arg in "$@"; do
  case "$arg" in
    --skip-build) SKIP_BUILD=1 ;;
    --keep) KEEP=1 ;;
    *) echo "usage: $0 [--skip-build] [--keep]" >&2; exit 2 ;;
  esac
done
for tool in docker dotnet curl jq openssl; do
  command -v "$tool" >/dev/null 2>&1 || { echo "missing tool: $tool" >&2; exit 2; }
done

PROJECT=f4t-outra-nuvem
SRC="$PROJECT-src"
API_IMAGE=flow4tech-ensaio-api:local
FRONT_IMAGE=flow4tech-ensaio-front:local
SEED_IMAGE=flow4tech-ensaio-seed:local
# caddy:2-alpine, the tag Dockerfile.front builds on, pinned by digest for the edge (2026-12-20; bump together with the runbook).
EDGE_IMAGE='caddy:2-alpine@sha256:003a97808e781aa9f7e75cc2f43d34d461099031faf5e20faefb9f61126836f0'
# Roles the dump does NOT carry (pg_dump --no-owner, no globals): created before pg_restore so the GRANTs in the copy have a target. A new database role of the
# system (F4-0250 adds flow4tech_operador) is ONE more word in this list; its LOGIN, if it has one, is given by the migrator, not here.
ROLES=(flow4tech_app flow4tech_operador)
export PG_IMAGE API_IMAGE FRONT_IMAGE EDGE_IMAGE

WORK="$(mktemp -d)"
chmod 700 "$WORK"
OWNER_PASSWORD="$(openssl rand -hex 16)"
APP_DB_PASSWORD="$(openssl rand -hex 16)"
TOKEN_KEY="$(openssl rand -base64 48 | tr -d '\n')"
LOGIN_PASSWORD="ensaio-$(openssl rand -hex 10)"
GIT_SHA="$(git -C "$ROOT" rev-parse HEAD)"
export OWNER_PASSWORD APP_DB_PASSWORD TOKEN_KEY GIT_SHA

dc() { docker compose -f "$HERE/compose.yml" -p "$PROJECT" "$@"; }

PHASES=()
PHASE_NAME=""
PHASE_T0=0
phase_end() {
  if [ -n "$PHASE_NAME" ]; then PHASES+=("$PHASE_NAME|$(( $(now) - PHASE_T0 ))"); PHASE_NAME=""; fi
}
phase() { phase_end; PHASE_NAME="$1"; PHASE_T0="$(now)"; echo "== $1"; }
STATUS=FAILED

summary() {
  phase_end
  echo
  echo "time per phase (seconds):"
  local entry total=0 recovery=0 in_recovery=0
  for entry in ${PHASES[@]+"${PHASES[@]}"}; do
    printf '  %-52s %5ss\n' "${entry%%|*}" "${entry##*|}"
    total=$(( total + ${entry##*|} ))
    case "${entry%%|*}" in "decrypt the copy"*) in_recovery=1 ;; esac
    [ "$in_recovery" -eq 1 ] && recovery=$(( recovery + ${entry##*|} ))
  done
  printf '  %-52s %5ss\n' "TOTAL" "$total"
  printf '  %-52s %5ss\n' "from the encrypted copy to a working login (images ready)" "$recovery"
}

cleanup() {
  local code=$?
  summary
  if [ "$KEEP" -eq 1 ] && [ "$STATUS" = PASSED ]; then
    echo
    echo "kept running: $ORIGIN (CA root: $WORK/root.crt, test it with: curl --cacert $WORK/root.crt $ORIGIN/health/ready)"
    echo "remove with:  docker compose -f $HERE/compose.yml -p $PROJECT down -v --remove-orphans; docker rm -f $SRC; rm -rf $WORK"
  else
    dc down -v --remove-orphans >/dev/null 2>&1 || true
    docker rm -f "$PROJECT-client-a" "$PROJECT-client-b" >/dev/null 2>&1 || true
    docker rm -f "$SRC" >/dev/null 2>&1 || true
    rm -rf "$WORK"
  fi
  echo "rehearsal: $STATUS"
  exit "$code"
}
ORIGIN=""
trap cleanup EXIT

host_port() { docker port "$1" "$2" | head -1 | sed 's/.*://'; }

# ---------------------------------------------------------------------------------------------------------------------------------------------------------
phase "build images (api+migrator, front, seed) and the check console"
if [ "$SKIP_BUILD" -eq 0 ]; then
  docker build -q -t "$API_IMAGE" -f "$ROOT/Dockerfile" "$ROOT" >/dev/null
  docker build -q -t "$SEED_IMAGE" --target e2e-seed -f "$ROOT/Dockerfile" "$ROOT" >/dev/null
  docker build -q -t "$FRONT_IMAGE" -f "$ROOT/Dockerfile.front" "$ROOT" >/dev/null
fi
docker pull -q "$EDGE_IMAGE" >/dev/null
docker pull -q "$PG_IMAGE" >/dev/null
BIN="$WORK/bin"
dotnet build "$ROOT/backend/tests/RestoreCheck/Flow4Tech.RestoreCheck.csproj" -c Release -o "$BIN/check" -m:2 -v q --nologo >/dev/null
build_age_image
docker run --rm "$AGE_TAG" -c 'age-keygen' >"$WORK/identity.txt" 2>/dev/null
RECIPIENT="$(docker run --rm -i "$AGE_TAG" -c 'age-keygen -y' <"$WORK/identity.txt")"

# ---------------------------------------------------------------------------------------------------------------------------------------------------------
phase "source: start PostgreSQL, migrate, seed (login + audit chains)"
docker run -d --name "$SRC" -e POSTGRES_PASSWORD="$OWNER_PASSWORD" -e POSTGRES_DB=flow4tech -p 127.0.0.1::5432 "$PG_IMAGE" >/dev/null
for _ in $(seq 1 60); do
  docker exec "$SRC" pg_isready -U postgres -d flow4tech -h 127.0.0.1 >/dev/null 2>&1 && break
  sleep 1
done
SRC_PORT="$(host_port "$SRC" 5432/tcp)"
# Seen from inside the source container's network namespace (migrator, seed) and from the host (the check console).
src_owner_in="postgres://postgres:$OWNER_PASSWORD@127.0.0.1:5432/flow4tech"
src_app_in="postgres://flow4tech_app:$APP_DB_PASSWORD@127.0.0.1:5432/flow4tech"
src_owner="postgres://postgres:$OWNER_PASSWORD@127.0.0.1:$SRC_PORT/flow4tech"
src_app="postgres://flow4tech_app:$APP_DB_PASSWORD@127.0.0.1:$SRC_PORT/flow4tech"
MIGRATION_DATABASE_URL="$src_owner_in" DATABASE_URL="$src_app_in" APP_DB_PASSWORD="$APP_DB_PASSWORD" \
  docker run --rm --network "container:$SRC" -e MIGRATION_DATABASE_URL -e DATABASE_URL -e APP_DB_PASSWORD --entrypoint dotnet "$API_IMAGE" Flow4Tech.Migrator.dll >"$WORK/migrate-src.log"
# Owners and accounts that can log in (the same seed the browser tests use), then two organizations with a verifiable audit chain (the check console's seed).
E2E_SEED_OWNER_URL="$src_owner_in" E2E_SEED_APP_URL="$src_app_in" E2E_SEED_PASSWORD="$LOGIN_PASSWORD" E2E_SEED_OUT=/tmp/seed.json \
  docker run --rm --network "container:$SRC" -e E2E_SEED_OWNER_URL -e E2E_SEED_APP_URL -e E2E_SEED_PASSWORD -e E2E_SEED_OUT "$SEED_IMAGE" >"$WORK/seed.log"
RESTORE_SEED_OWNER_URL="$src_owner" RESTORE_SEED_APP_URL="$src_app" dotnet "$BIN/check/Flow4Tech.RestoreCheck.dll" seed

# ---------------------------------------------------------------------------------------------------------------------------------------------------------
phase "backup: pg_dump + age (the encrypted copy)"
# shellcheck disable=SC2034 # both are read by the functions of lib.sh (pg_url_run joins the network of the source container)
PG_NETWORK_ARGS=(--network "container:$SRC")
# shellcheck disable=SC2034
SRC_URL="postgres://postgres:$OWNER_PASSWORD@127.0.0.1:5432/flow4tech"
check_server_major SRC_URL
dump_database SRC_URL "$WORK/db.dump"
COPY="$WORK/flow4tech.dump.age"
age_encrypt "$RECIPIENT" "$WORK/db.dump" "$COPY"
rm -f "$WORK/db.dump"
echo "encrypted copy: $(wc -c <"$COPY") bytes"

# ---------------------------------------------------------------------------------------------------------------------------------------------------------
# From here on only the copy, the age identity and the repository images are used: this is what a recovery on another host has.
phase "decrypt the copy"
age_decrypt "$WORK/identity.txt" "$COPY" "$WORK/restored.dump"

phase "fresh PostgreSQL up (compose project $PROJECT)"
dc up -d --wait db >/dev/null
DB_PORT="$(host_port "$(dc ps -q db)" 5432/tcp)"
dst_owner="postgres://postgres:$OWNER_PASSWORD@127.0.0.1:$DB_PORT/flow4tech"
dst_app="postgres://flow4tech_app:$APP_DB_PASSWORD@127.0.0.1:$DB_PORT/flow4tech"

phase "create the roles and pg_restore"
for role in "${ROLES[@]}"; do
  dc exec -T db psql -X -q -v ON_ERROR_STOP=1 -U postgres -d flow4tech -c "DO \$\$ BEGIN IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = '$role') THEN CREATE ROLE $role NOLOGIN; END IF; END \$\$"
done
dc exec -T db pg_restore --no-owner --exit-on-error -U postgres -d flow4tech <"$WORK/restored.dump"

phase "journal compared with the source (before the migrator)"
RESTORE_SOURCE_OWNER_URL="$src_owner" RESTORE_TARGET_OWNER_URL="$dst_owner" dotnet "$BIN/check/Flow4Tech.RestoreCheck.dll" journal

phase "migrator (repository image)"
dc run --rm -T migrate

phase "verify (migrations, RLS, audit chains, row counts)"
MIGRATIONS_DIR="$ROOT/backend/migrations" RESTORE_SOURCE_OWNER_URL="$src_owner" RESTORE_TARGET_OWNER_URL="$dst_owner" RESTORE_TARGET_APP_URL="$dst_app" \
  dotnet "$BIN/check/Flow4Tech.RestoreCheck.dll" verify

phase "API + front + TLS edge up, /health/ready through the front's origin"
dc up -d api web edge >/dev/null
EDGE_PORT="$(host_port "$(dc ps -q edge)" 443/tcp)"
ORIGIN="https://localhost:$EDGE_PORT"
CA="$WORK/root.crt"
for _ in $(seq 1 60); do
  dc cp edge:/data/caddy/pki/authorities/local/root.crt "$CA" >/dev/null 2>&1 && break
  sleep 1
done
[ -s "$CA" ] || { echo "the edge did not create its local CA" >&2; exit 1; }
ready=""
for _ in $(seq 1 90); do
  ready="$(curl -sS --max-time 5 --cacert "$CA" "$ORIGIN/health/ready" 2>/dev/null || true)"
  [ "$(echo "$ready" | jq -r '.status // empty' 2>/dev/null)" = ready ] && break
  sleep 1
done
echo "$ready" | jq -e --arg sha "$GIT_SHA" '.status == "ready" and .commit == $sha' >/dev/null || { echo "/health/ready did not answer ready with the expected commit: $ready" >&2; exit 1; }
echo "/health/ready via $ORIGIN: $ready"

# ---------------------------------------------------------------------------------------------------------------------------------------------------------
phase "front served + real login and refresh through the front's origin"
fail() { echo "FAIL: $*" >&2; exit 1; }
# The front: the SPA shell comes from Caddy (not the API), through the TLS edge.
html_status="$(curl -sS --cacert "$CA" -o "$WORK/index.html" -w '%{http_code} %{content_type}' "$ORIGIN/")"
case "$html_status" in "200 text/html"*) ;; *) fail "GET / answered '$html_status'" ;; esac
grep -q '<div id="root"' "$WORK/index.html" || fail "GET / is not the SPA shell"
echo "front: GET / -> $html_status (SPA shell)"

JAR="$WORK/cookies.txt"
# What a browser on this origin sends: the CSRF header, an Origin of the same authority and Sec-Fetch-Site: same-origin.
post() { # path body [extra curl args...]
  local path="$1" body="$2"; shift 2
  curl -sS --cacert "$CA" -b "$JAR" -c "$JAR" -o "$WORK/resp.json" -w '%{http_code}' -X POST "$ORIGIN$path" \
    -H 'Content-Type: application/json' -H 'X-F4T-Csrf: 1' -H "Origin: $ORIGIN" -H 'Sec-Fetch-Site: same-origin' -d "$body" "$@"
}
bad="$(post /login "$(jq -n --arg e dono@bar-a.test --arg s "wrong-$LOGIN_PASSWORD" '{email:$e,senha:$s}')")"
[ "$bad" = 401 ] || fail "login with a wrong password answered $bad, expected 401"
echo "login: wrong password -> 401"
code="$(post /login "$(jq -n --arg e dono@bar-a.test --arg s "$LOGIN_PASSWORD" '{email:$e,senha:$s}')")"
[ "$code" = 200 ] || fail "login answered $code, expected 200"
token="$(jq -r '.accessToken // empty' "$WORK/resp.json")"
[ -n "$token" ] || fail "login returned no access token"
echo "login: owner of the synthetic organization -> 200, access token received"
# The refresh cookie: stored by the HTTPS origin, HttpOnly, Secure, Path=/, no Domain attribute (the __Host- rules).
cookie="$(grep '__Host-f4t_refresh' "$JAR" || true)"
[ -n "$cookie" ] || fail "the refresh cookie __Host-f4t_refresh was not stored"
echo "$cookie" | awk -F'\t' '{ exit !($1 ~ /^#HttpOnly_localhost$/ && $2 == "FALSE" && $3 == "/" && $4 == "TRUE") }' || fail "refresh cookie attributes are not HttpOnly/Secure/Path=/host-only: $(echo "$cookie" | cut -f1-4)"
echo "cookie: __Host-f4t_refresh stored (HttpOnly, Secure, Path=/, host-only)"
code="$(post /refresh '{}')"
[ "$code" = 200 ] || fail "refresh with the stored cookie answered $code, expected 200"
token="$(jq -r '.accessToken // empty' "$WORK/resp.json")"
echo "refresh: rotated through the cookie -> 200"
# Data that exists only because it was restored: the units of the owner's organization.
code="$(curl -sS --cacert "$CA" -o "$WORK/units.json" -w '%{http_code}' -H "Authorization: Bearer $token" "$ORIGIN/unidades")"
[ "$code" = 200 ] || fail "GET /unidades answered $code, expected 200"
units="$(jq 'length' "$WORK/units.json")"
[ "$units" -ge 1 ] || fail "the restored organization has no unit for the owner"
echo "data: GET /unidades -> 200, $units unit(s) of the restored organization"

phase "client address and HSTS behind the proxy (through the front, direct, plain HTTP)"
# Clients are two containers kept alive together on the compose network (so each holds its own address; the edge is the only trusted proxy). Each one logs in and prints
# "<own address> <login status> <number of Strict-Transport-Security headers>"; the address the API saw is read from the session row it created.
CLIENT_SH='
ip=$(hostname -i)
set -- -sS -D /tmp/h -o /dev/null -w "%{http_code}" -X POST "$URL/login" -H "Content-Type: application/json" -H "X-F4T-Csrf: 1" -H "Origin: $ORIGIN" -H "Sec-Fetch-Site: same-origin" -d "$BODY"
[ -n "$CONNECT" ] && set -- "$@" --cacert /ca.crt --connect-to "$CONNECT"
[ -n "$FORGE_PROTO" ] && set -- "$@" -H "X-Forwarded-For: 203.0.113.77" -H "X-Forwarded-Proto: $FORGE_PROTO"
code=$(curl "$@")
echo "$ip $code $(grep -ci "^strict-transport-security" /tmp/h || true)"'
LOGIN_BODY="$(jq -nc --arg e dono@bar-a.test --arg s "$LOGIN_PASSWORD" '{email:$e,senha:$s}')"
seen_ip() { dc exec -T db psql -X -tA -U postgres -d flow4tech -c "select ip from sessoes order by criada_em desc limit 1"; }
CLIENTS=("$PROJECT-client-a" "$PROJECT-client-b")
for name in "${CLIENTS[@]}"; do
  docker rm -f "$name" >/dev/null 2>&1 || true
  docker run -d --rm --name "$name" --network "${PROJECT}_default" -v "$CA:/ca.crt:ro" --entrypoint sleep "$EDGE_IMAGE" 300 >/dev/null
done
addr_a="$(docker exec "${CLIENTS[0]}" hostname -i)"
addr_b="$(docker exec "${CLIENTS[1]}" hostname -i)"
[ "$addr_a" != "$addr_b" ] || fail "the two clients share the address $addr_a"
# client <a|b> <label> <url> <origin> <connect-to or empty> <forged X-Forwarded-Proto or empty> <expected HSTS count>
client() {
  local who="$1" label="$2" container out own code hsts seen
  [ "$who" = a ] && container="${CLIENTS[0]}" || container="${CLIENTS[1]}"
  out="$(docker exec -e URL="$3" -e ORIGIN="$4" -e CONNECT="$5" -e FORGE_PROTO="$6" -e BODY="$LOGIN_BODY" "$container" sh -c "$CLIENT_SH")"
  read -r own code hsts <<<"$out"
  [ "$code" = 200 ] || fail "$label: login answered '$code', expected 200 ($out)"
  seen="$(seen_ip)"
  echo "$label: client $own, the API saw ${seen:-none}, Strict-Transport-Security x$hsts"
  [ "$seen" = "$own" ] || fail "$label: the API saw '$seen' as the client, expected its own address $own (forged or collapsed address)"
  [ "$hsts" = "$7" ] || fail "$label: $hsts Strict-Transport-Security header(s), expected $7"
}
# Through the front (browser -> TLS edge -> front Caddy -> API): two clients are two addresses; the second one forges both headers.
client a "front, client A" https://localhost https://localhost localhost:443:edge:443 "" 1
client b "front, client B (forges X-Forwarded-For and -Proto: http)" https://localhost https://localhost localhost:443:edge:443 http 1
# Direct (TLS edge -> API, no front).
client a "direct, client A (forges X-Forwarded-For and -Proto: http)" https://localhost:8443 https://localhost:8443 localhost:8443:edge:8443 http 1
# Plain HTTP into the front (no TLS proxy in the path): no HSTS, and a forged https is not believed.
client b "plain HTTP, no proxy (forges X-Forwarded-Proto: https)" http://web:8080 http://web:8080 "" https 0
docker rm -f "${CLIENTS[@]}" >/dev/null 2>&1 || true
echo "front, direct and plain: clients A ($addr_a) and B ($addr_b) kept apart, forged headers ignored, HSTS only behind TLS"

phase_end
STATUS=PASSED
