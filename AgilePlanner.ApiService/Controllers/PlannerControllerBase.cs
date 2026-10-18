using AgilePlanner.ApiService.Errors;
using AgilePlanner.PluginSdk;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System.Collections.Generic;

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

    /// <summary>
    /// A 400 in the one shape every error from this API uses: RFC 7807 ProblemDetails.
    /// </summary>
    /// <remarks>
    /// It exists because the API used to answer a rejected request three different ways:
    /// <c>BadRequest("a string")</c>, <c>BadRequest(ex.Message)</c>, and
    /// <c>BadRequest(new { message, keys })</c>. Forty-one call sites, three shapes, and no
    /// ProblemDetails anywhere, even though <c>AddProblemDetails()</c> was registered and
    /// unhandled exceptions already produced it. A client could not write one error handler
    /// (Specs/CodeQualityReview.md D2).
    /// <para>
    /// The message goes in <c>detail</c>, which is where a human-readable explanation belongs and
    /// where the SPA's <c>apiErrorMessage</c> already looks first.
    /// </para>
    /// </remarks>
    protected ObjectResult Invalid(string detail) =>
        Problem(detail: detail, statusCode: StatusCodes.Status400BadRequest);

    /// <summary>
    /// The same, carrying structured data a client can act on.
    /// </summary>
    /// <remarks>
    /// Extensions rather than a bespoke body: ProblemDetails is designed to be extended, so a
    /// caller that only understands the base shape still reads the message, and one that knows
    /// about the extra field can use it. That is what the anonymous-object responses were reaching
    /// for without the interoperability.
    /// </remarks>
    protected ObjectResult Invalid(string detail, IReadOnlyDictionary<string, object?> extensions)
    {
        var result = Invalid(detail);
        if (result.Value is ProblemDetails problem)
        {
            foreach (var (key, value) in extensions)
            {
                problem.Extensions[key] = value;
            }
        }
        return result;
    }

    /// <summary>
    /// A 400 the web client can put in the reader's language: the error's code and arguments ride
    /// as extensions beside its English detail (<see cref="ApiError"/>).
    /// </summary>
    protected ObjectResult Invalid(ApiError error) => Problem(error, StatusCodes.Status400BadRequest);

    /// <summary>
    /// The same for a refusal that is not a 400: a 404 or a 409 still carries its code.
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
