using Microsoft.AspNetCore.Http;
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

    /// <summary>
    /// A 400 in the shape every AgilePlanner refusal takes: ProblemDetails, with the error's code
    /// and arguments beside its English detail (<see cref="ApiError"/>).
    /// </summary>
    protected ObjectResult Invalid(ApiError error) => Problem(error, StatusCodes.Status400BadRequest);

    /// <summary>
    /// The same for a refusal that is not a 400: a 404 for something that is not there, or a 503
    /// while the plugin's database is not ready, still carries its code.
    /// </summary>
    protected ObjectResult Problem(ApiError error, int statusCode)
    {
        var result = Problem(detail: error.Detail, statusCode: statusCode);
        if (result.Value is ProblemDetails problem)
        {
            foreach (var (key, value) in error.Extensions)
            {
                problem.Extensions[key] = value;
            }
        }
        return result;
    }
}
