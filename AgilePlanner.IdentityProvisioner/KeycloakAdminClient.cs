using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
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

    /// <summary>
    /// Ensures a client scope exists; returns its id.
    /// </summary>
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

    /// <summary>
    /// Ensures the public web client exists with PKCE and an audience mapper.
    /// </summary>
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

        await EnsureAudienceMapperAsync(realm, clientUuid, clientId, apiAudience, ct);
    }

    /// <summary>
    /// Ensures the client emits <paramref name="apiAudience"/> in the access token's `aud` claim.
    /// </summary>
    /// <remarks>
    /// Reconciled on EVERY run rather than only at client creation, which is the bug this fixes.
    /// The mapper used to be part of the creation body alone, so a realm provisioned before the
    /// audience changed kept emitting the old value forever and no amount of re-running helped.
    /// Since the API now REQUIRES this audience, a mapper that silently fails to appear is not a
    /// stale config, it is every user getting a 401.
    /// </remarks>
    public async Task EnsureAudienceMapperAsync(
        string realm, string clientUuid, string clientId, string apiAudience, CancellationToken ct)
    {
        const string MapperName = "api-audience";
        var existing = await _http.GetFromJsonAsync<JsonArray>(
            $"/admin/realms/{realm}/clients/{clientUuid}/protocol-mappers/models", ct) ?? new JsonArray();

        var mapper = existing.FirstOrDefault(m =>
            m?["name"]?.GetValue<string>() == MapperName);

        var config = new JsonObject
        {
            ["included.client.audience"] = apiAudience,
            ["access.token.claim"] = "true",
            ["id.token.claim"] = "false",
        };

        if (mapper is not null)
        {
            var id = mapper["id"]!.GetValue<string>();
            if (mapper["config"]?["included.client.audience"]?.GetValue<string>() == apiAudience)
            {
                return;
            }
            var body = mapper.DeepClone()!.AsObject();
            body["config"] = config;
            using var update = await _http.PutAsJsonAsync(
                $"/admin/realms/{realm}/clients/{clientUuid}/protocol-mappers/models/{id}", body, ct);
            if (!update.IsSuccessStatusCode)
            {
                _logger.LogWarning("Could not update the audience mapper on '{ClientId}' (status {Status}).",
                    clientId, update.StatusCode);
                return;
            }
            _logger.LogInformation("Repointed '{ClientId}' audience mapper at '{Audience}'.", clientId, apiAudience);
            return;
        }

        using var create = await _http.PostAsJsonAsync(
            $"/admin/realms/{realm}/clients/{clientUuid}/protocol-mappers/models",
            new JsonObject
            {
                ["name"] = MapperName,
                ["protocol"] = "openid-connect",
                ["protocolMapper"] = "oidc-audience-mapper",
                ["config"] = config,
            }, ct);
        if (!create.IsSuccessStatusCode && create.StatusCode != HttpStatusCode.Conflict)
        {
            _logger.LogWarning("Could not add the audience mapper to '{ClientId}' (status {Status}).",
                clientId, create.StatusCode);
            return;
        }
        _logger.LogInformation("Added the '{Audience}' audience mapper to '{ClientId}'.", apiAudience, clientId);
    }

    /// <summary>
    /// Ensures the client that exists only to BE the API's audience.
    /// </summary>
    /// <remarks>
    /// Keycloak's audience mapper names a client, so the audience the API validates has to
    /// correspond to one. It is disabled for every flow: nothing signs in as it, nothing holds its
    /// secret, and it issues no tokens. It exists so that "this token was meant for the planner's
    /// API" is expressible at all, which "account" cannot say because every realm token has it.
    /// </remarks>
    public async Task EnsureApiClientAsync(string realm, string clientId, CancellationToken ct)
    {
        var clients = await _http.GetFromJsonAsync<JsonArray>(
            $"/admin/realms/{realm}/clients?clientId={Uri.EscapeDataString(clientId)}", ct) ?? new JsonArray();
        if (clients.Count > 0)
        {
            _logger.LogInformation("API audience client '{ClientId}' already exists.", clientId);
            return;
        }

        using var response = await _http.PostAsJsonAsync(
            $"/admin/realms/{realm}/clients",
            new JsonObject
            {
                ["clientId"] = clientId,
                ["enabled"] = true,
                ["protocol"] = "openid-connect",
                ["description"] = "Audience only. The AgilePlanner API validates tokens against this "
                                + "client id; nothing authenticates as it.",
                ["publicClient"] = false,
                ["bearerOnly"] = true,
                ["standardFlowEnabled"] = false,
                ["directAccessGrantsEnabled"] = false,
                ["serviceAccountsEnabled"] = false,
            }, ct);
        await EnsureCreatedAsync(response, $"API audience client '{clientId}'");
        _logger.LogInformation("Created the API audience client '{ClientId}'.", clientId);
    }

    /// <summary>
    /// Ensures a confidential OIDC client (authorization-code flow with a client secret) exists
    /// for a server-side app such as Gitea or Wiki.js. Redirect URIs are left open ("*") to match
    /// the existing web clients, so the app's callback URL does not need to be known ahead of time.
    /// If the client already exists its secret is reset to the supplied value so it stays in sync.
    /// </summary>
    public async Task EnsureConfidentialClientAsync(
        string realm, string clientId, string clientSecret, CancellationToken ct,
        IReadOnlyList<JsonObject>? protocolMappers = null)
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
            if (protocolMappers is { Count: > 0 })
            {
                await ReconcileProtocolMappersAsync(realm, uuid, clientId, rep, protocolMappers, ct);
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
        if (protocolMappers is { Count: > 0 })
        {
            var mappers = new JsonArray();
            foreach (var mapper in protocolMappers)
            {
                mappers.Add(mapper.DeepClone());
            }
            body["protocolMappers"] = mappers;
        }

        using var response = await _http.PostAsJsonAsync($"/admin/realms/{realm}/clients", body, ct);
        await EnsureCreatedAsync(response, $"confidential client '{clientId}'");
        _logger.LogInformation("Created confidential client '{ClientId}'.", clientId);
    }

    /// <summary>
    /// Mappers for the Gitea SSO client. Gitea is configured to take the account name from the
    /// "nickname" claim, which Keycloak does not emit by default - without one it falls back to
    /// the realm username, and for the seeded admin that is "admin", a RESERVED name in Gitea.
    /// <para>
    /// That combination is a 500, not a graceful failure: Gitea only falls back to linking an
    /// existing account by email once creation has failed with "already exists" or "email in
    /// use". "Name is reserved" is neither, so it never reaches the link path and renders its
    /// error with an empty template. Pointing the claim at the "gitea_username" attribute -
    /// which the provisioner sets to the local Gitea admin's name for that one user - makes
    /// creation fail with "already exists" instead, and the account links as intended.
    /// </para>
    /// </summary>
    public static IReadOnlyList<JsonObject> GiteaClientMappers() =>
    [
        UserAttributeMapper("gitea-username", "gitea_username", "nickname", "String"),
    ];

    /// <summary>
    /// Mappers for the Grafana SSO client: the realm's roles, in the ID token and at userinfo.
    /// </summary>
    /// <remarks>
    /// Keycloak DOES emit realm roles by default, and that is not enough here. The built-in "realm
    /// roles" mapper on the `roles` client scope writes `realm_access.roles` into the ACCESS token
    /// only - "Add to ID token" and "Add to userinfo" are both off. Grafana never sees the access
    /// token: it reads the ID token and calls userinfo, so without this mapper `realm_access` is
    /// simply absent from everything it looks at.
    /// <para>
    /// The failure is not an error. Grafana's role_attribute_path evaluates against claims that do
    /// not contain the roles, yields nothing, and with role_attribute_strict on, every sign-in is
    /// refused - including the administrator's. It reads as "Keycloak is rejecting me" when
    /// Keycloak has issued a perfectly good token.
    /// </para>
    /// </remarks>
    public static IReadOnlyList<JsonObject> GrafanaClientMappers() =>
    [
        RealmRoleMapper("realm-roles", "realm_access.roles"),
    ];

    /// <summary>
    /// ArtifactKeeper's mappers: the realm's roles, in a FLAT claim named "groups".
    /// </summary>
    /// <remarks>
    /// Flat, where Grafana's is nested, and that is not an inconsistency to tidy up. Grafana reads
    /// a role path and every published example of one assumes Keycloak's own
    /// <c>realm_access.roles</c> shape. ArtifactKeeper has no Keycloak-specific knowledge at all -
    /// the strings "realm_access" and "resource_access" do not appear in its binary - and reads one
    /// configured claim name, so a dotted name would be looked up literally and match nothing.
    /// <para>
    /// Pair this with the deployment setting OIDC_GROUPS_CLAIM to "groups" and OIDC_ADMIN_GROUP to
    /// the realm role that should confer administration; the chart does both.
    /// </para>
    /// </remarks>
    public static IReadOnlyList<JsonObject> ArtifactKeeperClientMappers() =>
    [
        RealmRoleMapper("realm-roles", "groups"),
    ];

    /// <summary>
    /// A mapper putting the user's realm roles into a claim, everywhere a client might read it.
    /// </summary>
    /// <remarks>
    /// The dot in <paramref name="claim"/> is NOT escaped, deliberately: Keycloak reads an
    /// unescaped dot as nesting, so "realm_access.roles" produces
    /// <c>{"realm_access": {"roles": [...]}}</c> - the same shape the built-in mapper produces in
    /// the access token, and the shape every published example of a Grafana or Gitea role path
    /// assumes. Escaping it would produce a flat claim literally named "realm_access.roles", and
    /// every such example would then silently match nothing.
    /// </remarks>
    private static JsonObject RealmRoleMapper(string name, string claim) => new()
    {
        ["name"] = name,
        ["protocol"] = "openid-connect",
        ["protocolMapper"] = "oidc-usermodel-realm-role-mapper",
        ["config"] = new JsonObject
        {
            ["claim.name"] = claim,
            ["jsonType.label"] = "String",
            ["multivalued"] = "true",
            ["id.token.claim"] = "true",
            ["access.token.claim"] = "true",
            ["userinfo.token.claim"] = "true",
        },
    };

    /// <summary>
    /// Allows custom (unmanaged) user attributes on the realm. Keycloak 24+ enables the
    /// declarative user profile by default, and attributes not declared in it (like our
    /// "gitea_username") are silently dropped when set via the admin API unless the realm's
    /// unmanaged-attribute policy permits them. Idempotent.
    /// </summary>
    public async Task EnsureUnmanagedUserAttributesAsync(string realm, CancellationToken ct)
    {
        using var get = await _http.GetAsync($"/admin/realms/{realm}/users/profile", ct);
        if (!get.IsSuccessStatusCode)
        {
            _logger.LogWarning("Could not read user profile for realm '{Realm}' (status {Status}).", realm, get.StatusCode);
            return;
        }
        var profile = await get.Content.ReadFromJsonAsync<JsonObject>(cancellationToken: ct) ?? new JsonObject();
        if (profile["unmanagedAttributePolicy"]?.GetValue<string>() == "ENABLED")
        {
            return;
        }
        profile["unmanagedAttributePolicy"] = "ENABLED";

        using var put = await _http.PutAsJsonAsync($"/admin/realms/{realm}/users/profile", profile, ct);
        if (!put.IsSuccessStatusCode)
        {
            _logger.LogWarning("Could not enable unmanaged user attributes on realm '{Realm}' (status {Status}).",
                realm, put.StatusCode);
        }
        else
        {
            _logger.LogInformation("Enabled unmanaged user attributes on realm '{Realm}'.", realm);
        }
    }

    /// <summary>
    /// Sets a single-valued user attribute if it is not already present (kept stable
    /// once assigned). Used to give each user the "gitea_username" the Gitea SSO
    /// needs.
    /// </summary>
    /// <summary>
    /// Assigns a per-user attribute if it has none. Returns true when it wrote one.
    /// </summary>
    public async Task<bool> EnsureUserAttributeAsync(string realm, string userId, string key, string value, CancellationToken ct)
    {
        using var get = await _http.GetAsync($"/admin/realms/{realm}/users/{userId}", ct);
        if (!get.IsSuccessStatusCode)
        {
            return false;
        }
        var rep = await get.Content.ReadFromJsonAsync<JsonObject>(cancellationToken: ct);
        if (rep is null)
        {
            return false;
        }
        var attributes = rep["attributes"] as JsonObject ?? new JsonObject();
        if (attributes[key] is JsonArray existing && existing.Count > 0)
        {
            return false; // already assigned - leave it stable
        }
        attributes[key] = new JsonArray(value);
        rep["attributes"] = attributes;

        using var put = await _http.PutAsJsonAsync($"/admin/realms/{realm}/users/{userId}", rep, ct);
        if (!put.IsSuccessStatusCode)
        {
            _logger.LogWarning("Could not set attribute '{Key}' on user (status {Status}).", key, put.StatusCode);
            return false;
        }
        return true;
    }

    /// <summary>
    /// Ensures a realm role exists; returns its representation.
    /// </summary>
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

    /// <summary>
    /// Ensures the user exists with the given password; returns the user id.
    /// </summary>
    /// <summary>
    /// Every user in the realm, as (id, username) pairs. Paged, because the admin API caps a
    /// single response and silently returns only the first page.
    /// </summary>
    public async Task<List<(string Id, string Username)>> ListUsersAsync(string realm, CancellationToken ct)
    {
        const int pageSize = 100;
        var all = new List<(string, string)>();
        for (var first = 0; ; first += pageSize)
        {
            var page = await _http.GetFromJsonAsync<JsonArray>(
                $"/admin/realms/{realm}/users?first={first}&max={pageSize}", ct) ?? new JsonArray();
            foreach (var user in page)
            {
                var id = user?["id"]?.GetValue<string>();
                var username = user?["username"]?.GetValue<string>();
                if (!string.IsNullOrEmpty(id) && !string.IsNullOrEmpty(username))
                {
                    all.Add((id, username));
                }
            }
            if (page.Count < pageSize)
            {
                return all;
            }
        }
    }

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

    /// <summary>
    /// A protocol mapper that copies a per-user attribute into a token claim. Used where a
    /// companion service needs a claim the realm does not already emit, or needs a DIFFERENT
    /// value than the realm's own - see the Gitea client, which reserves
    /// the name "admin" for their own routes.
    /// </summary>
    private static JsonObject UserAttributeMapper(
        string name, string userAttribute, string claim, string jsonType) => new()
        {
            ["name"] = name,
            ["protocol"] = "openid-connect",
            ["protocolMapper"] = "oidc-usermodel-attribute-mapper",
            ["config"] = new JsonObject
            {
                ["user.attribute"] = userAttribute,
                ["claim.name"] = claim,
                ["jsonType.label"] = jsonType,
                ["id.token.claim"] = "true",
                ["access.token.claim"] = "true",
                ["userinfo.token.claim"] = "true",
            },
        };

    /// <summary>
    /// Brings an existing client's protocol mappers in line with what this provisioner wants,
    /// adding the missing ones and updating the rest. Needed because a client is only CREATED
    /// once: without this, a mapper introduced by a later release would never reach a realm that
    /// already exists, and the change would only be visible on a fresh install.
    /// </summary>
    private async Task ReconcileProtocolMappersAsync(
        string realm, string clientUuid, string clientId, JsonObject clientRep,
        IReadOnlyList<JsonObject> desiredMappers, CancellationToken ct)
    {
        var existingMappers = clientRep["protocolMappers"] as JsonArray ?? new JsonArray();
        foreach (var desired in desiredMappers)
        {
            var name = desired["name"]!.GetValue<string>();
            var current = FindByProperty(existingMappers, "name", name);
            if (current is null)
            {
                using var create = await _http.PostAsJsonAsync(
                    $"/admin/realms/{realm}/clients/{clientUuid}/protocol-mappers/models", desired, ct);
                if (!create.IsSuccessStatusCode)
                {
                    _logger.LogWarning("Could not add mapper '{Mapper}' to client '{ClientId}' (status {Status}).",
                        name, clientId, create.StatusCode);
                }
            }
            else
            {
                var mapperId = current["id"]!.GetValue<string>();
                var update = (JsonObject)desired.DeepClone();
                update["id"] = mapperId;
                using var put = await _http.PutAsJsonAsync(
                    $"/admin/realms/{realm}/clients/{clientUuid}/protocol-mappers/models/{mapperId}", update, ct);
                if (!put.IsSuccessStatusCode)
                {
                    _logger.LogWarning("Could not update mapper '{Mapper}' on client '{ClientId}' (status {Status}).",
                        name, clientId, put.StatusCode);
                }
            }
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
