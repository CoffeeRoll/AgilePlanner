using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.PluginSdk;
using Microsoft.Extensions.Logging;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Resources;

/// <summary>
/// Who a plugin call is acting as. Constructed by the data accessor, never by plugins.
/// </summary>
public sealed record PluginCaller(PluginActorKind Kind, ClaimsPrincipal? Principal)
{
    public static PluginCaller User(ClaimsPrincipal principal) => new(PluginActorKind.User, principal);
    public static PluginCaller Plugin() => new(PluginActorKind.Plugin, null);

    /// <summary>
    /// The acting person's name, however the token spells it - null when no user is acting.
    /// </summary>
    /// <remarks>
    /// Defined once because the audit trail and the denial log disagreeing about who
    /// someone is helps nobody: bearer tokens often carry no <c>Identity.Name</c>, and reading only
    /// that made denials report an authenticated user as unidentified.
    /// </remarks>
    public string? UserName =>
        Principal?.Identity?.Name ?? Principal?.FindFirst("preferred_username")?.Value;
}
