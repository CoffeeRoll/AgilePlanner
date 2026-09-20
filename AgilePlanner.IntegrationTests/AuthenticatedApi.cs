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

        _app = await builder.BuildAsync();
        await _app.StartAsync();

        // Containers, a database migration and a Keycloak realm import all have to land before
        // anything here is meaningful, and they are not fast on a cold image cache.
        var ready = new CancellationTokenSource(TimeSpan.FromMinutes(10)).Token;
        await _app.ResourceNotifications.WaitForResourceHealthyAsync("keycloak", ready);
        await _app.ResourceNotifications.WaitForResourceHealthyAsync("apiservice", ready);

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

    public async ValueTask DisposeAsync()
    {
        Admin?.Dispose();
        Anonymous?.Dispose();
        if (_app is not null)
        {
            await _app.DisposeAsync();
        }
    }
}
