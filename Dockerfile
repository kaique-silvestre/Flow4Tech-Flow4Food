FROM mcr.microsoft.com/dotnet/sdk:10.0@sha256:8e275ae10c1e25bad09a33afd15ae38a96fb8c7b7183b3a158a35d58e4dd46da AS build
WORKDIR /src
COPY backend/ backend/
# One image, two entrypoints: the API (default) and the deploy-time migrator (dotnet Flow4Tech.Migrator.dll).
RUN dotnet publish backend/src/Api/Flow4Tech.Api.csproj -c Release -o /out \
 && dotnet publish backend/src/Infrastructure/Migrator/Flow4Tech.Infrastructure.Migrator.csproj -c Release -o /out

# Local seed for the browser tests (docker compose --profile e2e): a separate target, so it never ships in the image that is deployed.
FROM build AS e2e-seed-build
RUN dotnet publish backend/tools/E2eSeed/Flow4Tech.E2eSeed.csproj -c Release -o /seed

FROM mcr.microsoft.com/dotnet/aspnet:10.0@sha256:70aed2775011f119f2f2cca25a498b252db7bd67e6a683fd2b76ac729c21e784 AS e2e-seed
WORKDIR /seed
# Npgsql probes for Kerberos (libgssapi_krb5.so.2), absent from the aspnet runtime image; harmless noise but silenced here, in this local-only stage.
RUN apt-get update && apt-get install -y --no-install-recommends libgssapi-krb5-2 && rm -rf /var/lib/apt/lists/*
COPY --from=e2e-seed-build /seed .
ENTRYPOINT ["dotnet", "Flow4Tech.E2eSeed.dll"]

FROM mcr.microsoft.com/dotnet/aspnet:10.0@sha256:70aed2775011f119f2f2cca25a498b252db7bd67e6a683fd2b76ac729c21e784
WORKDIR /app
# Security fixes the published base image does not carry yet (libc-bin CVE-2026-136270, fixed in 2.39-0ubuntu8.13, F4-0220; login/passwd CVE-2026-150246, fixed in 1:4.13+dfsg1-4ubuntu3.4, F4-0295):
# upgrade only these, as root; the user drops back below.
RUN apt-get -o Acquire::Retries=5 update && apt-get -o Acquire::Retries=5 install -y --no-install-recommends --only-upgrade libc-bin libc6 login passwd && rm -rf /var/lib/apt/lists/*
COPY --from=build /out .
# Versioned SQL migrations travel with the image (MIGRATIONS_DIR defaults to /app/migrations).
COPY backend/migrations/ migrations/
# Configuration by environment variables only: PORT (injected by the platform; 8080 when absent),
# DATABASE_URL or ConnectionStrings__Default (application credential), and for the migrator
# MIGRATION_DATABASE_URL (owner credential) + APP_DB_PASSWORD (+ OPERATOR_DB_PASSWORD for the console role). See docs/runbooks/deploy.md.
# The operator console is the same image: `dotnet Flow4Tech.Api.dll operar <command> ...` with OPERATOR_DATABASE_URL (its own credential), run by a person, never at startup (docs/runbooks/console-de-operacao.md).
# Documentation only: the host binds to $PORT when the platform injects it, 8080 otherwise.
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "Flow4Tech.Api.dll"]
