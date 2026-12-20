#!/usr/bin/env bash
# Daily logical backup (F4-0098, runbook option B): pg_dump with the OWNER credential, encrypted with an age PUBLIC key on this machine,
# uploaded to an S3-compatible bucket outside Railway. The decryption key is never here. The plaintext dump never leaves this machine
# (and is never a GitHub artifact: the repository may be public); it lives in a 0700 temp directory that is removed on exit.
# Usage: scripts/backup/backup.sh [--check-config]
# Configuration, environment only (names; GitHub Actions secrets with the same names):
#   BACKUP_DATABASE_URL        owner credential URL of the production PostgreSQL (public TCP proxy)
#   BACKUP_AGE_RECIPIENT       age public key (age1...); the private key stays offline with the owner
#   BACKUP_S3_ENDPOINT         https endpoint of the S3-compatible service (Cloudflare R2, Backblaze B2, ...)
#   BACKUP_S3_BUCKET           bucket name
#   BACKUP_S3_ACCESS_KEY_ID / BACKUP_S3_SECRET_ACCESS_KEY   credential allowed to write (not delete) in that bucket
#   BACKUP_S3_PREFIX           optional, default flow4tech/production
# The database URL must carry sslmode=require (or verify-ca / verify-full): the dump crosses the public internet (BACKUP_REHEARSAL=1 exempts a local rehearsal).
# Exit: 0 backup taken and verified in the bucket; 78 NOT CONFIGURED (nothing was done, this is NOT a successful backup); 1 invalid configuration or failed.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
# shellcheck source=lib.sh
. "$ROOT/scripts/backup/lib.sh"

required=(BACKUP_DATABASE_URL BACKUP_AGE_RECIPIENT BACKUP_S3_ENDPOINT BACKUP_S3_BUCKET BACKUP_S3_ACCESS_KEY_ID BACKUP_S3_SECRET_ACCESS_KEY)
missing=()
for name in "${required[@]}"; do
  [ -n "${!name:-}" ] || missing+=("$name")
done
if [ "${#missing[@]}" -gt 0 ]; then
  echo "backup: NOT CONFIGURED. Missing: ${missing[*]}. No backup was taken; this is NOT a successful backup." >&2
  exit 78
fi

case "$BACKUP_AGE_RECIPIENT" in age1*) ;; *) echo "backup: BACKUP_AGE_RECIPIENT must be an age public key (age1...), never the private key (AGE-SECRET-KEY-...)" >&2; exit 1 ;; esac
case "$BACKUP_DATABASE_URL" in
  *sslmode=require* | *sslmode=verify-ca* | *sslmode=verify-full*) ;;
  *) [ "${BACKUP_REHEARSAL:-}" = 1 ] || { echo "backup: BACKUP_DATABASE_URL must carry sslmode=require (or verify-ca/verify-full): the dump crosses the public internet" >&2; exit 1; } ;;
esac
# BACKUP_REHEARSAL=1 (local rehearsal against a throwaway S3 container) is the only way to accept plain http.
case "$BACKUP_S3_ENDPOINT" in https://*) ;; http://*) [ "${BACKUP_REHEARSAL:-}" = 1 ] || { echo "backup: BACKUP_S3_ENDPOINT must be an https URL" >&2; exit 1; } ;; *) echo "backup: BACKUP_S3_ENDPOINT must be an https URL" >&2; exit 1 ;; esac

[ "${1:-}" != --check-config ] || { echo "backup: configuration present and valid (values not shown)"; exit 0; }

# Extra docker arguments for the pg client, only for local rehearsals against a database in another container's network.
[ -z "${BACKUP_DOCKER_NETWORK:-}" ] || PG_NETWORK_ARGS=(--network "$BACKUP_DOCKER_NETWORK")

WORK="$(umask 077; mktemp -d)"
trap 'rm -rf "$WORK"' EXIT
STAMP="$(date -u +%Y%m%dT%H%M%SZ)"
KEY="${BACKUP_S3_PREFIX:-flow4tech/production}/$(date -u +%Y/%m)/flow4tech-$STAMP.dump.age"
T0="$(now)"

echo "backup: checking the pg client matches the server major ($PG_MAJOR)"
check_server_major BACKUP_DATABASE_URL

echo "backup: dumping"
dump_database BACKUP_DATABASE_URL "$WORK/db.dump"

echo "backup: encrypting with the age public key"
age_encrypt "$BACKUP_AGE_RECIPIENT" "$WORK/db.dump" "$WORK/db.dump.age"
rm -f "$WORK/db.dump"
SIZE="$(wc -c <"$WORK/db.dump.age" | tr -d ' ')"

# Values reach the container through the environment only (`-e NAME` without a value): never in process arguments.
aws_s3() {
  AWS_ACCESS_KEY_ID="$BACKUP_S3_ACCESS_KEY_ID" AWS_SECRET_ACCESS_KEY="$BACKUP_S3_SECRET_ACCESS_KEY" AWS_ENDPOINT_URL="$BACKUP_S3_ENDPOINT" \
  AWS_DEFAULT_REGION=auto AWS_REQUEST_CHECKSUM_CALCULATION=when_required AWS_RESPONSE_CHECKSUM_VALIDATION=when_required \
    docker run --rm -e AWS_ACCESS_KEY_ID -e AWS_SECRET_ACCESS_KEY -e AWS_ENDPOINT_URL -e AWS_DEFAULT_REGION -e AWS_REQUEST_CHECKSUM_CALCULATION -e AWS_RESPONSE_CHECKSUM_VALIDATION \
    ${BACKUP_DOCKER_NETWORK:+--network "$BACKUP_DOCKER_NETWORK"} -v "$WORK:/data:ro" "$AWS_IMAGE" "$@"
}

echo "backup: uploading ($SIZE bytes, encrypted)"
aws_s3 s3api put-object --bucket "$BACKUP_S3_BUCKET" --key "$KEY" --body /data/db.dump.age >/dev/null
REMOTE="$(aws_s3 s3api head-object --bucket "$BACKUP_S3_BUCKET" --key "$KEY" --query ContentLength --output text)"
if [ "$REMOTE" != "$SIZE" ]; then
  echo "backup: the object in the bucket has $REMOTE bytes, expected $SIZE" >&2
  exit 1
fi

echo "backup: OK, $SIZE encrypted bytes stored as $KEY in $(( $(now) - T0 ))s (retention: bucket lifecycle rule, see docs/runbooks/backup-e-restauracao.md)"
