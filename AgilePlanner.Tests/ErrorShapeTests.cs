using AgilePlanner.ApiService.Controllers;
using AgilePlanner.ApiService.Errors;
using AgilePlanner.PluginSdk;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace AgilePlanner.Tests;

/// <summary>
/// Every deliberate rejection from this API has the same shape.
/// </summary>
/// <remarks>
/// It did not. The controllers answered a bad request three ways - a bare string, an exception's
/// message, and an anonymous object - across 41 call sites, with no ProblemDetails anywhere, even
/// though `AddProblemDetails()` was registered and unhandled exceptions already produced it
/// (Specs/CodeQualityReview.md D2). A client integrating against this could not write one error
/// handler, and the SPA's own `apiErrorMessage` had to guess.
///
/// Three things are pinned here. The first is that the helpers produce RFC 7807 with a code. The
/// other two are structural, and they are the ones that decay. `BadRequest("...")` is shorter to
/// type than `Invalid(...)` and looks perfectly reasonable in review, so the next rejection added to
/// a controller will be the old shape unless something objects. And one layer down, a rule written
/// the way services wrote them before codes, as an InvalidOperationException with a message, now
/// reaches the client as a 500, since no controller catches it any more (Specs/Internationalization.md
/// 8.3, step 7).
/// </remarks>
public class ErrorShapeTests
{
    private const BindingFlags Declared =
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    /// <summary>A minimal concrete controller, since the base class is abstract.</summary>
    private sealed class TestController : PlannerControllerBase
    {
        public ObjectResult CallInvalid(ApiError error) => Invalid(error);

        public ObjectResult CallProblem(ApiError error, int statusCode) => Problem(error, statusCode);
    }

    /// <summary>A plugin's controller, which derives from the SDK's base rather than the host's.</summary>
    private sealed class TestPluginController : PluginControllerBase
    {
        public ObjectResult CallInvalid(ApiError error) => Invalid(error);

        public ObjectResult CallProblem(ApiError error, int statusCode) => Problem(error, statusCode);
    }

    private static TestController NewController() => new()
    {
        ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
    };

    [Fact]
    public void A_rejection_is_problem_details_with_the_message_in_detail()
    {
        var result = NewController().CallInvalid(BoardErrors.ProjectIdRequired());

        var problem = Assert.IsAssignableFrom<ProblemDetails>(result.Value);
        Assert.Equal("A projectId is required.", problem.Detail);
        Assert.Equal(StatusCodes.Status400BadRequest, problem.Status);
        Assert.Equal(StatusCodes.Status400BadRequest, result.StatusCode);
    }

    /// <summary>
    /// Structured data rides among the arguments rather than replacing the body, so a client that
    /// only understands the base shape still gets the message.
    /// </summary>
    [Fact]
    public void Structured_data_rides_as_an_extension_without_hiding_the_message()
    {
        var result = NewController().CallInvalid(PluginErrors.UndeclaredSettings(["token", "orgName"]));

        var problem = Assert.IsAssignableFrom<ProblemDetails>(result.Value);
        Assert.Equal("These keys are not declared by the plugin at this scope.", problem.Detail);
        var args = Assert.IsAssignableFrom<IReadOnlyDictionary<string, object?>>(problem.Extensions["args"]);
        Assert.Equal(["token", "orgName"], Assert.IsAssignableFrom<IReadOnlyList<string>>(args["keys"]));
    }

    /// <summary>
    /// A coded refusal is the same 400 with two more fields. The detail is still the English it
    /// always was, so a client that does not know the code has something to show.
    /// </summary>
    [Fact]
    public void A_coded_rejection_carries_its_code_and_args_beside_the_detail()
    {
        var result = NewController().CallInvalid(BannerErrors.TooManySegments(50));

        var problem = Assert.IsAssignableFrom<ProblemDetails>(result.Value);
        Assert.Equal(StatusCodes.Status400BadRequest, result.StatusCode);
        Assert.Equal("A banner may have at most 50 segments.", problem.Detail);
        Assert.Equal("banners.tooManySegments", problem.Extensions["code"]);
        var args = Assert.IsAssignableFrom<IReadOnlyDictionary<string, object?>>(problem.Extensions["args"]);
        Assert.Equal(50, args["count"]);
    }

    /// <summary>
    /// A plugin refuses in the shape the host does, so the web client reads both the same way. A
    /// client without the plugin's catalog shows the detail, which is why it is the whole sentence.
    /// </summary>
    [Fact]
    public void A_plugin_controller_refuses_in_the_same_shape()
    {
        var controller = new TestPluginController
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };

        var result = controller.CallInvalid(
            new ApiError("AgilePlanner.Plugins.Triage:queueFull", "The triage queue is full."));

        var problem = Assert.IsAssignableFrom<ProblemDetails>(result.Value);
        Assert.Equal(StatusCodes.Status400BadRequest, result.StatusCode);
        Assert.Equal("The triage queue is full.", problem.Detail);
        Assert.Equal("AgilePlanner.Plugins.Triage:queueFull", problem.Extensions["code"]);
    }

    /// <summary>
    /// A plugin's 404s, and its 503 while its database is getting ready, carry their codes like
    /// its 400s do.
    /// </summary>
    [Fact]
    public void A_plugins_coded_refusal_keeps_its_code_whatever_its_status()
    {
        var controller = new TestPluginController
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };

        var result = controller.CallProblem(
            new ApiError("AgilePlanner.Plugins.PlanningPoker:storagePreparing", "Not ready yet."),
            StatusCodes.Status503ServiceUnavailable);

        var problem = Assert.IsAssignableFrom<ProblemDetails>(result.Value);
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, result.StatusCode);
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, problem.Status);
        Assert.Equal("Not ready yet.", problem.Detail);
        Assert.Equal("AgilePlanner.Plugins.PlanningPoker:storagePreparing", problem.Extensions["code"]);
    }

    /// <summary>
    /// The 404s and the 409 that answered with a bare string carry their code like any 400.
    /// </summary>
    [Fact]
    public void A_coded_refusal_keeps_its_code_whatever_its_status()
    {
        var result = NewController().CallProblem(TestRunErrors.Complete(), StatusCodes.Status409Conflict);

        var problem = Assert.IsAssignableFrom<ProblemDetails>(result.Value);
        Assert.Equal(StatusCodes.Status409Conflict, result.StatusCode);
        Assert.Equal(StatusCodes.Status409Conflict, problem.Status);
        Assert.Equal("testRuns.complete", problem.Extensions["code"]);
    }

    /// <summary>
    /// The structural half. Nothing stops somebody typing `BadRequest("...")` in a new action, and
    /// nothing else in the suite would notice: the response would still be a 400 with the right
    /// words in it, just in a shape no client can parse alongside the others.
    /// </summary>
    [Fact]
    public void No_controller_answers_with_a_bare_BadRequest()
    {
        var offenders = typeof(PlannerControllerBase).Assembly.GetTypes()
            .Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract)
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .Where(UsesBadRequest)
            .Select(m => $"{m.DeclaringType!.Name}.{m.Name}")
            .Distinct()
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "These actions answer with BadRequest instead of Invalid(), so their error body is not "
                + "ProblemDetails: " + string.Join(", ", offenders));
    }

    /// <summary>
    /// The same decay in the services. The compiler cannot see it: an InvalidOperationException with
    /// a message is a perfectly good exception, and the English in it reads like a rule.
    /// </summary>
    /// <remarks>
    /// Every type in the services' namespace is read, the compiler's nested ones included, because
    /// that is where an async method's body and a lambda's live.
    /// </remarks>
    [Fact]
    public void No_service_refuses_with_an_InvalidOperationException_message()
    {
        var services = typeof(PlannerControllerBase).Assembly.GetTypes()
            .Where(t => t.Namespace?.StartsWith("AgilePlanner.ApiService.Services", StringComparison.Ordinal) == true)
            .ToList();
        // A scan that finds no services passes, whatever they throw.
        Assert.Contains(services, t => t.Name == "CardService");

        var offenders = services
            .SelectMany(t => t.GetMethods(Declared).Cast<MethodBase>().Concat(t.GetConstructors(Declared)))
            .Where(m => Invokes(m.GetMethodBody()?.GetILAsByteArray(), m, called =>
                called is ConstructorInfo { DeclaringType: var type } ctor
                && type == typeof(InvalidOperationException)
                && ctor.GetParameters().Any(p => p.ParameterType == typeof(string))))
            .Select(m => $"{m.DeclaringType!.Name}.{m.Name}")
            .Distinct()
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "These throw an InvalidOperationException with a message, which no controller turns into "
                + "a 400 any more. A rule a user reads is an ApiErrorException, with a factory in "
                + "AgilePlanner.ApiService/Errors: " + string.Join(", ", offenders));
    }

    /// <summary>
    /// Reads the method body's IL for a call to any <c>BadRequest</c> overload.
    /// </summary>
    /// <remarks>
    /// Scanning IL rather than source because source scanning is the kind of guard that passes by
    /// finding nothing: a moved file or a renamed directory and it silently checks zero methods.
    ///
    /// Nearly every action here is <c>async</c>, and that nearly made this guard useless. An async
    /// method's own IL only builds and starts a state machine; the code you wrote lives in the
    /// <c>MoveNext</c> of a compiler-generated nested type. Scanning the method alone found nothing
    /// and passed - which is exactly the failure section 1.4 of CodeStandards describes, and it was
    /// caught by reintroducing a <c>BadRequest</c> on purpose and watching this stay green.
    /// </remarks>
    private static bool UsesBadRequest(MethodInfo method)
    {
        static bool IsBadRequest(MethodBase called) => called.Name == "BadRequest";

        if (Invokes(method.GetMethodBody()?.GetILAsByteArray(), method, IsBadRequest))
        {
            return true;
        }

        // Follow an async method into its state machine, where the real body is.
        var asyncMachine = method.GetCustomAttribute<AsyncStateMachineAttribute>()?.StateMachineType;
        var moveNext = asyncMachine?.GetMethod(
            "MoveNext", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        return moveNext is not null
            && Invokes(moveNext.GetMethodBody()?.GetILAsByteArray(), moveNext, IsBadRequest);
    }

    /// <summary>
    /// Whether a method body calls, or constructs with, anything <paramref name="match"/> accepts.
    /// </summary>
    private static bool Invokes(byte[]? il, MethodBase method, Func<MethodBase, bool> match)
    {
        if (il is null)
        {
            return false;
        }

        var module = method.Module;
        for (var i = 0; i < il.Length - 4; i++)
        {
            // call (0x28), callvirt (0x6F) and newobj (0x73) are each followed by a 4-byte
            // metadata token.
            if (il[i] != 0x28 && il[i] != 0x6F && il[i] != 0x73)
            {
                continue;
            }
            var token = BitConverter.ToInt32(il, i + 1);
            try
            {
                var called = module.ResolveMethod(
                    token,
                    method.DeclaringType?.GetGenericArguments(),
                    method.IsGenericMethod ? method.GetGenericArguments() : null);
                if (called is not null && match(called))
                {
                    return true;
                }
            }
            catch
            {
                // Not every token at that offset is a method: the byte may be operand data rather
                // than an opcode, because this walks bytes instead of decoding instruction lengths.
                // A false token resolves to nothing and is skipped, which is why a hit is
                // meaningful and a miss here is not an error.
            }
        }
        return false;
    }
}
