using System;
using System.Security.Claims;
using System.Threading.Tasks;

namespace AgilePlanner.PluginSdk;

/// <summary>
/// Host-implemented membership gates for plugin controllers, so a feature plugin can enforce the
/// same project authorization as core endpoints without referencing core. Read checks gate GETs;
/// edit checks gate mutations.
/// </summary>
public interface IProjectAccess
{
    Task<bool> CanAccessAsync(long projectId, ClaimsPrincipal? principal);
    Task<bool> CanEditAsync(long projectId, ClaimsPrincipal? principal);

    /// <summary>
    /// Project-admin check, for actions only owners should take (e.g. cleaning up
    /// another member's leftover state).
    /// </summary>
    Task<bool> IsAdminAsync(long projectId, ClaimsPrincipal? principal);

    /// <summary>
    /// The caller's stable user id - needed by plugins whose own rows are keyed per
    /// user (ownership, per-user state). Null when the principal can't be resolved.
    /// </summary>
    Task<Guid?> ResolveUserIdAsync(ClaimsPrincipal? principal);
}
