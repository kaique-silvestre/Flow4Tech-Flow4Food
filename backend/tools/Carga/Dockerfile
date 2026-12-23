# Volume generator of the load tests (F4-0252). Built from the repository root by compose.carga.yml (context ../../..); never part of the image that is deployed.
FROM mcr.microsoft.com/dotnet/sdk:10.0@sha256:8e275ae10c1e25bad09a33afd15ae38a96fb8c7b7183b3a158a35d58e4dd46da AS build
WORKDIR /src
COPY backend/ backend/
RUN dotnet publish backend/tools/Carga/Flow4Tech.Carga.csproj -c Release -o /carga

FROM mcr.microsoft.com/dotnet/aspnet:10.0@sha256:70aed2775011f119f2f2cca25a498b252db7bd67e6a683fd2b76ac729c21e784
WORKDIR /carga
# Npgsql probes for Kerberos (libgssapi_krb5.so.2), absent from the runtime image; harmless noise, silenced here in this local-only image.
RUN apt-get update && apt-get install -y --no-install-recommends libgssapi-krb5-2 && rm -rf /var/lib/apt/lists/*
COPY --from=build /carga .
# Non-root, like the deployed image (trivy DS-0002, F4-0295); `app` ships with the aspnet base.
USER app
ENTRYPOINT ["dotnet", "Flow4Tech.Carga.dll"]
