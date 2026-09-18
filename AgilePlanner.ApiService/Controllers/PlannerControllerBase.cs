using Microsoft.AspNetCore.Mvc;

namespace AgilePlanner.ApiService.Controllers;

/// <summary>
/// Shared plumbing for the API controllers.
/// </summary>
public abstract class PlannerControllerBase : ControllerBase
{
    /// <summary>
    /// The caller's display name for audit fields (CreatedByName etc.).
    /// </summary>
    protected string CurrentUser =>
        User?.Identity?.Name
        ?? User?.FindFirst("preferred_username")?.Value
        ?? "system";
}
