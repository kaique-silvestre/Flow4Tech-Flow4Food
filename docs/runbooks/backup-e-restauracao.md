# Backups and restore runbook (F4-0097)

What exists, what is NOT verified yet, and how to recover. Written 2026-11-07 from the Railway CLI (read-only); items marked **TO CONFIRM** need the dashboard because the CLI has no backup command.

## What we have (confirmed with `railway volume -p <project> -e <environment> list --json`)
| Environment | Postgres service | Volume | Mount | Used / size |
|---|---|---|---|---|
| staging | `Postgres` | `postgres-volume` | `/var/lib/postgresql/data` | ~156 MB / 5000 MB |
| production | `Postgres-10ae` | `postgres-volume-bIPy` | `/var/lib/postgresql/data` | ~155 MB / 5000 MB |

Project `flow4tech-v2`. The database lives on ONE volume per environment. A volume is not a backup: deleting the service or the volume, a bad migration, or a mistaken `DELETE` is replicated instantly and lost with it.

## What Railway offers (CONFIRMED in the dashboard, `Postgres-10ae` > Backups, 2026-11-07)
- The workspace is NOT on the Pro plan. The Backups tab says: "You can view, restore, and delete existing backups. Upgrade to Pro to create new backups, set up automated schedules, or enable point-in-time recovery." and shows "No Backups".
- So today **production has no backup at all**: not a manual one, not a schedule, no point-in-time recovery. The only copy of the data is the live volume.
- Pro would give volume snapshots (manual and scheduled) and point-in-time recovery. A volume snapshot is a whole-volume rollback (no single-table or single-organization recovery) and lives with the same provider.
- Nothing in this repository configures backups either: `.railway/railway.ts` only declares the API service (the databases are `managed: false`).

## Decision needed (owner): how production gets a backup
| Option | Cost | Notes |
|---|---|---|
| **A. Upgrade the workspace to Pro** and turn on daily snapshots (+ PITR if wanted) | Pro subscription | Least work, best RPO with PITR. Still one provider: keep a logical dump too once real customers exist. |
| **B. Scheduled logical dump to a bucket outside Railway** (GitHub Actions cron: `pg_dump` with the OWNER credential over the Postgres public TCP proxy, encrypted with `age`, uploaded to Cloudflare R2 / Backblaze B2 / S3, retention by lifecycle rule) | free or cents per month | Works on the free plan, survives losing the Railway project, allows single-table recovery. Needs: public networking enabled on the production Postgres, six secrets in a GitHub Environment (owner URL with `sslmode=require`, `age` public key, bucket endpoint, bucket name and the two bucket credentials; list under "Daily backup job"), the `age` private key kept offline by the owner. |
| C. Nothing yet | 0 | Acceptable only while production holds no real data. Say so here and revisit with the F4-0096 triggers. |

**Decision (owner, 2026-11-07): option C, nothing for now.** Until A or B is done, production has **RPO = unbounded**.

**Revisit when ANY of these happens (then do B at least, A when paying customers exist):** the first real customer or real data in production, a destructive migration planned, a second API instance (F4-0096 trigger), a paid plan being adopted for another reason (turn on Railway backups then), or a quarterly review (every 3 months from 2026-11-07). Never store a dump or the `age` key in the repository; a GitHub artifact of a PUBLIC repository is downloadable by anyone, so an unencrypted dump must never be an artifact.

## Recovery objectives (proposal, the owner confirms)
- **RPO** (how much data we may lose): target 24 h. NOT met today (no backup exists, see above); met by option A or B with a daily run.
- **RTO** (how long to be back): 4 h, restoring by hand with this runbook.
- Revisit both when real customers arrive (together with F4-0096 triggers).

## Production minimum (tick here when done)
- [x] Plan checked: Pro is required for Railway backups (screenshot of the Backups tab, 2026-11-07).
- [x] Option chosen: **C, nothing for now** (owner decision, 2026-11-07): production holds no real data yet and the project is small. Production has NO backup and the RPO is unbounded; accepted knowingly.
- [ ] Daily backup running in production and one restore proved from it. Retention in use: `____`.
- [ ] Take one MANUAL backup (or dump) before each production delivery that contains a migration (promotion `dev-v2` -> `main-v2`, see deploy.md).

## Restore procedures
**A. Roll the whole production database back (volume backup, only if Pro is on and a copy exists)**: dashboard > `Postgres-10ae` > Backups > pick the copy > restore. Stop the API first (or accept errors during the window), then redeploy so the pre-deploy migrator reruns; migrations already applied stay recorded in `schema_migrations`, so restoring an OLDER snapshot with a NEWER code version makes the migrator apply the missing files again (they are idempotent per file by name and hash). After restoring, run the checks below.

**B. Recover into a separate database to inspect or copy data out (preferred when only some data is lost)**: restore the backup into a NEW Postgres service (or a local container), never over production, then copy the rows needed. Tenant tables are protected by RLS and `FORCE`: read them with the OWNER credential inside a tenant context, or use `psql` as owner for a read-only look.

**C. Logical dump (works anywhere)**, with the OWNER credential (never the app credential):
```
pg_dump --format=custom --no-owner --file=flow4tech.dump "$MIGRATION_DATABASE_URL"
createdb flow4tech_restore
psql flow4tech_restore -c "CREATE ROLE flow4tech_app NOLOGIN"     # BEFORE pg_restore: the dump has grants to it but carries no roles
psql flow4tech_restore -c "CREATE ROLE flow4tech_operador NOLOGIN" # same for the operator console role (F4-0250)
pg_restore --no-owner --exit-on-error --dbname=flow4tech_restore flow4tech.dump
```
Both `pg_dump` and `pg_restore` must run as a superuser or a role with BYPASSRLS (Railway's `postgres`): the tables are `FORCE ROW LEVEL SECURITY`, so a plain owner role fails or silently skips rows. `--exit-on-error` makes any problem stop the restore instead of leaving a half database. After it, run the migrator (`dotnet Flow4Tech.Migrator.dll`) with `APP_DB_PASSWORD`: it recreates the login of `flow4tech_app` and verifies the credential is restricted, and it re-grants `flow4tech_app` to `flow4tech_operador` (a dump carries no role memberships, so a restored operator console would otherwise fail on every table; the migrator does it on every run, nobody has to remember it); it also fills in any checksum missing from the journal, so compare the journal with the source BEFORE running it when you have one (the restore test does). `scripts/backup/restore-test.sh` runs this same procedure.

## Checks after ANY restore
1. `GET /health/ready` is green and `commit` is the expected one.
2. Migrator ran clean: `schema_migrations` lists every file in `backend/migrations` with the same SHA-256.
3. RLS intact: the app credential sees zero rows without a tenant context; `RlsArchitectureIntegrationTests` passes against the restored schema (run it pointed at the restored database, or the SQL it uses).
4. Audit chain: `AuditChainVerifier.VerifyAsync(organization)` per organization reports valid. A restore to an older point shows as `Truncated` against the stored anchor: expected, record the incident.
5. Log in with the owner of one organization and open the cash register and a comanda.
6. Record in the audit/incident notes: when, who, which copy, how much data was lost.

## Restore test (F4-0098, automated)
`scripts/backup/restore-test.sh` proves the PROCEDURE, never a real copy. On synthetic data of two organizations it: migrates and seeds a database, takes the `pg_dump`, encrypts it with `age`, decrypts it, restores it with `pg_restore` into a SECOND, fresh PostgreSQL server, runs the migrator on it (recreates the `flow4tech_app` login and checks it is restricted) and runs `Flow4Tech.RestoreCheck verify` (`backend/tests/RestoreCheck`): (1) the `schema_migrations` journal of the copy is identical to the source's (version and checksum) BEFORE the migrator runs, and afterwards every `backend/migrations` file is in it with the same SHA-256, (2) the same row count in every table, (3) every table has the same RLS flags (enabled, forced) and policies as in the SOURCE (the list comes from the source, so a table that lost RLS cannot drop out), and the app credential sees zero rows of the protected tables without a tenant context and only its own with one, (4) the audit chain of each organization verifies and ends where the source's ended. It prints the elapsed time per phase.
- Locally: `scripts/backup/restore-test.sh` (one clean run), `--fault NAME` (a damaged copy, must fail: `flip-ciphertext`, `truncate-ciphertext`, `corrupt-dump`, `truncate-dump`, `tamper-audit`, `disable-rls`, `null-checksum`), `--self-test` (clean run plus every fault, each must fail at the step that should catch it). Needs Docker and the .NET SDK; `age` and PostgreSQL run from pinned images (nothing is installed). Measured 2026-12-19 on a laptop: clean cycle 12 to 32 s (dump of 0.5 MB), `--self-test` about 70 s.
- In CI: workflow `.github/workflows/restore-test.yml`, Mondays 05:17 UTC and on demand, runs `--self-test`; a failure opens an issue. Deliberately NOT in `ci.yml` (it does not run per push).
- What it found, now part of the procedure: the dump and the restore need a role that bypasses RLS (Railway's `postgres` superuser; the tables are `FORCE ROW LEVEL SECURITY`, so a plain owner role cannot `pg_dump` or `pg_restore` them); the dump carries `GRANT ... TO flow4tech_app` but no roles, so create `flow4tech_app NOLOGIN` in the empty target database before `pg_restore`; the pg client major must equal the server's (`scripts/backup/lib.sh` pins 17 and refuses a different server).
- Limit: it does not prove that a REAL production copy restores (size, extensions, Railway specifics). That stays the quarterly manual exercise below.

## Daily backup job (F4-0098): ready, NOT activated
`.github/workflows/backup.yml` (daily 06:23 UTC, job in the GitHub Environment `backup`) runs `scripts/backup/backup.sh`: `pg_dump` (custom format, owner credential), validated with `pg_restore --list`, encrypted with the `age` public key on the runner, uploaded to an S3-compatible bucket outside Railway, and the stored size is checked with `head-object`. The plaintext dump lives only in a 0700 temp directory of the runner and is never a GitHub artifact. Actions and images are pinned by digest; permissions are `contents: read`, plus `issues: write` only in the notify job. No secret is printed: values go to containers by environment, never by argument.
- Without the secrets the run FAILS red with "Backup NOT CONFIGURED: no backup was taken" (exit 78) and opens no issue. It never ends green without a backup. Until the owner configures it, disable the workflow in the Actions tab to stop the daily red run, or leave it as a reminder.
- Once configured, any failure (dump, encrypt, upload, size mismatch, a pg client of another major) fails the run and opens or updates the issue "Backup diario do banco falhou".
- Schedules fire only from the repository's DEFAULT branch, and the job itself runs only there (it compares `github.ref_name` with the repository's default branch, no name hardcoded). **Today the default branch is `main`, the OLD system:** a schedule on `dev-v2` or `main-v2` does not fire, and a manual run from them skips the job. The owner must either change the default branch (Settings > Branches) once `main-v2` is the live system, or accept that the backup starts only when this file reaches `main`.
- The repository is PUBLIC: the failure issue ("Backup diario do banco falhou") and every workflow log are visible to anyone. They carry only the run URL, never a value. The job also needs no `contents` write and the plaintext dump is never uploaded.
- The database URL must carry `sslmode=require` (or `verify-ca`/`verify-full`): `check-config` refuses it otherwise, because the dump crosses the public internet. Only the local rehearsal flag `BACKUP_REHEARSAL=1` exempts it.
- Retention is a bucket lifecycle rule, not code (the job has no delete permission): suggested 30 daily copies, plus the owner keeps one monthly copy for a year. Set it when creating the bucket.

### What the owner must create (names only) and how to turn it on
1. An `age` key pair, generated on the owner's own machine: `age-keygen -o flow4tech-backup.key`. Keep the private key OFFLINE (password manager or paper, a second copy elsewhere). Without it a backup cannot be read. Never in the repository, GitHub or Railway.
2. A bucket outside Railway (Cloudflare R2, Backblaze B2 or S3), a lifecycle rule for retention, and an access key that can write objects (not delete) in that bucket.
3. Public networking on the production PostgreSQL (the TCP proxy), and its owner URL (`postgres` user, the same as `MIGRATION_DATABASE_URL`) ending in `?sslmode=require`.
4. A GitHub Environment named `backup` (Settings > Environments), restricted under "Deployment branches" to the repository's DEFAULT branch only. Put the six secrets in THIS environment, not in the repository secrets: `BACKUP_DATABASE_URL` (owner URL), `BACKUP_AGE_RECIPIENT` (the `age1...` PUBLIC key), `BACKUP_S3_ENDPOINT` (https), `BACKUP_S3_BUCKET`, `BACKUP_S3_ACCESS_KEY_ID`, `BACKUP_S3_SECRET_ACCESS_KEY`. Optional: the repository variable `BACKUP_S3_PREFIX` (default `flow4tech/production`).
5. Run the workflow once by hand (Actions > backup > Run workflow, from the default branch), find the object in the bucket, DOWNLOAD it and DECRYPT it with the offline key (`age -d -i flow4tech-backup.key`), then do the real restore exercise below. A backup nobody has decrypted is not a backup. Only after that change the "no backup" statements of this runbook.
6. If the production server is not PostgreSQL 17, change `PG_MAJOR` and the `PG_IMAGE` digest in `scripts/backup/lib.sh` first (the job refuses a mismatch).

### Restore a real copy (the open acceptance criterion, with the owner)
```
age -d -i flow4tech-backup.key -o flow4tech.dump flow4tech-<stamp>.dump.age     # owner machine, key offline
createdb flow4tech_restore
psql flow4tech_restore -c "CREATE ROLE flow4tech_app NOLOGIN"                   # the dump has no roles
psql flow4tech_restore -c "CREATE ROLE flow4tech_operador NOLOGIN"              # the dump also has GRANTs to the console role (F4-0250); its membership in flow4tech_app is NOT in the dump: the migrator below restores it
pg_restore --no-owner --exit-on-error --dbname flow4tech_restore flow4tech.dump # as a superuser/BYPASSRLS role
```
Then run the migrator against it and the "Checks after ANY restore" below; `scripts/backup/restore-test.sh` shows the same steps. Never restore over production. Record date, copy, who and elapsed time at the top of this file; delete the decrypted dump afterwards.

## Open items (F4-0098)
- DONE in code, waiting for the owner: option B job (above). Production STILL has NO backup: the owner decision stays C until the secrets exist, the first run is green and a real copy is restored and checked.
- NOT DONE: one real production copy restored with the owner (acceptance criterion 5), and the quarterly repeat.
- Secrets in dumps: a dump contains password hashes, session hashes and audit data. It is encrypted before it leaves the runner and never goes to the repository, an artifact or a log.
