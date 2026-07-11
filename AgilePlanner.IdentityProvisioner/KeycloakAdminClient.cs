using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AgilePlanner.IdentityProvisioner;

/// <summary>
/// Thin wrapper around the Keycloak Admin REST API. All operations are idempotent:
/// they create the resource only if it does not already exist.
/// </summary>
public class KeycloakAdminClient(HttpClient _http, ILogger<KeycloakAdminClient> _logger)
{
    /// <summary>
    /// Polls the master realm token endpoint until Keycloak is reachable, then
    /// authenticates with the bootstrap admin credentials and stores the bearer token.
    /// </summary>
    public async Task AuthenticateAsync(string adminUsername, string adminPassword, CancellationToken ct)
    {
        const int maxRetries = 30;

        for (var attempt = 1; attempt <= maxRetries; attempt++)
        {
            try
            {
                using var content = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["grant_type"] = "password",
                    ["client_id"] = "admin-cli",
                    ["username"] = adminUsername,
                    ["password"] = adminPassword
                });

                using var response = await _http.PostAsync(
                    "/realms/master/protocol/openid-connect/token", content, ct);

                if (response.IsSuccessStatusCode)
                {
                    var json = await response.Content.ReadFromJsonAsync<JsonObject>(cancellationToken: ct);
                    var token = json?["access_token"]?.GetValue<string>();
                    if (!string.IsNullOrEmpty(token))
                    {
                        _http.DefaultRequestHeaders.Authorization =
                            new AuthenticationHeaderValue("Bearer", token);
                        _logger.LogInformation("Authenticated against Keycloak admin API.");
                        return;
                    }
                }

                _logger.LogInformation(
                    "Waiting for Keycloak (attempt {Attempt}/{Max}, status {Status})...",
                    attempt, maxRetries, response.StatusCode);
            }
            catch (Exception ex)
            {
                _logger.LogInformation(
                    "Waiting for Keycloak (attempt {Attempt}/{Max}): {Message}",
                    attempt, maxRetries, ex.Message);
            }

            await Task.Delay(TimeSpan.FromSeconds(5), ct);
        }

        throw new InvalidOperationException("Unable to authenticate against Keycloak after multiple attempts.");
    }

    public async Task EnsureRealmAsync(string realm, CancellationToken ct)
    {
        using var existing = await _http.GetAsync($"/admin/realms/{realm}", ct);
        if (existing.IsSuccessStatusCode)
        {
            _logger.LogInformation("Realm '{Realm}' already exists.", realm);
            return;
        }

        var body = new JsonObject
        {
            ["realm"] = realm,
            ["enabled"] = true,
            ["registrationAllowed"] = false,
            ["loginWithEmailAllowed"] = true,
            ["duplicateEmailsAllowed"] = false
        };

        using var response = await _http.PostAsJsonAsync("/admin/realms", body, ct);
        await EnsureCreatedAsync(response, $"realm '{realm}'");
        _logger.LogInformation("Created realm '{Realm}'.", realm);
    }

    /// <summary>Ensures a client scope exists; returns its id.</summary>
    public async Task<string> EnsureClientScopeAsync(string realm, string scopeName, CancellationToken ct)
    {
        var scopes = await _http.GetFromJsonAsync<JsonArray>(
            $"/admin/realms/{realm}/client-scopes", ct) ?? new JsonArray();

        var existing = FindByProperty(scopes, "name", scopeName);
        if (existing is not null)
        {
            return existing["id"]!.GetValue<string>();
        }

        var body = new JsonObject
        {
            ["name"] = scopeName,
            ["protocol"] = "openid-connect",
            ["attributes"] = new JsonObject
            {
                ["include.in.token.scope"] = "true",
                ["display.on.consent.screen"] = "false"
            }
        };

        using var response = await _http.PostAsJsonAsync(
            $"/admin/realms/{realm}/client-scopes", body, ct);
        await EnsureCreatedAsync(response, $"client scope '{scopeName}'");

        scopes = await _http.GetFromJsonAsync<JsonArray>(
            $"/admin/realms/{realm}/client-scopes", ct) ?? new JsonArray();
        var created = FindByProperty(scopes, "name", scopeName)
            ?? throw new InvalidOperationException($"Client scope '{scopeName}' was not created.");
        _logger.LogInformation("Created client scope '{Scope}'.", scopeName);
        return created["id"]!.GetValue<string>();
    }

    /// <summary>Ensures the public web client exists with PKCE and an audience mapper.</summary>
    public async Task EnsureWebClientAsync(
        string realm, string clientId, string scopeId, string scopeName, string apiAudience, CancellationToken ct)
    {
        var clients = await _http.GetFromJsonAsync<JsonArray>(
            $"/admin/realms/{realm}/clients?clientId={Uri.EscapeDataString(clientId)}", ct) ?? new JsonArray();

        string clientUuid;
        if (clients.Count > 0)
        {
            clientUuid = clients[0]!["id"]!.GetValue<string>();
            _logger.LogInformation("Client '{ClientId}' already exists.", clientId);
        }
        else
        {
            var body = new JsonObject
            {
                ["clientId"] = clientId,
                ["enabled"] = true,
                ["protocol"] = "openid-connect",
                ["publicClient"] = true,
                ["standardFlowEnabled"] = true,
                ["directAccessGrantsEnabled"] = true,
                ["redirectUris"] = new JsonArray("*"),
                ["webOrigins"] = new JsonArray("*"),
                ["attributes"] = new JsonObject
                {
                    ["pkce.code.challenge.method"] = "S256",
                    ["post.logout.redirect.uris"] = "*"
                },
                ["protocolMappers"] = new JsonArray
                {
                    new JsonObject
                    {
                        ["name"] = "api-audience",
                        ["protocol"] = "openid-connect",
                        ["protocolMapper"] = "oidc-audience-mapper",
                        ["config"] = new JsonObject
                        {
                            ["included.client.audience"] = apiAudience,
                            ["access.token.claim"] = "true",
                            ["id.token.claim"] = "false"
                        }
                    }
                }
            };

            using var response = await _http.PostAsJsonAsync(
                $"/admin/realms/{realm}/clients", body, ct);
            await EnsureCreatedAsync(response, $"client '{clientId}'");

            clients = await _http.GetFromJsonAsync<JsonArray>(
                $"/admin/realms/{realm}/clients?clientId={Uri.EscapeDataString(clientId)}", ct) ?? new JsonArray();
            clientUuid = clients[0]!["id"]!.GetValue<string>();
            _logger.LogInformation("Created client '{ClientId}'.", clientId);
        }

        // Attach the custom scope as a default scope so it is included in tokens.
        using var assign = await _http.PutAsync(
            $"/admin/realms/{realm}/clients/{clientUuid}/default-client-scopes/{scopeId}",
            content: null, ct);
        if (!assign.IsSuccessStatusCode && assign.StatusCode != HttpStatusCode.Conflict)
        {
            _logger.LogWarning("Could not assign scope '{Scope}' to client (status {Status}).",
                scopeName, assign.StatusCode);
        }
    }

    /// <summary>
    /// Ensures a confidential OIDC client (authorization-code flow with a client secret) exists
    /// for a server-side app such as Gitea or Wiki.js. Redirect URIs are left open ("*") to match
    /// the existing web clients, so the app's callback URL does not need to be known ahead of time.
    /// If the client already exists its secret is reset to the supplied value so it stays in sync.
    /// </summary>
    public async Task EnsureConfidentialClientAsync(
        string realm, string clientId, string clientSecret, CancellationToken ct)
    {
        var clients = await _http.GetFromJsonAsync<JsonArray>(
            $"/admin/realms/{realm}/clients?clientId={Uri.EscapeDataString(clientId)}", ct) ?? new JsonArray();

        if (clients.Count > 0)
        {
            // Keep the stored secret aligned with the value handed to the container. The client
            // PUT is a full replace, so update a copy of the existing representation (preserving
            // redirect URIs, flags, etc.) rather than posting a partial body.
            var uuid = clients[0]!["id"]!.GetValue<string>();
            var rep = (JsonObject)clients[0]!.DeepClone();
            rep["secret"] = clientSecret;
            using var reset = await _http.PutAsJsonAsync(
                $"/admin/realms/{realm}/clients/{uuid}", rep, ct);
            if (!reset.IsSuccessStatusCode)
            {
                _logger.LogWarning("Could not update secret for client '{ClientId}' (status {Status}).",
                    clientId, reset.StatusCode);
            }
            _logger.LogInformation("Confidential client '{ClientId}' already exists.", clientId);
            return;
        }

        var body = new JsonObject
        {
            ["clientId"] = clientId,
            ["enabled"] = true,
            ["protocol"] = "openid-connect",
            ["publicClient"] = false,
            ["clientAuthenticatorType"] = "client-secret",
            ["secret"] = clientSecret,
            ["standardFlowEnabled"] = true,
            ["directAccessGrantsEnabled"] = false,
            ["redirectUris"] = new JsonArray("*"),
            ["webOrigins"] = new JsonArray("*"),
            ["attributes"] = new JsonObject
            {
                ["post.logout.redirect.uris"] = "*"
            }
        };

        using var response = await _http.PostAsJsonAsync($"/admin/realms/{realm}/clients", body, ct);
        await EnsureCreatedAsync(response, $"confidential client '{clientId}'");
        _logger.LogInformation("Created confidential client '{ClientId}'.", clientId);
    }

    /// <summary>Ensures a realm role exists; returns its representation.</summary>
    public async Task<JsonObject> EnsureRealmRoleAsync(string realm, string roleName, CancellationToken ct)
    {
        using var existing = await _http.GetAsync(
            $"/admin/realms/{realm}/roles/{Uri.EscapeDataString(roleName)}", ct);
        if (existing.IsSuccessStatusCode)
        {
            return (await existing.Content.ReadFromJsonAsync<JsonObject>(cancellationToken: ct))!;
        }

        var body = new JsonObject { ["name"] = roleName };
        using var response = await _http.PostAsJsonAsync($"/admin/realms/{realm}/roles", body, ct);
        await EnsureCreatedAsync(response, $"role '{roleName}'");

        using var created = await _http.GetAsync(
            $"/admin/realms/{realm}/roles/{Uri.EscapeDataString(roleName)}", ct);
        created.EnsureSuccessStatusCode();
        _logger.LogInformation("Created realm role '{Role}'.", roleName);
        return (await created.Content.ReadFromJsonAsync<JsonObject>(cancellationToken: ct))!;
    }

    /// <summary>Ensures the user exists with the given password; returns the user id.</summary>
    public async Task<string> EnsureUserAsync(DefaultUserOptions user, string realm, CancellationToken ct)
    {
        var users = await _http.GetFromJsonAsync<JsonArray>(
            $"/admin/realms/{realm}/users?username={Uri.EscapeDataString(user.Username)}&exact=true", ct)
            ?? new JsonArray();

        if (users.Count > 0)
        {
            _logger.LogInformation("User '{Username}' already exists.", user.Username);
            return users[0]!["id"]!.GetValue<string>();
        }

        var body = new JsonObject
        {
            ["username"] = user.Username,
            ["email"] = user.Email,
            ["firstName"] = user.FirstName,
            ["lastName"] = user.LastName,
            ["enabled"] = true,
            ["emailVerified"] = true,
            ["credentials"] = new JsonArray
            {
                new JsonObject
                {
                    ["type"] = "password",
                    ["value"] = user.Password,
                    ["temporary"] = false
                }
            }
        };

        using var response = await _http.PostAsJsonAsync($"/admin/realms/{realm}/users", body, ct);
        await EnsureCreatedAsync(response, $"user '{user.Username}'");

        users = await _http.GetFromJsonAsync<JsonArray>(
            $"/admin/realms/{realm}/users?username={Uri.EscapeDataString(user.Username)}&exact=true", ct)
            ?? new JsonArray();
        var id = users[0]!["id"]!.GetValue<string>();
        _logger.LogInformation("Created user '{Username}'.", user.Username);
        return id;
    }

    public async Task AssignRealmRoleAsync(string realm, string userId, JsonObject role, CancellationToken ct)
    {
        var body = new JsonArray { role.DeepClone() };
        using var response = await _http.PostAsJsonAsync(
            $"/admin/realms/{realm}/users/{userId}/role-mappings/realm", body, ct);
        if (!response.IsSuccessStatusCode && response.StatusCode != HttpStatusCode.Conflict)
        {
            _logger.LogWarning("Could not assign role to user (status {Status}).", response.StatusCode);
        }
    }

    private static JsonObject? FindByProperty(JsonArray array, string property, string value)
    {
        foreach (var node in array)
        {
            if (node is JsonObject obj &&
                obj.TryGetPropertyValue(property, out var prop) &&
                prop?.GetValue<string>() == value)
            {
                return obj;
            }
        }
        return null;
    }

    private static async Task EnsureCreatedAsync(HttpResponseMessage response, string what)
    {
        if (response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.Conflict)
        {
            return;
        }

        var detail = await response.Content.ReadAsStringAsync();
        throw new InvalidOperationException(
            $"Failed to create {what}: {(int)response.StatusCode} {response.StatusCode}. {detail}");
    }
}
