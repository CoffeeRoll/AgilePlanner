# syntax=docker/dockerfile:1

# Builds the three AgilePlanner .NET service images the Helm chart deploys, from one SDK stage:
#   --target api          → AgilePlanner.ApiService                                   (agileplanner-api)
#   --target migrations   → AgilePlanner.ApiMigrationService (EF Core migrations)     (agileplanner-migrations)
#   --target identity     → AgilePlanner.IdentityProvisioner (realm/user provisioning)(agileplanner-identity)
# `api` is the default target, so a bare `docker build .` produces the API image.
#
# This image contains NO plugins. They live in the AgilePlanner.Plugins repository, are built
# against the published SDK packages, and are installed into the API's plugins volume
# (Plugins__Directory) — which is the same path a third-party plugin takes. An image that bundled
# the first-party ones would give them a route nobody else has, and would quietly become the
# reason the real one was never exercised.
#
# At startup the API scans its plugins directories and loads each into its own
# AssemblyLoadContext (AgilePlanner.ApiService/Resources/PluginLoader.cs).

# ---- build: restore + publish all three services in one SDK stage ----
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore keyed only on the project files, so a source-only edit reuses the restore layer.
# This is the union of the three services' reference closures.
#
# Directory.Build.props and nuget.config come FIRST and are not optional. The props file owns
# TargetFramework and Nullable for every project (Specs/CodeQualityReview.md D3), so without it
# here the csproj files restore with no target framework at all - and the failure is a restore
# error about the project, not about the missing file. nuget.config pins the feed list so a build
# never depends on what the host machine happens to have configured.
COPY Directory.Build.props nuget.config ./
COPY AgilePlanner.ApiService/AgilePlanner.ApiService.csproj AgilePlanner.ApiService/
COPY AgilePlanner.ApiMigrationService/AgilePlanner.ApiMigrationService.csproj AgilePlanner.ApiMigrationService/
COPY AgilePlanner.IdentityProvisioner/AgilePlanner.IdentityProvisioner.csproj AgilePlanner.IdentityProvisioner/
COPY AgilePlanner.DataAccess.PlannerContext/AgilePlanner.DataAccess.PlannerContext.csproj AgilePlanner.DataAccess.PlannerContext/
COPY AgilePlanner.Dtos/AgilePlanner.Dtos.csproj AgilePlanner.Dtos/
COPY AgilePlanner.Profiles/AgilePlanner.Profiles.csproj AgilePlanner.Profiles/
COPY AgilePlanner.ServiceDefaults/AgilePlanner.ServiceDefaults.csproj AgilePlanner.ServiceDefaults/
COPY AgilePlanner.PluginSdk/AgilePlanner.PluginSdk.csproj AgilePlanner.PluginSdk/
COPY AgilePlanner.PluginSdk.Data/AgilePlanner.PluginSdk.Data.csproj AgilePlanner.PluginSdk.Data/

RUN dotnet restore AgilePlanner.ApiService/AgilePlanner.ApiService.csproj \
 && dotnet restore AgilePlanner.ApiMigrationService/AgilePlanner.ApiMigrationService.csproj \
 && dotnet restore AgilePlanner.IdentityProvisioner/AgilePlanner.IdentityProvisioner.csproj

COPY . .

# UseAppHost=false → run each service via `dotnet <name>.dll`; no native launcher is baked in
# and there is no arch-specific apphost to match.

# The API into /app/api. Plugins are not published here — see the note at the top.
RUN dotnet publish AgilePlanner.ApiService/AgilePlanner.ApiService.csproj \
      -c Release -o /app/api --no-restore -p:UseAppHost=false

# Worker services (no plugins).
RUN dotnet publish AgilePlanner.ApiMigrationService/AgilePlanner.ApiMigrationService.csproj \
      -c Release -o /app/migrations --no-restore -p:UseAppHost=false
RUN dotnet publish AgilePlanner.IdentityProvisioner/AgilePlanner.IdentityProvisioner.csproj \
      -c Release -o /app/identity --no-restore -p:UseAppHost=false

# ---- migrations image ----
# The aspnet base (not runtime) is used for the workers too: IdentityProvisioner pulls
# ServiceDefaults, which registers ASP.NET-hosted OpenTelemetry instrumentation and so needs the
# ASP.NET shared framework present. Kept uniform across all three for simplicity.
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS migrations
WORKDIR /app
COPY --from=build /app/migrations ./
USER $APP_UID
# Runs EF Core migrations then exits (0 on success, 1 on failure). The Helm chart runs it as a hook Job.
ENTRYPOINT ["dotnet", "AgilePlanner.ApiMigrationService.dll"]

# ---- identity provisioner image ----
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS identity
WORKDIR /app
COPY --from=build /app/identity ./
USER $APP_UID
# Provisions the Keycloak realm/clients/users + app-user rows, then exits. Helm runs it as a hook Job.
ENTRYPOINT ["dotnet", "AgilePlanner.IdentityProvisioner.dll"]

# ---- api image (default target) ----
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS api
WORKDIR /app

# Listen on 8080 to match the Helm chart's api.port. The aspnet image already defaults to this;
# set explicitly so the contract is visible.
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080

COPY --from=build /app/api ./

# The API only reads from disk (plugins are loaded, never written at runtime), so drop to the
# image's built-in non-root user.
USER $APP_UID

# No Docker HEALTHCHECK on purpose: AgilePlanner.ServiceDefaults maps /health and /alive only in
# the Development environment, so they 404 under the default Production environment. The Helm
# chart uses a TCP probe for the same reason.

ENTRYPOINT ["dotnet", "AgilePlanner.ApiService.dll"]
