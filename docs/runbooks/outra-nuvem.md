# Running the system outside Railway (F4-0258)

How to bring the whole system (PostgreSQL, API, front) up on any host that runs standard containers, starting from an encrypted backup copy. Companion of [backup-e-restauracao.md](backup-e-restauracao.md) (the copy and its checks) and [deploy.md](deploy.md) (how Railway runs it today); decision context in [ADR-009](../adr/009-hospedagem-railway-vercel.md) ("the container stays standard, so moving costs a pipeline change, not a code change"). Names of variables only; values never go in the repository.

Using a PAID or remote provider for a real move is an owner decision (ticket F4-0258): nothing here was run against one.

## The rehearsal (local, free, repeatable)

```
scripts/outra-nuvem/ensaio.sh              # whole cycle from scratch
scripts/outra-nuvem/ensaio.sh --skip-build # reuse the images of the last run (not a proof of the current commit)
scripts/outra-nuvem/ensaio.sh --keep       # leave the stack up and print the https origin
```

Needs docker with compose v2, dotnet (only to run the RestoreCheck console), curl, jq, openssl. Own compose project `f4t-outra-nuvem` (`scripts/outra-nuvem/compose.yml`), no fixed host port (Docker picks free ones on 127.0.0.1), so it runs beside the dev stack. It removes its containers and its volume at the end.

What it does, in order (every phase is timed and printed):
1. Builds the three repository images (`Dockerfile` for API and migrator, its `e2e-seed` target, `Dockerfile.front`) and the RestoreCheck console.
2. Builds a SYNTHETIC source: PostgreSQL 17, migrator, the browser-test seed (owners that can log in) and the RestoreCheck seed (two organizations with an audit chain).
3. Backup: `pg_dump` + `age` with the same helpers as the daily backup (`scripts/backup/lib.sh`). From here only the encrypted copy, the age identity and the images are used.
4. Decrypts, starts a fresh PostgreSQL, creates the roles (`ROLES=(...)` in the script), `pg_restore`.
5. Compares the migrations journal with the source BEFORE the migrator, runs the migrator from the repository image, runs the RestoreCheck `verify` (migrations with checksums, RLS flags and policies, the application credential seeing nothing without a tenant, audit chain per organization, row counts).
6. Starts API, front (Caddy + SPA) and a TLS edge; checks `/health/ready` through the front's origin (status ready and the expected commit).
7. Through that same https origin: the SPA shell, a login with a wrong password (401), a real login (200), the refresh cookie stored by the client with the `__Host-` rules, a refresh through the cookie (200) and `GET /unidades` (the restored organization's data).

Cookie and TLS, honestly: `__Host-f4t_refresh` is Secure, HttpOnly, `SameSite=Strict`, `Path=/`, no Domain, so it is only stored and sent over HTTPS (curl refuses Secure cookies over plain http). The rehearsal puts a stock Caddy "edge" in front of the front with `tls internal` (a throwaway local CA, `scripts/outra-nuvem/edge.Caddyfile`) and hands the CA root to curl with `--cacert`; the host trust store is not touched. That edge plays the role of the host's load balancer. The application code and the front's own Caddyfile were not changed.

Adding a database role (for example `flow4tech_operador`, F4-0250): add one word to `ROLES=(flow4tech_app)` at the top of `ensaio.sh`; if the role has a LOGIN, the migrator gives it (not the script), as it does for `flow4tech_app`.

### Measured (2026-12-20, Apple silicon laptop, Docker Desktop, other agents running at the same time)

| Phase | Seconds |
|---|---|
| Build the three images + check console | 158 on the first build of the branch (cold front and .NET layers); 9 with every layer cached |
| Synthetic source: PostgreSQL, migrate, seed | 13 |
| Backup: `pg_dump` + `age` | 1 |
| Decrypt the copy | 1 |
| Fresh PostgreSQL up | 3 |
| Roles + `pg_restore` | 1 |
| Journal comparison | 0 |
| Migrator (repository image) | 1 |
| RestoreCheck `verify` | 1 |
| API + front + TLS edge up, `/health/ready` through the front | 3 |
| SPA shell, wrong login, login, cookie, refresh, data | 4 |
| **From the encrypted copy to a working login (images ready)** | **14** |

The copy was about 0.3 MB (320 rows over 112 tables). The migrator found nothing to apply because the copy was taken at the same commit; a copy from an older version also runs the pending migrations in that phase.

The number that matters for the RTO (4 h target in the backup runbook) is "from the encrypted copy to a working login, images ready". Image builds happen once, ahead of time, or are replaced by pulling images from a registry. The restore time grows with the database (the synthetic one is tiny): measure again with a real copy.

## Generic steps on any container host

Four containers and one TLS terminator, all standard. The order matters.

1. **Get the copy and the key.** The encrypted copy (`*.dump.age`, S3-compatible bucket, see the backup runbook) and the age identity (kept offline by the owner). Decrypt on a machine you trust: `age -d -i identity.txt copy.dump.age > restored.dump` (the repository runs age from a pinned image: `scripts/backup/lib.sh`, `age_decrypt`).
2. **PostgreSQL 17** (the major of staging, production and the tests; the client of `pg_dump`/`pg_restore` must match). Any managed PostgreSQL 17 or `postgres:17-alpine` with a volume. Create an empty database and an OWNER credential (see "Database roles").
3. **Roles, then restore.** The copy has no roles. Create every role the grants point at (`CREATE ROLE flow4tech_app NOLOGIN`, plus any role added later: the `ROLES` list in `scripts/outra-nuvem/ensaio.sh` is the current list), then `pg_restore --no-owner --exit-on-error -d <database> restored.dump` with the owner credential.
4. **Compare the journal and migrate.** Run the checks of the backup runbook, then the migrator ONCE from the same image as the API: `dotnet Flow4Tech.Migrator.dll` with `MIGRATION_DATABASE_URL`, `APP_DB_PASSWORD`, `DATABASE_URL`. It applies what is missing, gives `flow4tech_app` its login and fails if that credential is not restricted. Run it as a one-shot job (Kubernetes Job, `docker run --rm`, a release command), never at web start-up.
5. **API.** Image built from the root `Dockerfile` (default entrypoint `dotnet Flow4Tech.Api.dll`). It listens on `$PORT` (8080 when absent). Health: `GET /health/live` (process) and `GET /health/ready` (database reachable with the app credential).
6. **Front.** Image built from `Dockerfile.front` (Caddy serves the SPA and proxies the API routes, so the browser sees ONE origin; the API route list is in `frontend/app/Caddyfile`). Point `API_UPSTREAM` at the API's host and port reachable from the front container. Both must be reachable only from each other and from the edge.
7. **TLS edge and DNS.** One public https hostname that reaches the front (see "DNS and TLS").
8. **Check** (see "How to check"), then switch traffic.

### Variables (names only)

| Variable | Container | Meaning |
|---|---|---|
| `MIGRATION_DATABASE_URL` | migrator | owner credential URL (`postgres://user:password@host:port/database`; `ConnectionStrings__Migration` also works) |
| `APP_DB_PASSWORD` | migrator | password the migrator sets for `flow4tech_app`; hex (`openssl rand -hex 24`) so no URL escaping is needed |
| `DATABASE_URL` | migrator, API | application credential URL (`flow4tech_app`); `ConnectionStrings__Default` wins when both are set. `?sslmode=require` for a database across a network |
| `Flow4Tech__Tokens__AppKey` | API | signing key of access tokens, at least 32 bytes, REQUIRED (the API does not start without it). To keep sessions across the move, copy the value from the old environment (and `Flow4Tech__Tokens__AppKeyPrevious` if set); a new value logs nobody out: clients renew through the cookie (rehearsed, [segredos.md](segredos.md)) |
| `Flow4Tech__Rede__ProxyConfiavel` | API | `true` when the API is reachable ONLY through the proxy/front (last `X-Forwarded-For` and `X-Forwarded-Proto` entries become the client address, used by login protection, and the scheme, used by HSTS) |
| `PROXY_CONFIAVEL` | front (`Dockerfile.front`) | peers whose `X-Forwarded-*` the front's Caddy believes (Caddy `trusted_proxies static` syntax); default `private_ranges 100.64.0.0/10` |
| `GIT_SHA` | API | commit shown by `/health/ready`; replaces Railway's `RAILWAY_GIT_COMMIT_SHA` |
| `PORT` | API, front | listening port; 8080 when absent. Many hosts inject it |
| `API_UPSTREAM` | front | `host:port` of the API as seen from the front container (the image default is a Railway private name) |
| `Flow4Tech__Sessoes__AllowedOrigins__0` | API | only when the front origin differs from the API's own authority (not the case behind the front's proxy) |
| `Flow4Tech__App__BaseUrl` | API | public URL of the front, used in links of invitations and recovery e-mails |
| `SKIP_APP_CHECK` | migrator | never set it outside a migrate-only run |

Optional tuning and Google sign-in variables are in [deploy.md](deploy.md) and [identidade.md](../agents/identidade.md); the system does not need them to run. Secrets are generated per environment and passed through the host's secret store, never through an image or a command line.

### Database roles

- **Owner credential**: creates tables and the app role, and must be able to read and write every table including the `FORCE ROW LEVEL SECURITY` ones. In the rehearsal it is the cluster superuser (`postgres`), exactly like Railway's `postgres`. A managed PostgreSQL that gives no superuser needs a role with `BYPASSRLS` for `pg_dump`/`pg_restore` (or an owner role that owns the tables: not tried): see "Not proved".
- **Application credential** `flow4tech_app`: no superuser, no BYPASSRLS, no DDL, not an owner. The migrator checks this on every run.

### DNS and TLS

- One public hostname (for example `app.<domain>`) pointing at the TLS terminator in front of the front container. The browser must see the front AND the API on that one origin: the refresh cookie is `SameSite=Strict`, `__Host-`, `Secure`, so a different hostname for the API would not get it.
- TLS: the host's load balancer or an ACME certificate (the front's Caddy runs with `auto_https off` and speaks plain HTTP behind the terminator; to let it get its own certificate, change its Caddyfile in a separate ticket). The cookie works only over https.
- The terminator must pass the original `Host` (the CSRF guard compares `Origin` with the request authority), append the client address to `X-Forwarded-For` (the API reads the LAST entry) and set `X-Forwarded-Proto: https`. A terminator that passes the client's own `X-Forwarded-*` through unchanged breaks both guarantees.
- Addresses and HSTS behind the proxy (F4-0263): the API (`Flow4Tech__Rede__ProxyConfiavel=true`) reads the last entry of `X-Forwarded-For` and `X-Forwarded-Proto` (`ForwardLimit` 1). The front's Caddy believes `X-Forwarded-*` only from `PROXY_CONFIAVEL` (default `private_ranges 100.64.0.0/10`; narrow it to the terminator's address when known), reads `X-Forwarded-For` from the right (`trusted_proxies_strict`) and sends the API exactly ONE entry, the client address. If the terminator is not in that list the front fails safe: every client looks like the terminator (login protection by address collapses to one address, visible, never forgeable). Two topologies can be live at once on the same API (public domain, and the front over the private network) and both are safe because each hop sets one entry the client cannot write; this holds only while the API is reachable through those two paths alone.
- Lower the TTL of the record a day before a real move. Keep the old environment serving until the check passes.

### How to check

1. `curl https://<host>/health/ready` returns `{"status":"ready","commit":"<sha>"}` with the expected commit.
2. `curl https://<host>/` returns the SPA shell (`<div id="root">`).
3. A real login with a known account in a browser or `curl` (needs the `X-F4T-Csrf: 1` header and an `Origin` equal to the host); the response sets `__Host-f4t_refresh`; `POST /refresh` with that cookie returns 200.
4. The restore checks of the backup runbook ("Checks after ANY restore"): `RestoreCheck verify` needs the source for row counts; with a real copy, compare against the counts recorded at backup time, and verify each organization's audit chain.
5. Watch the API log for 5xx and for `ready` flapping for a few minutes.

### How to go back

Nothing in the old environment is touched by the move until you switch DNS, so going back is: point DNS at the old front again. New writes made on the new environment after the switch are NOT in the old database: if you must go back after people worked on the new one, dump the new database and decide with the owner which side wins; do not merge by hand. Delete the new environment only after the old one is confirmed healthy. A failed rehearsal needs no rollback: remove the stack and its volume.

## What is Railway-specific today

| What | Where | Replacement elsewhere |
|---|---|---|
| Service definition: GitHub source per branch, "wait for CI", Dockerfile build, region `iad`, 1 replica | `.railway/railway.ts` | the host's service/deployment definition; CI builds and pushes the image (`Dockerfile`, `Dockerfile.front`) to a registry the host pulls from |
| Pre-deploy command `dotnet Flow4Tech.Migrator.dll` | `.railway/railway.ts` (`preDeploy`) | one-shot job/release command before the new API version is started |
| Healthcheck `/health/ready`, 60 s | `.railway/railway.ts` | the host's readiness probe on the same path |
| Variables as references (`${{Postgres.PGHOST}}`, `${{APP_DB_PASSWORD}}`), per environment | Railway dashboard / CLI, [deploy.md](deploy.md) | the host's secret and variable store, same names (table above) |
| `RAILWAY_GIT_COMMIT_SHA` fallback for `/health/ready` | `backend/src/Api/BuildInfo.cs:15-17` | set `GIT_SHA` (already wins) |
| `PORT` injected by the platform | `backend/src/Api/HostBinding.cs:5`, `Dockerfile.front:16`, `frontend/app/Caddyfile:9` | any host that sets `PORT`, or leave 8080 and map it |
| Private network name `flow4tech-api.railway.internal:8080` as the default of `API_UPSTREAM` | `Dockerfile.front:17` | set `API_UPSTREAM` (compose service name, internal DNS name, sidecar address) |
| Public TLS and domain `*.up.railway.app` | Railway edge | load balancer / reverse proxy with a certificate and DNS (above) |
| `Flow4Tech__Rede__ProxyConfiavel=true` assumes Railway's proxy appends one `X-Forwarded-For` entry and sets `X-Forwarded-Proto` (F4-0263; staging check in "Checking the client address and HSTS on staging") | `backend/src/Api/Program.cs:179-190`, ADR-011 | keep it true behind any proxy that appends exactly one entry and is the only way in; otherwise login protection by address reads the wrong address |
| PostgreSQL service with a volume, no backup (Hobby plan) | Railway, [backup-e-restauracao.md](backup-e-restauracao.md) | a managed PostgreSQL 17 with backups, or a container with a volume plus the daily `scripts/backup` job |
| Vercel front rewrite to the STAGING Railway API | `frontend/app/vercel.json:10,14` | not needed when the front is `Dockerfile.front` (Caddy proxies); change the destination if Vercel stays |
| Deploy-by-push, `railway ssh`, `railway connect`, `railway volume` commands in the runbooks | [deploy.md](deploy.md), [backup-e-restauracao.md](backup-e-restauracao.md) | `docker exec`/`kubectl exec`, the provider's database console, the provider's snapshot tool |
| Comments that name Railway only | `backend/src/Api/Program.cs:46`, `backend/src/Infrastructure/Data/DatabaseUrl.cs:7`, `.github/workflows/ci.yml:3,36` | no change in behavior; the URL format is plain `postgres://` |

### Found while rehearsing (application assumptions, NOT changed here)

Measured with the rehearsal; none of these was fixed (no application code change in this ticket).

- **HSTS and client address behind the proxy: fixed in F4-0263.** Measured before: with `ProxyConfiavel=true` the API read only `X-Forwarded-For`, so HSTS was absent behind the TLS edge, and through the front's Caddy (which replaces the incoming `X-Forwarded-For` with its peer) the API saw the edge's address for every client. Now the API also reads `X-Forwarded-Proto`, the front trusts only `PROXY_CONFIAVEL` and sends one `X-Forwarded-For` entry, and `Dockerfile.front` is pinned by digest. The rehearsal checks it (two clients through the front, direct, plain HTTP, forged headers).
- The `libgssapi_krb5.so.2` line from the migrator is the known Npgsql noise, not an error.

### Checking the client address and HSTS on staging (only with the owner)

Not done by an agent: it needs the staging front and API domains. With the owner, from a machine that is not a platform shell:
1. HSTS on the API domain: `curl -sI https://<api>/version | grep -i strict-transport` must print `max-age=31536000`; the same through the front domain (`https://<front>/health/live`). Over `http://` there must be none (the platform usually redirects).
2. Forgery, API domain: `curl -s -o /dev/null -X POST https://<api>/login -H 'X-Forwarded-For: 203.0.113.77' -H 'X-Forwarded-Proto: http' ...` then read the newest row of `sessoes` (`select ip, criada_em from sessoes order by criada_em desc limit 1`, Railway database console): `ip` must be YOUR public address, never `203.0.113.77` and never a platform-internal address.
3. Two clients through the front: log in once from the office network and once from a phone on mobile data, via the front domain: the two `sessoes.ip` values must differ and both be public addresses. If both show the same platform-internal address, the platform proxy is outside `PROXY_CONFIAVEL` (set it to the proxy's address range) or it does not send the client address in `X-Forwarded-For` (ask the provider which header carries it).
4. Delete those test sessions after (log out).

## What a local rehearsal does NOT prove

- The real provider's network: private DNS between services, latency to the database, firewalls, egress limits, IPv6-only internal networks, connection limits.
- Real TLS: a public certificate chain, HSTS, HTTP to HTTPS redirects, the provider's load balancer behavior with `Host`, `X-Forwarded-*`, WebSocket/streaming timeouts. The rehearsal used a throwaway local CA and a Caddy edge.
- A managed database's role model: here the restore role is a superuser. A managed PostgreSQL without a superuser may refuse `pg_restore` of `FORCE ROW LEVEL SECURITY` tables, `CREATE ROLE`, or the migrator's checks; and managed extensions or `sslmode=require` were not exercised.
- Real data volume: the copy is a few hundred rows; restore and migrate time on a real copy is unknown until measured.
- Image supply: building here is not pulling from a registry of the new provider (no registry, credentials or architecture mismatch was tried; the rehearsal ran on the local architecture only).
- Cost, quotas, region and latency to Brazil, and the provider's own backup and monitoring.
- A real browser: the login used curl with the headers a browser sends; the front's JavaScript was not exercised (the browser tests do that, against the dev stack).
