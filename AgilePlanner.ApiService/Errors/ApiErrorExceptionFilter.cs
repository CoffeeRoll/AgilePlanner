using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;

namespace AgilePlanner.ApiService.Errors;

/// <summary>
/// Answers an <see cref="ApiErrorException"/> with the 400 that <c>Invalid(ApiError)</c> gives.
/// </summary>
/// <remarks>
/// Registered globally, like the plugin exception filter, so no controller has to catch anything: a
/// rule a service throws on reaches the client with its code whichever action the call came
/// through. Built by the ProblemDetailsFactory that <c>Problem()</c> uses, so a thrown refusal and a
/// returned one arrive in the same shape, trace id included.
/// </remarks>
public sealed class ApiErrorExceptionFilter(ProblemDetailsFactory _problems) : IExceptionFilter
{
    public void OnException(ExceptionContext context)
    {
        if (context.Exception is not ApiErrorException { Error: var error })
        {
            return;
        }

        var problem = _problems.CreateProblemDetails(
            context.HttpContext, StatusCodes.Status400BadRequest, detail: error.Detail);
        foreach (var (key, value) in error.Extensions)
        {
            problem.Extensions[key] = value;
        }
        context.Result = new ObjectResult(problem) { StatusCode = StatusCodes.Status400BadRequest };
        context.ExceptionHandled = true;
    }
}
