public partial class Program
{
    private static void Main(string[] args)
    {
        var builder = DistributedApplication.CreateBuilder(args);

        // Explicit Keycloak bootstrap admin credentials so the IdentityProvisioner
        // can authenticate against the admin REST API with known values.
        var keycloakAdminUser = builder.AddParameter("keycloak-admin-username", "admin");
        var keycloakAdminPassword = builder.AddParameter("keycloak-admin-password", "Admin123!", secret: true);

        var keycloak = builder.AddKeycloak("keycloak", 8080, keycloakAdminUser, keycloakAdminPassword)
            .WithDataVolume()
            .WithExternalHttpEndpoints();

        // Add a Postgres database instance named "postgres" to be shared by multiple services.
        var postgres = builder.AddPostgres("postgres")
            .WithDataVolume();

        // Add a specific database named "postgresdb" within the "postgres" instance.
        var postgresDb = postgres.AddDatabase("postgresdb");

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
            // Pass Keycloak's concrete URL so the provisioner does not depend on
            // HttpClient service-discovery resolution (which fell back to DNS).
            .WithEnvironment("Keycloak__BaseUrl", keycloak.GetEndpoint("http"))
            .WaitFor(keycloak)
            .WaitForCompletion(migrator);

        // Add the API service project and configure a health check endpoint and a reference to the Postgres database.
        var apiService = builder.AddProject<Projects.AgilePlanner_ApiService>("apiservice")
            .WithHttpHealthCheck("/health")
            .WithReference(postgresDb)
            .WithReference(keycloak)
            .WithReference(identityProvisioner)
            .WaitFor(keycloak)
            .WaitForCompletion(migrator)
            .WaitForCompletion(identityProvisioner);

        // React/Redux SPA, served by nginx from a container built from AgilePlanner.WebReact/Dockerfile.
        // nginx reverse-proxies /api -> API (the browser can't reach the internal API, and the proxy
        // avoids its dev-cert/CORS issues). The SPA's in-app login does a direct-grant POST to Keycloak
        // straight from the browser at KEYCLOAK_URL — Keycloak is published on the host at 8080, which
        // the browser can reach, so there is no container->Keycloak hop (that host-gateway path is not
        // reliable under Podman) and the token issuer matches what the API validates.
        var webreact = builder.AddDockerfile("webreact", "../AgilePlanner.WebReact")
            .WithHttpEndpoint(targetPort: 80)
            .WithHttpsEndpoint(targetPort: 443)
            .WithExternalHttpEndpoints()
            .WithEnvironment("API_URL", apiService.GetEndpoint("https"))
            // Keycloak is served over HTTPS on the host at 8080; the browser hits it directly.
            .WithEnvironment("KEYCLOAK_URL", "https://localhost:8080")
            .WithEnvironment("KEYCLOAK_REALM", "agileplanner")
            .WithEnvironment("KEYCLOAK_CLIENT_ID", "agileplanner-spa")
            .WaitFor(apiService)
            .WaitFor(keycloak);

        // Serve the SPA over https with the SAME ASP.NET dev certificate the other services
        // use (already trusted in the browser). Exported as PEM and mounted read-only; the
        // container's entrypoint falls back to a self-signed cert if the mount is absent.
        var devCertDir = ExportDevCertificate();
        if (devCertDir is not null)
        {
            webreact.WithBindMount(devCertDir, "/etc/nginx/certs", isReadOnly: true);
        }

        builder.Build().Run();
    }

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