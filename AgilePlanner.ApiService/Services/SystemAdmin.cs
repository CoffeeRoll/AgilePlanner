using System;
using System.Linq;
using System.Security.Claims;
using System.Text.Json.Nodes;

namespace AgilePlanner.ApiService.Services;

/// <summary>
/// System administrators are Keycloak users holding the realm role "admin" (the seeded
/// default admin has it). Realm roles arrive in the JWT's "realm_access" claim as JSON.
/// </summary>
public static class SystemAdmin
{
    public static bool IsSystemAdmin(ClaimsPrincipal? user)
    {
        var raw = user?.FindFirst("realm_access")?.Value;
        if (string.IsNullOrEmpty(raw))
        {
            return false;
        }
        try
        {
            var roles = JsonNode.Parse(raw)?["roles"] as JsonArray;
            return roles?.Any(r =>
                string.Equals(r?.GetValue<string>(), "admin", StringComparison.OrdinalIgnoreCase)) == true;
        }
        catch
        {
            return false;
        }
    }
}
