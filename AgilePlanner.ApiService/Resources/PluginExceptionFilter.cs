using AgilePlanner.ApiService.Errors;
using AgilePlanner.PluginSdk;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Logging;

namespace AgilePlanner.ApiService.Resources;

/// <summary>
/// Turns plugin permission and quota refusals into the HTTP answers they actually are.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="PluginAccessDeniedException"/> is thrown rather than returned so a refusal can't be
/// ignored (Specs/PluginDataAccess.md section D). Left unhandled it reaches the exception handler and
/// becomes a <b>500</b> - telling the user "something went wrong" when nothing went wrong: the
/// system declined, correctly, and the fix is an approval away.
/// </para>
/// <para>
/// Registered globally, so every plugin controller gets it without remembering to. Plugin
/// controllers live in their own assemblies and are discovered through application parts; anything
/// each one has to opt into is something one of them will miss.
/// </para>
/// </remarks>
public sealed class PluginExceptionFilter(ILogger<PluginExceptionFilter> _logger) : IExceptionFilter
{
    public void OnException(ExceptionContext context)
    {
        switch (context.Exception)
        {
            case PluginAccessDeniedException denied:
                // The message names the plugin, the capability and the reason. Passed through rather
                // than flattened to "Forbidden": an admin reading it should be able to act on it
                // without going to the logs.
                context.Result = new ObjectResult(Coded(new ProblemDetails
                {
                    Status = StatusCodes.Status403Forbidden,
                    Title = "The plugin is not permitted to do that",
                    Extensions =
                    {
                        ["plugin"] = denied.Plugin,
                        ["capability"] = denied.Capability,
                        ["projectId"] = denied.ProjectId,
                    },
                }, PluginErrors.AccessDenied(denied.Plugin, denied.Capability, denied.ProjectId, denied.Reason)))
                {
                    StatusCode = StatusCodes.Status403Forbidden,
                };
                context.ExceptionHandled = true;
                break;

            case PluginQuotaExceededException quota:
                // "Slow down", not "you may not" - a different answer, and 429 is the one that says so.
                _logger.LogWarning("Plugin '{Plugin}' hit the {Limit} limit of {Value}",
                    quota.Plugin, quota.Limit, quota.Value);
                context.Result = new ObjectResult(Coded(new ProblemDetails
                {
                    Status = StatusCodes.Status429TooManyRequests,
                    Title = "The plugin did too much in one request",
                    Extensions =
                    {
                        ["plugin"] = quota.Plugin,
                        ["limit"] = quota.Limit,
                    },
                }, PluginErrors.QuotaExceeded(quota.Plugin, quota.Limit, quota.Value)))
                {
                    StatusCode = StatusCodes.Status429TooManyRequests,
                };
                context.ExceptionHandled = true;
                break;
        }
    }

    /// <summary>
    /// The refusal's English as the detail, and its code and arguments beside it, so the web
    /// client can write it in the reader's language. The fields above stay for the clients that
    /// already read them.
    /// </summary>
    private static ProblemDetails Coded(ProblemDetails problem, ApiError error)
    {
        problem.Detail = error.Detail;
        foreach (var (key, value) in error.Extensions)
        {
            problem.Extensions[key] = value;
        }
        return problem;
    }
}
