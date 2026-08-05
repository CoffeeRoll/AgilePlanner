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
}
