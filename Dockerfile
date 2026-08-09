# syntax=docker/dockerfile:1

# Builds the three AgilePlanner .NET service images the Helm chart deploys, from one SDK stage:
#   --target api          → AgilePlanner.ApiService + all resource-provider plugins  (agileplanner-api)
#   --target migrations   → AgilePlanner.ApiMigrationService (EF Core migrations)     (agileplanner-migrations)
#   --target identity     → AgilePlanner.IdentityProvisioner (realm/user provisioning)(agileplanner-identity)
# `api` is the default target, so a bare `docker build .` produces the API image.
#
# The plugins (Gitea, Wiki.js, Jenkins, Mattermost) are NOT statically linked into the API. At
# startup it scans a `plugins/` directory and loads each plugin into its own AssemblyLoadContext
# (see AgilePlanner.ApiService/Resources/PluginLoader.cs), so the build publishes the API and then
# publishes each plugin into plugins/<AssemblyName>/ next to it — the layout the loader probes.

# ---- build: restore + publish all three services in one SDK stage ----
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore keyed only on the project files, so a source-only edit reuses the restore layer.
# This is the union of the three services' reference closures.
COPY AgilePlanner.ApiService/AgilePlanner.ApiService.csproj AgilePlanner.ApiService/
COPY AgilePlanner.ApiMigrationService/AgilePlanner.ApiMigrationService.csproj AgilePlanner.ApiMigrationService/
COPY AgilePlanner.IdentityProvisioner/AgilePlanner.IdentityProvisioner.csproj AgilePlanner.IdentityProvisioner/
COPY AgilePlanner.DataAccess.PlannerContext/AgilePlanner.DataAccess.PlannerContext.csproj AgilePlanner.DataAccess.PlannerContext/
COPY AgilePlanner.Dtos/AgilePlanner.Dtos.csproj AgilePlanner.Dtos/
COPY AgilePlanner.Profiles/AgilePlanner.Profiles.csproj AgilePlanner.Profiles/
COPY AgilePlanner.ServiceDefaults/AgilePlanner.ServiceDefaults.csproj AgilePlanner.ServiceDefaults/
COPY AgilePlanner.PluginSdk/AgilePlanner.PluginSdk.csproj AgilePlanner.PluginSdk/
COPY AgilePlanner.PluginSdk.Data/AgilePlanner.PluginSdk.Data.csproj AgilePlanner.PluginSdk.Data/
COPY AgilePlanner.Plugins.Gitea/AgilePlanner.Plugins.Gitea.csproj AgilePlanner.Plugins.Gitea/
COPY AgilePlanner.Plugins.WikiJs/AgilePlanner.Plugins.WikiJs.csproj AgilePlanner.Plugins.WikiJs/
COPY AgilePlanner.Plugins.Jenkins/AgilePlanner.Plugins.Jenkins.csproj AgilePlanner.Plugins.Jenkins/
COPY AgilePlanner.Plugins.Mattermost/AgilePlanner.Plugins.Mattermost.csproj AgilePlanner.Plugins.Mattermost/
COPY AgilePlanner.Plugins.PlanningPoker/AgilePlanner.Plugins.PlanningPoker.csproj AgilePlanner.Plugins.PlanningPoker/

RUN dotnet restore AgilePlanner.ApiService/AgilePlanner.ApiService.csproj \
 && dotnet restore AgilePlanner.ApiMigrationService/AgilePlanner.ApiMigrationService.csproj \
 && dotnet restore AgilePlanner.IdentityProvisioner/AgilePlanner.IdentityProvisioner.csproj

COPY . .

# UseAppHost=false → run each service via `dotnet <name>.dll`; no native launcher is baked in
# and there is no arch-specific apphost to match.

# API into /app/api, then each plugin into /app/api/plugins/<AssemblyName>/. EnableDynamicLoading
# makes each plugin emit <name>.dll + <name>.deps.json (the resolver reads the deps.json);
# PluginSdk and the shared framework are Private=false, so they stay out of the plugin folder
# and resolve from the host — which keeps contract types identical across the load boundary.
RUN dotnet publish AgilePlanner.ApiService/AgilePlanner.ApiService.csproj \
      -c Release -o /app/api --no-restore -p:UseAppHost=false
# Keep this in step with the ProjectReferences in AgilePlanner.ApiService.csproj: a plugin the
# API references but this list omits still gets built (so the restore above must cover it) and
# then ships missing from the image, which looks like the feature silently disappearing.
ARG PLUGINS="AgilePlanner.Plugins.Gitea AgilePlanner.Plugins.WikiJs AgilePlanner.Plugins.Jenkins AgilePlanner.Plugins.Mattermost AgilePlanner.Plugins.PlanningPoker"
RUN for p in $PLUGINS; do \
      dotnet publish "$p/$p.csproj" -c Release -o "/app/api/plugins/$p" --no-restore -p:UseAppHost=false ; \
    done

# Worker services (no plugins).
RUN dotnet publish AgilePlanner.ApiMigrationService/AgilePlanner.ApiMigrationService.csproj \
      -c Release -o /app/migrations --no-restore -p:UseAppHost=false
RUN dotnet publish AgilePlanner.IdentityProvisioner/AgilePlanner.IdentityProvisioner.csproj \
      -c Release -o /app/identity --no-restore -p:UseAppHost=false

# ---- plugin frontends ----
# A plugin is one install unit: its React bundle ships in web/ beside its assembly, and the API
# serves it from there (GET /api/v1/plugins/frontend, PluginAssetsController). So the frontends
# are built HERE, into the API image, not into the web image — the web image serves the app
# shell, which no longer knows what plugins exist.
#
# Each plugin builds standalone against the SDK, leaving react/MUI/the SDK external for the host
# to supply through its import map. Nothing about this stage depends on the app's own build.
FROM node:20-alpine AS web-plugins
WORKDIR /repo
# Everything at once rather than manifests-then-sources, for the same reason as the web image:
# the cacheable form needs one COPY per plugin, and a hand-maintained plugin list in a
# Dockerfile is precisely how this repo once shipped an image with a plugin missing.
COPY . .
RUN npm ci
# --out stages each build as /out/<Project>/web/, so the api stage below needs one COPY and no
# list of its own. The script discovers plugins by scanning, exactly as the loader does.
RUN npm run build:plugins -- --out /out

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

# Published API plus its plugins/ subtree.
COPY --from=build /app/api ./
# Each plugin's frontend, merged into the plugin directory the .NET publish above created:
# plugins/<Project>/web/. One COPY for all of them, because the staging stage already put them
# in this shape — no per-plugin line here to fall out of step.
COPY --from=web-plugins /out ./plugins/

# The API only reads from disk (plugins are loaded, never written at runtime), so drop to the
# image's built-in non-root user.
USER $APP_UID

# No Docker HEALTHCHECK on purpose: AgilePlanner.ServiceDefaults maps /health and /alive only in
# the Development environment, so they 404 under the default Production environment. The Helm
# chart uses a TCP probe for the same reason.

ENTRYPOINT ["dotnet", "AgilePlanner.ApiService.dll"]
