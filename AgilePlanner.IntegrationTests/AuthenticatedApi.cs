using Aspire.Hosting;
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.IntegrationTests;

/// <summary>
/// The whole application, running, with an HttpClient that is genuinely authorized.
/// </summary>
/// <remarks>
/// This exists because every consequential plugin endpoint is gated on a Keycloak realm role, and
/// nothing had ever exercised one through that gate. The unit tests construct services directly, so
/// they prove the rules and say nothing about whether the door is locked.
///
/// The token is minted through the password grant against the SPA client, which the provisioner
/// creates with directAccessGrantsEnabled, as the seeded "admin" user the provisioner also creates
/// and gives the realm role "admin" - the exact role SystemAdmin.IsSystemAdmin looks for. No part
/// of that is special test configuration; it is the deployment's own bootstrap.
/// </remarks>
public sealed class AuthenticatedApi : IAsyncLifetime
{
    private DistributedApplication? _app;
    private WebBrowser? _browser;
    private readonly SemaphoreSlim _browserStart = new(1, 1);

    public HttpClient Admin { get; private set; } = default!;

    /// <summary>
    /// Authenticated as a real, non-admin user - for asserting refusals.
    /// </summary>
    public HttpClient Anonymous { get; private set; } = default!;

    private const string Realm = "agileplanner";
    private const string SpaClient = "agileplanner-spa";
    private const string AdminUser = "admin";
    private const string AdminPassword = "Admin123!";

    public async ValueTask InitializeAsync()
    {
        var builder = await DistributedApplicationTestingBuilder
            .CreateAsync<Projects.AgilePlanner_AppHost>();

        // The ports the AppHost declares, not random ones. The testing builder randomizes them by
        // default, but the web container is told where Keycloak is as a fixed address
        // (https://localhost:8080), so in a browser, signing in would reach nothing. It also means
        // a stack started by hand must be stopped before these run.
        builder.Configuration["DcpPublisher:RandomizePorts"] = "false";

        _app = await builder.BuildAsync();
        await _app.StartAsync();

        // Containers, a database migration and a Keycloak realm import all have to land before
        // anything here is meaningful, and they are not fast on a cold image cache.
        var ready = new CancellationTokenSource(TimeSpan.FromMinutes(10)).Token;
        await _app.ResourceNotifications.WaitForResourceHealthyAsync("keycloak", ready);
        await _app.ResourceNotifications.WaitForResourceHealthyAsync("apiservice", ready);
        // The web app is a container built from the repository's Dockerfile, so on a cold cache it
        // is the last thing ready.
        await _app.ResourceNotifications.WaitForResourceHealthyAsync("webreact", ready);
        Web = _app.GetEndpoint("webreact", "https");

        Anonymous = _app.CreateHttpClient("apiservice");

        var token = await MintAdminTokenAsync(_app.CreateHttpClient("keycloak"), ready);
        Admin = _app.CreateHttpClient("apiservice");
        Admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    /// <summary>
    /// Password grant against the SPA client, as the seeded realm administrator.
    /// </summary>
    private static async Task<string> MintAdminTokenAsync(HttpClient keycloak, CancellationToken ct)
    {
        var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "password",
            ["client_id"] = SpaClient,
            ["username"] = AdminUser,
            ["password"] = AdminPassword,
            ["scope"] = "openid",
        });

        var response = await keycloak.PostAsync(
            $"/realms/{Realm}/protocol/openid-connect/token", form, ct);
        var body = await response.Content.ReadAsStringAsync(ct);

        if (!response.IsSuccessStatusCode)
        {
            // Naming the realm and client here, because the usual cause is the provisioner not
            // having finished rather than the credentials being wrong.
            throw new InvalidOperationException(
                $"Could not mint a token for '{AdminUser}' on realm '{Realm}' via client " +
                $"'{SpaClient}': {(int)response.StatusCode} {body}");
        }

        return JsonDocument.Parse(body).RootElement.GetProperty("access_token").GetString()
            ?? throw new InvalidOperationException("Token response carried no access_token.");
    }

    /// <summary>
    /// Where the web app is served.
    /// </summary>
    public Uri Web { get; private set; } = default!;

    /// <summary>
    /// A browser for the web app, started the first time a test asks, so that a run of the API
    /// tests alone never installs or launches one.
    /// </summary>
    public async Task<WebBrowser> BrowserAsync()
    {
        await _browserStart.WaitAsync();
        try
        {
            return _browser ??= await WebBrowser.StartAsync(Web);
        }
        finally
        {
            _browserStart.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_browser is not null)
        {
            await _browser.DisposeAsync();
        }
        _browserStart.Dispose();
        Admin?.Dispose();
        Anonymous?.Dispose();
        if (_app is not null)
        {
            await _app.DisposeAsync();
        }
    }
}
