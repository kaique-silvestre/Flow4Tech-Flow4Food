#!/usr/bin/env bash
# Shared by backup.sh and restore-test.sh (F4-0098). Source it; it only defines names and functions.
# Every tool that is not on a stock machine runs in a pinned container: nothing is installed on the host or the runner.

# PostgreSQL 17 = the server major of staging/production and of the integration tests (postgres:17-alpine). The pg client MUST match
# the server major: check_server_major refuses otherwise. Change the digest and PG_MAJOR together when the servers move.
PG_MAJOR=17
PG_IMAGE='postgres:17-alpine@sha256:84962f84a57fd2e6333de040999ad81cb6497e10bbf428579955fec06c5db325'
AWS_IMAGE='amazon/aws-cli:2.44.5@sha256:ac9e777bb646806860458cb4f10d89301e3208f3c0e8d44dc20fc47af12d0835'
AGE_TAG='flow4tech-age:1.2.1-r10'
LIB_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

# Extra `docker run` arguments for the pg client (the restore test joins the network of the database container).
PG_NETWORK_ARGS=()

build_age_image() {
  docker image inspect "$AGE_TAG" >/dev/null 2>&1 || docker build --quiet -t "$AGE_TAG" -f "$LIB_DIR/age.Dockerfile" "$LIB_DIR" >/dev/null
}

# pg_url_run <env var holding the URL> <command...>: runs a pg client tool in the pinned image, connected through the libpq environment
# (PGHOST, PGPORT, PGUSER, PGPASSWORD, PGDATABASE, PGSSLMODE) parsed from the URL here. The values reach docker only through ITS environment and
# `-e NAME` without a value, so neither the URL nor the password is ever in the arguments of a process (host or container). A password with
# percent-escapes is decoded.
pg_url_run() {
  local var="$1"; shift
  local url="${!var}" rest userinfo hostpart hostport path query=""
  case "$url" in postgres://* | postgresql://*) ;; *) echo "the database URL must start with postgres:// or postgresql://" >&2; return 1 ;; esac
  rest="${url#*://}"; userinfo="${rest%%@*}"; hostpart="${rest#*@}"
  hostport="${hostpart%%/*}"; path="${hostpart#*/}"
  case "$path" in *\?*) query="${path#*\?}"; path="${path%%\?*}" ;; esac
  local host="${hostport%%:*}" port=5432 sslmode=""
  case "$hostport" in *:*) port="${hostport##*:}" ;; esac
  case "&$query" in *\&sslmode=*) sslmode="${query#*sslmode=}"; sslmode="${sslmode%%&*}" ;; esac
  local password="${userinfo#*:}"
  password="$(printf '%b' "${password//%/\\x}")"
  PGHOST="$host" PGPORT="$port" PGUSER="${userinfo%%:*}" PGPASSWORD="$password" PGDATABASE="$path" PGSSLMODE="${sslmode:-prefer}" \
    docker run --rm -i ${PG_NETWORK_ARGS[@]+"${PG_NETWORK_ARGS[@]}"} -e PGHOST -e PGPORT -e PGUSER -e PGPASSWORD -e PGDATABASE -e PGSSLMODE "$PG_IMAGE" "$@"
}

check_server_major() {
  local var="$1" version
  version="$(pg_url_run "$var" psql -X -A -t -c 'SHOW server_version_num')" || return 1
  version="${version//[[:space:]]/}"
  if [ "${version:0:2}" != "$PG_MAJOR" ]; then
    echo "pg client is PostgreSQL $PG_MAJOR but the server reports version number $version: pin the client to the server's major (scripts/backup/lib.sh) before taking a dump." >&2
    return 1
  fi
}

# dump_database <url var> <out file>: custom format, no owner (the restore role owns the objects), 0600, validated with pg_restore --list.
dump_database() {
  local var="$1" out="$2"
  (umask 077; pg_url_run "$var" pg_dump --format=custom --no-owner >"$out")
  local objects
  objects="$(docker run --rm -i "$PG_IMAGE" pg_restore --list <"$out" | grep -c '^[0-9]' || true)"
  if [ "$objects" -lt 10 ]; then
    echo "the dump has only $objects objects: refusing to treat it as a backup" >&2
    return 1
  fi
}

# age_encrypt <recipient> <in> <out>  /  age_decrypt <identity file> <in> <out>. The recipient goes by environment (-e NAME), like every other value.
age_encrypt() {
  build_age_image
  AGE_RECIPIENT="$1" docker run --rm -i -e AGE_RECIPIENT "$AGE_TAG" -c 'age -r "$AGE_RECIPIENT"' <"$2" >"$3"
}

age_decrypt() {
  build_age_image
  docker run --rm -i -v "$1:/identity:ro" "$AGE_TAG" -c 'age -d -i /identity' <"$2" >"$3"
}

now() { date +%s; }
