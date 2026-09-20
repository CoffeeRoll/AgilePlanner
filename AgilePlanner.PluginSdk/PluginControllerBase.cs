using Microsoft.AspNetCore.Mvc;

namespace AgilePlanner.PluginSdk;

/// <summary>
/// Shared plumbing for controllers that live in plugin assemblies (discovered via MVC
/// application parts). Mirrors the host's controller base without a core dependency.
/// </summary>
public abstract class PluginControllerBase : ControllerBase
{
    /// <summary>
    /// The caller's display name for audit fields (CreatedByName etc.).
    /// </summary>
    protected string CurrentUser =>
        User?.Identity?.Name
        ?? User?.FindFirst("preferred_username")?.Value
        ?? "system";
}
