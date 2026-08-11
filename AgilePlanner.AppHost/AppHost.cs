// ConfigurationBinder.GetValue - the AppHost has ImplicitUsings off.
using Microsoft.Extensions.Configuration;

public partial class Program
{
    private static void Main(string[] args)
    {
        var builder = DistributedApplication.CreateBuilder(args);

        // Explicit Keycloak bootstrap admin credentials so the IdentityProvisioner
        // can authenticate against the admin REST API with known values.
        var keycloakAdminUser = builder.AddParameter("keycloak-admin-username", "admin");
        var keycloakAdminPassword = builder.AddParameter("keycloak-admin-password", "Admin123!", secret: true);

        // The plugin feed the runtime installer downloads from. A parameter so a different
        // deployment can point elsewhere; the default is the development Artifact Keeper, whose
        // address is already committed in the plugins repository's nuget.config. Read
        // anonymously, so no credential belongs here.
        var pluginFeed = builder.AddParameter(
            "plugin-feed", "http://192.168.0.193:30080/nuget/nuget-local/v3/index.json");

        // Shared secrets for the companion-service OIDC clients. The provisioner writes these into
        // Keycloak and the Gitea/Wiki.js containers use the same values, so the two always agree.
        var giteaOidcSecret = builder.AddParameter("gitea-oidc-secret", "GiteaOidc123!", secret: true);
        var wikijsOidcSecret = builder.AddParameter("wikijs-oidc-secret", "WikijsOidc123!", secret: true);
        var jenkinsOidcSecret = builder.AddParameter("jenkins-oidc-secret", "JenkinsOidc123!", secret: true);
        var mattermostOidcSecret = builder.AddParameter("mattermost-oidc-secret", "MattermostOidc123!", secret: true);

        // Local Mattermost service account for the API's member-contact lookups: the container's
        // bootstrap script creates it with this password, and the Mattermost plugin logs in with it.
        var mattermostSvcPassword = builder.AddParameter("mattermost-svc-password", "MattermostSvc123!", secret: true);

        // Wiki.js's initial local admin - matches the seeded default admin (admin@agileplanner.local
        // / Admin123!). Used to auto-finalize Wiki.js's first-run setup below.
        var wikijsAdminPassword = builder.AddParameter("wikijs-admin-password", "Admin123!", secret: true);

        // (Jenkins has no local admin: sign-in is Keycloak SSO only, via the oauth2-proxy
        // gateway in front of it - see the jenkins-proxy container below.)

        // The Keycloak URL used for the companion services' OIDC login (discovery + browser redirect
        // + the services' token exchange). It must be reachable by BOTH the browser AND the service
        // containers with a matching issuer. `localhost:8080` works for the browser but NOT from
        // inside containers - on Docker Desktop use e.g. https://host.docker.internal:8080. Single
        // knob so this can be changed without touching the wiring below.
        var keycloakPublicUrl = builder.AddParameter("keycloak-public-url", "https://localhost:8080");

        // Split-horizon fix for the companion services: browsers reach Keycloak at
        // https://localhost:8080, but Gitea/Wiki.js exchange tokens from INSIDE containers where
        // "localhost" is themselves. Pinning KC_HOSTNAME makes Keycloak advertise the browser
        // URL for frontend endpoints (and stamp it as the token issuer) no matter which host a
        // request arrives on, while KC_HOSTNAME_BACKCHANNEL_DYNAMIC keeps server-to-server
        // endpoints (token/userinfo/discovery fetches) relative to the address actually used -
        // so containers talk to Keycloak's internal endpoint and everything agrees on the issuer.
        var keycloak = builder.AddKeycloak("keycloak", 8080, keycloakAdminUser, keycloakAdminPassword)
            .WithDataVolume()
            .WithEnvironment("KC_HOSTNAME", "https://localhost:8080")
            .WithEnvironment("KC_HOSTNAME_BACKCHANNEL_DYNAMIC", "true")
            // Keycloak's PLAIN-HTTP listener (container port 8080) as an explicit endpoint. The
            // integration's "http" endpoint actually resolves to the https/8443 listener (dev
            // cert), which containers reject (untrusted CA + no SAN for the internal hostname).
            // Gitea/Wiki.js do their server-side OIDC calls through this endpoint instead: no
            // TLS, and with KC_HOSTNAME_BACKCHANNEL_DYNAMIC the discovery it serves keeps
            // browser-facing URLs on https://localhost:8080 while backchannel URLs stay http.
            .WithEndpoint(name: "http-internal", targetPort: 8080, scheme: "http")
            .WithExternalHttpEndpoints();

        // Add a Postgres database instance named "postgres" to be shared by multiple services.
        var postgres = builder.AddPostgres("postgres")
            .WithDataVolume();

        // Add a specific database named "postgresdb" within the "postgres" instance.
        var postgresDb = postgres.AddDatabase("postgresdb");

        // Dedicated databases on the same Postgres server for the companion services.
        var giteaDb = postgres.AddDatabase("giteadb");
        var wikijsDb = postgres.AddDatabase("wikijsdb");
        var mattermostDb = postgres.AddDatabase("mattermostdb");

        var migrator = builder.AddProject<Projects.AgilePlanner_ApiMigrationService>
                        ("databasemigrator")
                        .WithReference(postgresDb)
                        .WaitFor(postgresDb);

        var identityProvisioner = builder
            .AddProject<Projects.AgilePlanner_IdentityProvisioner>("identityProvisioner")
            .WithReference(keycloak)
            .WithReference(postgresDb)
            .WithEnvironment("Keycloak__AdminUsername", keycloakAdminUser)
            .WithEnvironment("Keycloak__AdminPassword", keycloakAdminPassword)
            // The seeded member/alice/bob accounts (needed for the multi-user flows - planning
            // poker wants several voters). Opted into HERE rather than defaulted on, because
            // their passwords are literals in KeycloakOptions: harmless on a laptop, three
            // known-credential accounts on a deployed server.
            .WithEnvironment("Keycloak__SeedMemberUsers", "true")
            // Pass Keycloak's concrete URL so the provisioner does not depend on
            // HttpClient service-discovery resolution (which fell back to DNS).
            .WithEnvironment("Keycloak__BaseUrl", keycloak.GetEndpoint("http"))
            // Same secrets the Gitea/Wiki.js containers use, so their Keycloak clients match.
            .WithEnvironment("Keycloak__GiteaClientSecret", giteaOidcSecret)
            .WithEnvironment("Keycloak__WikiClientSecret", wikijsOidcSecret)
            .WithEnvironment("Keycloak__JenkinsClientSecret", jenkinsOidcSecret)
            .WithEnvironment("Keycloak__MattermostClientSecret", mattermostOidcSecret)
            .WaitFor(keycloak)
            .WaitForCompletion(migrator);

        // The shared ASP.NET dev certificate (PEM), served by webreact's nginx when available.
        // The companion services (Gitea/Wiki.js) stay plain http in dev: TLS for them is a
        // deployment concern (reverse proxy).
        var devCertDir = ExportDevCertificate();
        var giteaPublicUrl = "http://localhost:3000";
        var wikijsPublicUrl = "http://localhost:3001";
        // Jenkins' public address is its SSO gateway (oauth2-proxy) - native 8080 collides
        // with Keycloak on the host, and Jenkins itself stays unpublished behind the proxy.
        var jenkinsPublicUrl = "http://localhost:8090";
        // Mattermost (team chat) on its native port.
        var mattermostPublicUrl = "http://localhost:8065";

        // Add the API service project and configure a health check endpoint and a reference to the Postgres database.
        var apiService = builder.AddProject<Projects.AgilePlanner_ApiService>("apiservice")
            .WithHttpHealthCheck("/health")
            // Where the runtime installer puts plugins it downloads from a catalog. Without it
            // the installer has nowhere to write and refuses every install, which is what the
            // dev loop looked like after the plugins moved to their own repository: the build
            // still dropped first-party plugins into this folder, but nothing NEW could be
            // installed from the UI. Same folder the loader probes, so an installed plugin is
            // picked up on the next start exactly as a built one is.
            // A directory of its OWN, never the built-in one. PluginLoader probes this first and
            // the content root's "plugins" second, and they are separate on purpose: the built-in
            // folder is MSBuild's output target, so pointing the installer at it puts three
            // writers on one directory - the plugin build, the installer, and a running API
            // holding load locks on everything already loaded. On Windows that surfaces as
            // "Access to the path ... is denied" on install, and as half-copied plugin folders
            // when a build runs while the API is up.
            .WithEnvironment("Plugins__Directory",
                Path.Combine(builder.AppHostDirectory, "..", ".plugins-installed"))
            // Where install DOWNLOADS from, which is not the same setting as where the catalog
            // LISTS from. A catalog offers a package id and version; the feed is the v3 index the
            // .nupkg is fetched from. With only the former, the UI truthfully lists plugins it
            // then refuses to install - which is exactly how this presented.
            .WithEnvironment("Plugins__Feed", pluginFeed)
            .WithReference(postgresDb)
            .WithReference(keycloak)
            .WithReference(identityProvisioner)
            // Reference-graph provider plugins: where the companion services are published on the
            // host (the API runs on the host too, and these match the URLs users paste; host+port
            // matching ignores the scheme, so older http links keep resolving). The providers
            // degrade gracefully when the services are down, so no WaitFor here.
            .WithEnvironment("ResourceProviders__Gitea__BaseUrl", giteaPublicUrl)
            // Clone URLs handed to CI steps must be reachable from the JENKINS container, not
            // the browser - Gitea advertises them on its ROOT_URL (localhost:3000), which is
            // Jenkins itself inside a container. Same address the JCasC Gitea server uses.
            .WithEnvironment("ResourceProviders__Gitea__CloneUrlBase", "http://gitea.dev.internal:3000")
            // Branch creation (and private-repo listing) needs credentials - Gitea's API
            // refuses anonymous writes. The siteadmin account is provisioned by the
            // gitea-oidc-setup sidecar with this same password.
            .WithEnvironment("ResourceProviders__Gitea__Username", "siteadmin")
            .WithEnvironment("ResourceProviders__Gitea__Password", keycloakAdminPassword)
            .WithEnvironment("ResourceProviders__WikiJs__BaseUrl", wikijsPublicUrl)
            // The wiki admin's credentials let the wikijs provider log itself in for the deeper
            // integration: page search/enrichment, inline page content, and page provisioning
            // for the requirements editor's "Edit on Wiki.js".
            .WithEnvironment("ResourceProviders__WikiJs__Username", "admin@agileplanner.local")
            .WithEnvironment("ResourceProviders__WikiJs__Password", wikijsAdminPassword)
            // Jenkins provider: points at the SSO gateway (jenkins-proxy). Enrichment/search
            // GETs run anonymously (the gateway skips auth on the JSON API GET routes);
            // build triggers forward the clicking user's bearer token, which the gateway
            // validates against the realm - so runs are attributed to the actual person.
            .WithEnvironment("ResourceProviders__Jenkins__BaseUrl", jenkinsPublicUrl)
            // Mattermost plugin: live member-contact lookups for the Team page. The service
            // account is created by the Mattermost container's bootstrap script with this same
            // password; the team name shapes the DM deep links.
            .WithEnvironment("ResourceProviders__Mattermost__BaseUrl", mattermostPublicUrl)
            .WithEnvironment("ResourceProviders__Mattermost__ServiceUsername", "agileplanner-svc")
            .WithEnvironment("ResourceProviders__Mattermost__ServicePassword", mattermostSvcPassword)
            .WithEnvironment("ResourceProviders__Mattermost__TeamName", "agileplanner")
            .WaitFor(keycloak)
            .WaitForCompletion(migrator)
            .WaitForCompletion(identityProvisioner);

        // React/Redux SPA, served by nginx from a container built from AgilePlanner.WebReact/Dockerfile.
        // nginx reverse-proxies /api -> API (the browser can't reach the internal API, and the proxy
        // avoids its dev-cert/CORS issues). The SPA's in-app login does a direct-grant POST to Keycloak
        // straight from the browser at KEYCLOAK_URL - Keycloak is published on the host at 8080, which
        // the browser can reach, so there is no container->Keycloak hop (that host-gateway path is not
        // reliable under Podman) and the token issuer matches what the API validates.
        //
        // The host ports are PINNED (and configurable) rather than left to Aspire's random
        // assignment: the SPA is an installable PWA, and a service worker's registration,
        // caches, and install state all belong to an exact origin - a port that changes every
        // launch orphans them each time and forces a re-install. Overridable in
        // appsettings.json, or with WebReact__HttpPort / WebReact__HttpsPort env vars, or
        // `--WebReact:HttpsPort=<n>` on the command line - a fixed port can collide, and the
        // override is the escape hatch when it does.
        var webHttpPort = builder.Configuration.GetValue<int>("WebReact:HttpPort", 5100);
        var webHttpsPort = builder.Configuration.GetValue<int>("WebReact:HttpsPort", 5101);

        var webreact = builder.AddDockerfile("webreact", "..", "AgilePlanner.WebReact/Dockerfile")
            .WithHttpEndpoint(port: webHttpPort, targetPort: 80)
            .WithHttpsEndpoint(port: webHttpsPort, targetPort: 443)
            .WithExternalHttpEndpoints()
            .WithEnvironment("API_URL", apiService.GetEndpoint("https"))
            // Keycloak is served over HTTPS on the host at 8080; the browser hits it directly.
            .WithEnvironment("KEYCLOAK_URL", "https://localhost:8080")
            .WithEnvironment("KEYCLOAK_REALM", "agileplanner")
            .WithEnvironment("KEYCLOAK_CLIENT_ID", "agileplanner-spa")
            .WaitFor(apiService)
            .WaitFor(keycloak);

        // Serve the SPA over https with the same dev certificate (already trusted in the
        // browser); the container's entrypoint falls back to a self-signed cert if absent.
        if (devCertDir is not null)
        {
            webreact.WithBindMount(devCertDir, "/etc/nginx/certs", isReadOnly: true);
        }

        // ---- Companion services: Gitea (git hosting) + Wiki.js (docs). Both share the existing
        // Postgres server (their own databases) and the existing Keycloak realm, so every realm
        // user can sign in via Keycloak. Their confidential OIDC clients are provisioned by the
        // identityProvisioner above; the one-time OIDC login-source hookup is done in each app's
        // admin area using the client id/secret exposed here as OIDC_* environment variables. ----

        // Reused Postgres connection parts for the (non-.NET) containers, which expect discrete
        // host/port/user/password/db-name variables rather than a .NET connection string.
        static void AddPostgresEnv(
            EnvironmentCallbackContext ctx,
            IResourceBuilder<Aspire.Hosting.ApplicationModel.PostgresServerResource> pg,
            string prefix, string database, bool hostWithPort, string passwordSuffix)
        {
            var ep = pg.GetEndpoint("tcp");
            var vars = ctx.EnvironmentVariables;
            object user = (object?)pg.Resource.UserNameParameter ?? "postgres";
            if (hostWithPort)
            {
                vars[$"{prefix}HOST"] =
                    ReferenceExpression.Create($"{ep.Property(EndpointProperty.Host)}:{ep.Property(EndpointProperty.Port)}");
            }
            else
            {
                vars[$"{prefix}HOST"] = ep.Property(EndpointProperty.Host);
                vars[$"{prefix}PORT"] = ep.Property(EndpointProperty.Port);
            }
            vars[$"{prefix}NAME"] = database;
            vars[$"{prefix}USER"] = user;
            vars[$"{prefix}{passwordSuffix}"] = pg.Resource.PasswordParameter;
        }

        var gitea = builder.AddDockerfile("gitea", "../../AgilePlanner.Plugins/gitea", "DockerFile")
            .WithHttpEndpoint(port: 3000, targetPort: 3000, name: "http")
            .WithExternalHttpEndpoints()
            .WithVolume("gitea-data", "/data")
            // Postgres (Gitea wants HOST as "host:port", and the password key is PASSWD).
            .WithEnvironment(ctx => AddPostgresEnv(ctx, postgres, "GITEA__database__", "giteadb", hostWithPort: true, passwordSuffix: "PASSWD"))
            .WithEnvironment("GITEA__database__DB_TYPE", "postgres")
            .WithEnvironment("GITEA__database__SSL_MODE", "disable")
            // Skip the first-run install wizard; the environment configuration above is authoritative.
            .WithEnvironment("GITEA__security__INSTALL_LOCK", "true")
            .WithEnvironment("GITEA__server__HTTP_PORT", "3000")
            .WithEnvironment("GITEA__server__DOMAIN", "localhost")
            // Pinned explicitly: gitea's env-to-ini only ADDS/UPDATES app.ini keys, never
            // removes them - a stale PROTOCOL=https left in the data volume from an earlier
            // experiment kept the web server from starting once the cert mount was gone.
            .WithEnvironment("GITEA__server__PROTOCOL", "http")
            .WithEnvironment("GITEA__server__ROOT_URL", giteaPublicUrl + "/")
            // Auto-create a Gitea account for a Keycloak user on their first OAuth sign-in.
            .WithEnvironment("GITEA__service__ALLOW_ONLY_EXTERNAL_REGISTRATION", "true")
            .WithEnvironment("GITEA__oauth2_client__ENABLE_AUTO_REGISTRATION", "true")
            .WithEnvironment("GITEA__oauth2_client__ACCOUNT_LINKING", "auto")
            .WithEnvironment("GITEA__oauth2_client__USERNAME", "nickname")
            // Credentials for wiring the Keycloak OIDC login source (see notes).
            .WithEnvironment("OIDC_ISSUER_URL", "https://localhost:8080/realms/agileplanner")
            .WithEnvironment("OIDC_CLIENT_ID", "gitea")
            .WithEnvironment("OIDC_CLIENT_SECRET", giteaOidcSecret)
            .WaitFor(giteaDb)
            .WaitFor(keycloak)
            .WaitForCompletion(identityProvisioner);

        var wikijs = builder.AddDockerfile("wikijs", "../../AgilePlanner.Plugins/wikijs", "DockerFile")
            .WithHttpEndpoint(port: 3001, targetPort: 3000, name: "http")
            .WithExternalHttpEndpoints()
            // Postgres (Wiki.js wants discrete DB_HOST / DB_PORT).
            .WithEnvironment(ctx => AddPostgresEnv(ctx, postgres, "DB_", "wikijsdb", hostWithPort: false, passwordSuffix: "PASS"))
            .WithEnvironment("DB_TYPE", "postgres")
            // Credentials for wiring the Keycloak OIDC strategy in Wiki.js admin (see notes).
            .WithEnvironment("OIDC_ISSUER_URL", "https://localhost:8080/realms/agileplanner")
            .WithEnvironment("OIDC_CLIENT_ID", "wikijs")
            .WithEnvironment("OIDC_CLIENT_SECRET", wikijsOidcSecret)
            // Only these origins may FRAME the wiki (the app embeds requirement pages).
            // Emitted as a frame-ancestors CSP by the patched security middleware - see the
            // DockerFile. localhost:* covers the app's Aspire-assigned dev port; replace with
            // the app's real origin in a production deployment.
            .WithEnvironment("FRAME_ANCESTORS", "'self' https://localhost:* http://localhost:*")
            .WaitFor(wikijsDb)
            .WaitFor(keycloak)
            .WaitForCompletion(identityProvisioner);

        // Mattermost (team chat), sharing the Postgres server and the Keycloak realm like the
        // other companions. The free Team Edition's only SSO is GitLab-style OAuth 2.0, so
        // Keycloak is wired in as the "GitLab" provider (its OAuth endpoints are generic). The
        // Keycloak client `mattermost`, provisioned above, carries the extra mappers Mattermost's
        // user API needs (username, login, and a numeric id). Server config is via MM_* env;
        // first-run provisioning (the AgilePlanner team, the contact-lookup service account,
        // login-button branding) is done by bootstrap.sh baked into the image - see
        // AgilePlanner.Plugins.Mattermost. The first SSO user to sign in becomes system admin.
        builder.AddDockerfile("mattermost", "../../AgilePlanner.Plugins/mattermost", "DockerFile")
            .WithHttpEndpoint(port: 8065, targetPort: 8065, name: "http")
            .WithExternalHttpEndpoints()
            .WithVolume("mattermost-data", "/mattermost/data")
            .WithVolume("mattermost-config", "/mattermost/config")
            .WithVolume("mattermost-logs", "/mattermost/logs")
            .WithVolume("mattermost-plugins", "/mattermost/plugins")
            .WithVolume("mattermost-client-plugins", "/mattermost/client/plugins")
            // Postgres. Mattermost only accepts a single URL datasource, so the parts are
            // assembled here (the other companions use discrete host/port/user/pass vars).
            // Mattermost parses this with Go's net/url, which REJECTS the URL-reserved
            // characters (e.g. ) } !) that Aspire's generated Postgres password can contain,
            // so the userinfo is resolved here and percent-encoded. We can't just pin a simpler
            // password: the shared Postgres volume already initialized with the generated one,
            // and changing it would break auth for every database on the server. The host/port
            // MUST stay reference expressions so Aspire resolves them in the CONTAINER's network
            // context (postgres.dev.internal:5432), not the host's proxy (localhost:<random>).
            .WithEnvironment(async ctx =>
            {
                var ep = postgres.GetEndpoint("tcp");
                var host = ep.Property(EndpointProperty.Host);
                var port = ep.Property(EndpointProperty.Port);
                var pw = postgres.Resource.PasswordParameter is { } pwParam
                    ? await ((Aspire.Hosting.ApplicationModel.IValueProvider)pwParam).GetValueAsync(ctx.CancellationToken) ?? ""
                    : "";
                var user = postgres.Resource.UserNameParameter is { } userParam
                    ? await ((Aspire.Hosting.ApplicationModel.IValueProvider)userParam).GetValueAsync(ctx.CancellationToken) ?? "postgres"
                    : "postgres";
                var userInfo = $"{Uri.EscapeDataString(user)}:{Uri.EscapeDataString(pw)}";
                ctx.EnvironmentVariables["MM_SQLSETTINGS_DATASOURCE"] =
                    ReferenceExpression.Create($"postgres://{userInfo}@{host}:{port}/mattermostdb?sslmode=disable&connect_timeout=10");
            })
            .WithEnvironment("MM_SQLSETTINGS_DRIVERNAME", "postgres")
            .WithEnvironment("MM_SERVICESETTINGS_SITEURL", mattermostPublicUrl)
            // Local-mode socket for the bootstrap script's mmctl provisioning (team + service
            // account - see AgilePlanner.Plugins.Mattermost/bootstrap.sh).
            .WithEnvironment("MM_SERVICESETTINGS_ENABLELOCALMODE", "true")
            // No "What's the name of your organization?" wizard for the first admin - the
            // AgilePlanner team is provisioned by the bootstrap script instead.
            .WithEnvironment("MM_SERVICESETTINGS_ENABLEONBOARDINGFLOW", "false")
            // Every user is auto-joined to the AgilePlanner team on login and can't leave it,
            // so nobody ever sees the "join a team" picker.
            .WithEnvironment("MM_TEAMSETTINGS_EXPERIMENTALPRIMARYTEAM", "agileplanner")
            // Credentials the bootstrap script creates the contact-lookup service account with
            // (the API's Mattermost plugin logs in with the same values below).
            .WithEnvironment("AP_SVC_USERNAME", "agileplanner-svc")
            .WithEnvironment("AP_SVC_EMAIL", "svc-mattermost@agileplanner.local")
            .WithEnvironment("AP_SVC_PASSWORD", mattermostSvcPassword)
            // GitLab OAuth 2.0 pointed at Keycloak. Split horizon (same as the other services):
            // the BROWSER is redirected to AUTHENDPOINT (public Keycloak), while the Mattermost
            // SERVER exchanges the code and reads the profile at TOKEN/USERAPI (internal Keycloak).
            // SCOPE deliberately OMITS "openid": Mattermost only registers the "gitlab" provider
            // and reroutes to a non-existent "openid" provider if the scope contains that word.
            // Keycloak's userinfo still needs the openid scope, so the provisioner instead attaches
            // an "openid" DEFAULT client scope to the mattermost client (see EnsureMattermostClientAsync)
            // so tokens carry it without Mattermost asking. The gitlab provider reads the numeric id /
            // username / login / email / name that the client's mappers add to userinfo.
            .WithEnvironment("MM_GITLABSETTINGS_ENABLE", "true")
            .WithEnvironment("MM_GITLABSETTINGS_ID", "mattermost")
            .WithEnvironment("MM_GITLABSETTINGS_BUTTONTEXT", "Login with Keycloak")
            .WithEnvironment("MM_GITLABSETTINGS_SECRET", mattermostOidcSecret)
            .WithEnvironment("MM_GITLABSETTINGS_SCOPE", "profile email")
            .WithEnvironment("MM_GITLABSETTINGS_AUTHENDPOINT", "https://localhost:8080/realms/agileplanner/protocol/openid-connect/auth")
            .WithEnvironment("MM_GITLABSETTINGS_TOKENENDPOINT",
                ReferenceExpression.Create($"{keycloak.GetEndpoint("http-internal")}/realms/agileplanner/protocol/openid-connect/token"))
            .WithEnvironment("MM_GITLABSETTINGS_USERAPIENDPOINT",
                ReferenceExpression.Create($"{keycloak.GetEndpoint("http-internal")}/realms/agileplanner/protocol/openid-connect/userinfo"))
            .WaitFor(mattermostDb)
            .WaitFor(keycloak)
            .WaitForCompletion(identityProvisioner);

        // Jenkins CI: file-based (volume), configured entirely by configuration-as-code baked
        // into the image (Jenkins/casc.yaml) - no setup wizard, pipeline+git+gitea plugins
        // preinstalled, and a seeded "demo-pipeline" job. Jobs reach Gitea container-to-
        // container at http://gitea.dev.internal:3000. Jenkins' own port is NOT published on
        // the host: its reverse-proxy security realm trusts X-Forwarded-* identity headers,
        // so every request must come through the SSO gateway below.
        var jenkins = builder.AddDockerfile("jenkins", "../../AgilePlanner.Plugins/jenkins", "DockerFile")
            .WithHttpEndpoint(targetPort: 8080, name: "http")
            .WithVolume("jenkins-data", "/var/jenkins_home")
            .WithEnvironment("JENKINS_PUBLIC_URL", jenkinsPublicUrl + "/")
            // The companion Gitea, reachable from Jenkins jobs for checkout/scanning.
            .WithEnvironment("GITEA_INTERNAL_URL", "http://gitea.dev.internal:3000");

        // SSO gateway for Jenkins: oauth2-proxy owns the public 8090 port. Browsers get the
        // Keycloak authorization-code login; API calls carrying a realm bearer token - the
        // "run pipeline as the user who clicked" path - are validated against the realm's
        // JWKS and passed straight through (skip-jwt-bearer-tokens). Either way Jenkins
        // receives the identity as X-Forwarded-* headers via its reverse-proxy realm, so
        // builds are attributed to the actual person.
        builder.AddContainer("jenkins-proxy", "quay.io/oauth2-proxy/oauth2-proxy", "v7.6.0")
            .WithHttpEndpoint(port: 8090, targetPort: 4180, name: "http")
            .WithExternalHttpEndpoints()
            .WithEnvironment("OAUTH2_PROXY_HTTP_ADDRESS", "0.0.0.0:4180")
            .WithEnvironment("OAUTH2_PROXY_UPSTREAMS", ReferenceExpression.Create($"{jenkins.GetEndpoint("http")}/"))
            .WithEnvironment("OAUTH2_PROXY_PROVIDER", "oidc")
            .WithEnvironment("OAUTH2_PROXY_PROVIDER_DISPLAY_NAME", "Keycloak")
            .WithEnvironment("OAUTH2_PROXY_CLIENT_ID", "jenkins")
            .WithEnvironment("OAUTH2_PROXY_CLIENT_SECRET", jenkinsOidcSecret)
            // Cookie encryption key - fixed dev value (must be exactly 16/24/32 bytes).
            .WithEnvironment("OAUTH2_PROXY_COOKIE_SECRET", "AgilePlannerJenkinsProxy0123456!")
            .WithEnvironment("OAUTH2_PROXY_COOKIE_SECURE", "false")
            // CRITICAL on localhost: cookies ignore ports, so this proxy's session cookie is
            // sent to EVERY localhost service. The default session embeds the encrypted OIDC
            // tokens (several KB, chunked) and blows other services' header limits (Gitea
            // answers 431 on sign-in). Minimal sessions keep just the identity - all the
            // upstream Jenkins needs for its X-Forwarded-* headers - in a few hundred bytes.
            .WithEnvironment("OAUTH2_PROXY_SESSION_COOKIE_MINIMAL", "true")
            .WithEnvironment("OAUTH2_PROXY_EMAIL_DOMAINS", "*")
            .WithEnvironment("OAUTH2_PROXY_REDIRECT_URL", jenkinsPublicUrl + "/oauth2/callback")
            // Split horizon, same as the other companions: the issuer and the browser login
            // URL are the public Keycloak; token redemption and JWKS fetches use the internal
            // plain-http endpoint. Discovery is skipped because the public issuer URL isn't
            // resolvable from inside a container.
            .WithEnvironment("OAUTH2_PROXY_OIDC_ISSUER_URL",
                ReferenceExpression.Create($"{keycloakPublicUrl}/realms/agileplanner"))
            .WithEnvironment("OAUTH2_PROXY_SKIP_OIDC_DISCOVERY", "true")
            .WithEnvironment("OAUTH2_PROXY_LOGIN_URL",
                ReferenceExpression.Create($"{keycloakPublicUrl}/realms/agileplanner/protocol/openid-connect/auth"))
            .WithEnvironment("OAUTH2_PROXY_REDEEM_URL",
                ReferenceExpression.Create($"{keycloak.GetEndpoint("http-internal")}/realms/agileplanner/protocol/openid-connect/token"))
            .WithEnvironment("OAUTH2_PROXY_OIDC_JWKS_URL",
                ReferenceExpression.Create($"{keycloak.GetEndpoint("http-internal")}/realms/agileplanner/protocol/openid-connect/certs"))
            // Accept realm bearer tokens on API calls. SPA-issued access tokens carry the
            // realm's default audiences ("account", sometimes the SPA client id), not this
            // client's - allow those explicitly.
            .WithEnvironment("OAUTH2_PROXY_SKIP_JWT_BEARER_TOKENS", "true")
            .WithEnvironment("OAUTH2_PROXY_OIDC_EXTRA_AUDIENCES", "account,agileplanner-spa")
            .WithEnvironment("OAUTH2_PROXY_INSECURE_OIDC_ALLOW_UNVERIFIED_EMAIL", "true")
            // Forward identity headers (X-Forwarded-User/-Email/-Preferred-Username) that
            // Jenkins' reverse-proxy realm reads, and go straight to Keycloak on login.
            .WithEnvironment("OAUTH2_PROXY_PASS_USER_HEADERS", "true")
            .WithEnvironment("OAUTH2_PROXY_SKIP_PROVIDER_BUTTON", "true")
            // Anonymous read of the JSON API, so the reference provider's enrichment and
            // search GETs keep working without credentials (Jenkins allows anonymous read).
            .WithEnvironment("OAUTH2_PROXY_SKIP_AUTH_ROUTES", "GET=^/api/json,GET=^/job/.*/api/json")
            .WaitFor(jenkins)
            .WaitFor(keycloak)
            .WaitForCompletion(identityProvisioner);

        // Wiki.js v2 has no env-based admin seeding - its first-run setup wizard POSTs to
        // /finalize. This one-shot waits for Wiki.js's setup server (reached via the Aspire-resolved
        // WIKIJS_URL, not a raw hostname), then finalizes it with the default admin account so the
        // wiki comes up ready to use (login is by email). On a re-run where the wiki is already
        // configured there is no setup server, so the /finalize POST 404s harmlessly.
        var wikijsSetupScript = LoadScript(builder, "../../AgilePlanner.Plugins/wikijs/setup.sh");

        builder.AddContainer("wikijs-setup", "curlimages/curl", "latest")
            .WithEntrypoint("/bin/sh")
            .WithArgs("-c", wikijsSetupScript)
            // Aspire resolves this to Wiki.js's internal container address (as with the SPA's API_URL).
            .WithEnvironment("WIKIJS_URL", wikijs.GetEndpoint("http"))
            .WithEnvironment("ADMIN_EMAIL", "admin@agileplanner.local")
            .WithEnvironment("ADMIN_PASSWORD", wikijsAdminPassword)
            .WithEnvironment("SITE_URL", wikijsPublicUrl)
            .WaitFor(wikijs);

        // ---- Auto-configure Keycloak as an OIDC login provider for both services. ----

        // Gitea: its OAuth2 login sources live in the DB, so there's no env for it - but the CLI
        // `gitea admin auth add-oauth` handles it. This one-shot uses the SAME image + the shared
        // gitea-data volume (so it reads the same app.ini / SECRET_KEY + DB config), waits for the
        // schema, then adds (or updates, so it's idempotent) the Keycloak source.
        // NOTE: the image's entrypoint runs this as root, but the gitea CLI refuses to run as
        // root - every call goes through `su-exec git`. Scopes must be repeated flags (a single
        // space-separated string would be stored as one bogus scope).
        var giteaOidcScript = LoadScript(builder, "../../AgilePlanner.Plugins/gitea/oidc-setup.sh");

        builder.AddContainer("gitea-oidc-setup", "gitea/gitea", "1.22")
            // Same data volume as Gitea -> same app.ini (DB config + SECRET_KEY used to encrypt the
            // stored client secret). Default entrypoint runs our command as the git user.
            .WithVolume("gitea-data", "/data")
            .WithArgs("/bin/sh", "-c", giteaOidcScript)
            .WithEnvironment("GITEA_WORK_DIR", "/data")
            // Local admin account; the Keycloak admin's SSO auto-links to it by email.
            .WithEnvironment("GITEA_ADMIN_EMAIL", "admin@agileplanner.local")
            .WithEnvironment("GITEA_ADMIN_PASSWORD", keycloakAdminPassword)
            .WithEnvironment("OIDC_CLIENT_ID", "gitea")
            .WithEnvironment("OIDC_CLIENT_SECRET", giteaOidcSecret)
            // The Gitea CONTAINER fetches this at source-creation and login time, so it must be
            // the internal Keycloak endpoint. With KC_HOSTNAME pinned + backchannel dynamic, the
            // discovery doc it returns has browser-facing frontend URLs (authorization endpoint)
            // and container-facing backchannel URLs (token endpoint) - both sides reachable.
            .WithEnvironment("OIDC_DISCOVERY_URL",
                ReferenceExpression.Create($"{keycloak.GetEndpoint("http-internal")}/realms/agileplanner/.well-known/openid-configuration"))
            .WaitFor(gitea);

        // Wiki.js: auth strategies live in the DB and are set via the GraphQL admin API. This
        // one-shot logs in as the admin (which only succeeds once the finalize above has run and
        // Wiki.js rebooted), ensures a "Contributors" group with page permissions (SSO users with
        // NO group can't read anything), then calls updateStrategies with BOTH local (preserved,
        // so the admin is never locked out) and the Keycloak OIDC strategy. The split URLs matter:
        // the BROWSER follows authorizationURL/logoutURL (public Keycloak), while the Wiki.js
        // CONTAINER calls tokenURL/userInfoURL (internal Keycloak). KC_HOSTNAME pins the token
        // issuer to the public URL, so `issuer` uses the public realm URL.
        var wikijsOidcScript = LoadScript(builder, "../../AgilePlanner.Plugins/wikijs/oidc-setup.sh");

        builder.AddContainer("wikijs-oidc-setup", "alpine", "3.20")
            .WithEntrypoint("/bin/sh")
            .WithArgs("-c", wikijsOidcScript)
            .WithEnvironment("WIKIJS_URL", wikijs.GetEndpoint("http"))
            .WithEnvironment("WIKI_PUBLIC_URL", wikijsPublicUrl)
            .WithEnvironment("KC_PUBLIC_URL", keycloakPublicUrl)
            // Resolves to Keycloak's internal plain-http address - reachable from Wiki.js, no TLS.
            .WithEnvironment("KC_INTERNAL_URL", keycloak.GetEndpoint("http-internal"))
            .WithEnvironment("ADMIN_EMAIL", "admin@agileplanner.local")
            .WithEnvironment("ADMIN_PASSWORD", wikijsAdminPassword)
            .WithEnvironment("OIDC_CLIENT_ID", "wikijs")
            .WithEnvironment("OIDC_CLIENT_SECRET", wikijsOidcSecret)
            .WaitFor(wikijs);

        builder.Build().Run();
    }

    /// <summary>Loads a companion-container shell script from the repo (relative to the
    /// AppHost project), stripping CR so busybox sh never chokes on Windows line endings.</summary>
    private static string LoadScript(IDistributedApplicationBuilder builder, string relativePath) =>
        File.ReadAllText(Path.Combine(builder.AppHostDirectory, relativePath)).Replace("\r", "");

    /// <summary>
    /// Exports the shared ASP.NET Core dev certificate (cert + key, PEM) to a temp folder for
    /// mounting into the nginx container. Returns null when export fails (e.g. no dev cert),
    /// in which case the container generates its own self-signed certificate instead.
    /// Delete the folder to force a re-export after renewing the dev cert.
    /// </summary>
    private static string? ExportDevCertificate()
    {
        try
        {
            var dir = Path.Combine(Path.GetTempPath(), "agileplanner-dev-cert");
            Directory.CreateDirectory(dir);
            var crt = Path.Combine(dir, "tls.crt");
            var key = Path.Combine(dir, "tls.key");
            if (File.Exists(crt) && File.Exists(key))
            {
                return dir;
            }

            var startInfo = new System.Diagnostics.ProcessStartInfo
            {
                FileName = "dotnet",
                Arguments = $"dev-certs https --export-path \"{crt}\" --format Pem --no-password",
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            using var process = System.Diagnostics.Process.Start(startInfo);
            process?.WaitForExit();
            return process?.ExitCode == 0 && File.Exists(crt) && File.Exists(key) ? dir : null;
        }
        catch
        {
            return null;
        }
    }
}