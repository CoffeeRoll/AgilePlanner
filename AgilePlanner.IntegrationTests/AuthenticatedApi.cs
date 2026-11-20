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
/// <para>
/// This exists because every consequential plugin endpoint is gated on a Keycloak realm role, and
/// nothing had ever exercised one through that gate. The unit tests construct services directly, so
/// they prove the rules and say nothing about whether the door is locked.
/// </para>
/// <para>
/// The token is minted through the password grant against the SPA client, which the provisioner
/// creates with directAccessGrantsEnabled, as the seeded "admin" user the provisioner also creates
/// and gives the realm role "admin" - the exact role SystemAdmin.IsSystemAdmin looks for. No part
/// of that is special test configuration; it is the deployment's own bootstrap.
/// </para>
/// <para>
/// By default the fixture starts the stack through the AppHost, which takes minutes. With
/// <c>AGP_TEST_STACK=running</c> it uses a stack already started with
/// <c>dotnet run --project AgilePlanner.AppHost</c> instead, so that a run takes seconds while a
/// test is being written.
/// </para>
/// </remarks>
public sealed class AuthenticatedApi : IAsyncLifetime
{
    private DistributedApplication? _app;
    private HttpClient? _keycloak;
    private WebBrowser? _browser;
    private readonly SemaphoreSlim _browserStart = new(1, 1);

    public HttpClient Admin { get; private set; } = default!;

    /// <summary>
    /// Carries no token at all - for asserting refusals.
    /// </summary>
    public HttpClient Anonymous { get; private set; } = default!;

    private const string Realm = "agileplanner";
    private const string SpaClient = "agileplanner-spa";
    private const string AdminUser = "admin";
    private const string AdminPassword = "Admin123!";

    /// <summary>
    /// Where Keycloak and the web app are served, as the AppHost declares them. Both are fixed: the
    /// web container is told Keycloak's address as a literal.
    /// </summary>
    private static readonly Uri KeycloakAddress = new("https://localhost:8080/");
    private static readonly Uri WebAddress = new("https://localhost:5101/");

    public async ValueTask InitializeAsync()
    {
        if (Environment.GetEnvironmentVariable("AGP_TEST_STACK") == "running")
        {
            UseRunningStack();
        }
        else
        {
            await StartStackAsync();
        }
    }

    private async Task StartStackAsync()
    {
        var builder = await DistributedApplicationTestingBuilder
            .CreateAsync<Projects.AgilePlanner_AppHost>();

        // The ports the AppHost declares, not random ones. The testing builder randomizes them by
        // default, but the web container is told where Keycloak is as a fixed address
        // (https://localhost:8080), so in a browser, signing in would reach nothing. It also means
        // a stack started by hand must be stopped before these run, unless they are told to use it.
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

        _keycloak = _app.CreateHttpClient("keycloak");
        Anonymous = _app.CreateHttpClient("apiservice");
        Admin = AdminClient(_app.GetEndpoint("apiservice", "https"));
    }

    /// <summary>
    /// A stack started by hand, at the addresses the AppHost declares. The API is reached through
    /// the web container's own /api proxy, as the browser reaches it, which needs no knowledge of
    /// the port the API was given.
    /// </summary>
    private void UseRunningStack()
    {
        Web = WebAddress;
        _keycloak = new HttpClient { BaseAddress = KeycloakAddress };
        Anonymous = new HttpClient { BaseAddress = WebAddress };
        Admin = AdminClient(WebAddress);
    }

    private HttpClient AdminClient(Uri api) =>
        new(new AdminToken(_keycloak!) { InnerHandler = new HttpClientHandler() }) { BaseAddress = api };

    /// <summary>
    /// Puts the administrator's token on every request, and mints a fresh one before the last
    /// expires. The realm's access tokens last five minutes, and a full run takes longer.
    /// </summary>
    private sealed class AdminToken(HttpClient keycloak) : DelegatingHandler
    {
        private readonly SemaphoreSlim _mint = new(1, 1);
        private string? _token;
        private DateTimeOffset _renewAt;

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await TokenAsync(cancellationToken));
            return await base.SendAsync(request, cancellationToken);
        }

        private async Task<string> TokenAsync(CancellationToken ct)
        {
            await _mint.WaitAsync(ct);
            try
            {
                if (_token is null || DateTimeOffset.UtcNow >= _renewAt)
                {
                    var (token, lifetime) = await MintAdminTokenAsync(keycloak, ct);
                    _token = token;
                    // A minute early, so that no request sets out with a token about to lapse.
                    _renewAt = DateTimeOffset.UtcNow + lifetime - TimeSpan.FromMinutes(1);
                }
                return _token;
            }
            finally
            {
                _mint.Release();
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _mint.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    /// <summary>
    /// Password grant against the SPA client, as the seeded realm administrator.
    /// </summary>
    private static async Task<(string Token, TimeSpan Lifetime)> MintAdminTokenAsync(HttpClient keycloak, CancellationToken ct)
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

        var json = JsonDocument.Parse(body).RootElement;
        var token = json.GetProperty("access_token").GetString()
            ?? throw new InvalidOperationException("Token response carried no access_token.");
        return (token, TimeSpan.FromSeconds(json.GetProperty("expires_in").GetInt32()));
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
        _keycloak?.Dispose();
        if (_app is not null)
        {
            await _app.DisposeAsync();
        }
    }
}
