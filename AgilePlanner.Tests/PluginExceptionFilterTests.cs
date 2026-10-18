using AgilePlanner.ApiService.Resources;
using AgilePlanner.PluginSdk;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging.Abstractions;

namespace AgilePlanner.Tests;

/// <summary>
/// Plugin refusals must reach the client as the answers they are. Left unhandled, a
/// <see cref="PluginAccessDeniedException"/> becomes a 500 - the app telling someone "something went
/// wrong" when nothing did: the system declined, correctly, and an approval fixes it. That shipped
/// once; these keep it from shipping again.
/// </summary>
public class PluginExceptionFilterTests
{
    private static ExceptionContext ContextFor(Exception exception) =>
        new(
            new ActionContext(new DefaultHttpContext(), new RouteData(), new ActionDescriptor()),
            [])
        {
            Exception = exception,
        };

    private static PluginExceptionFilter Filter() => new(NullLogger<PluginExceptionFilter>.Instance);

    [Fact]
    public void A_denial_becomes_a_403_not_a_500()
    {
        var context = ContextFor(new PluginAccessDeniedException(
            "Planning poker", PluginCapabilities.WorkItemsRead, 1, "the capability has not been granted"));

        Filter().OnException(context);

        Assert.True(context.ExceptionHandled);
        var result = Assert.IsType<ObjectResult>(context.Result);
        Assert.Equal(StatusCodes.Status403Forbidden, result.StatusCode);
    }

    [Fact]
    public void The_denial_says_which_plugin_wanted_what_so_an_admin_can_act_on_it()
    {
        var context = ContextFor(new PluginAccessDeniedException(
            "Planning poker", PluginCapabilities.WorkItemsRead, 7, "the capability has not been granted"));

        Filter().OnException(context);

        var problem = Assert.IsType<ProblemDetails>(Assert.IsType<ObjectResult>(context.Result).Value);
        // Flattening this to "Forbidden" would send the reader to the logs to find out what to fix.
        Assert.Contains("Planning poker", problem.Detail);
        Assert.Contains(PluginCapabilities.WorkItemsRead, problem.Detail);
        Assert.Equal("Planning poker", problem.Extensions["plugin"]);
        Assert.Equal(PluginCapabilities.WorkItemsRead, problem.Extensions["capability"]);
        Assert.Equal(7L, problem.Extensions["projectId"]);
        // And coded, so the web client can say it in the reader's language.
        Assert.Equal("plugins.accessDenied", problem.Extensions["code"]);
    }

    [Fact]
    public void A_quota_breach_becomes_a_429_because_it_is_a_different_answer()
    {
        // "Slow down" is not "you may not" - a client that can't tell them apart can't retry sensibly.
        var context = ContextFor(new PluginQuotaExceededException("Auto triage", "writes per request", 200));

        Filter().OnException(context);

        Assert.True(context.ExceptionHandled);
        var result = Assert.IsType<ObjectResult>(context.Result);
        Assert.Equal(StatusCodes.Status429TooManyRequests, result.StatusCode);
        Assert.Equal("plugins.quotaExceeded", Assert.IsType<ProblemDetails>(result.Value).Extensions["code"]);
    }

    [Fact]
    public void Everything_else_is_left_alone()
    {
        // The filter narrows two known refusals. A real fault must stay a real fault.
        var context = ContextFor(new InvalidOperationException("something genuinely broke"));

        Filter().OnException(context);

        Assert.False(context.ExceptionHandled);
        Assert.Null(context.Result);
    }
}
