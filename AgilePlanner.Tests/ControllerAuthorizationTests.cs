using AgilePlanner.ApiService.Controllers;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using AutoMapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System.Collections;
using System.Reflection;
using System.Security.Claims;

namespace AgilePlanner.Tests;

/// <summary>
/// Every HTTP endpoint the API exposes, run as somebody entitled to nothing, asserting that none
/// of them answers.
/// </summary>
/// <remarks>
/// The gates themselves are one <c>if</c> at the top of an action, repeated across 145 endpoints.
/// Individually they are too simple to be worth a test each; collectively they are the entire
/// authorization surface, and the failure mode is not a wrong gate but an ABSENT one. Nothing about
/// adding an endpoint makes you write its gate, and nothing about forgetting one makes any existing
/// test fail. A per-endpoint test would not have helped, because the endpoint that needs it is the
/// one nobody thought about.
///
/// So this sweeps rather than samples. It discovers the controllers by reflection, builds each with
/// stubs, and calls every action with a principal holding no realm role and no membership anywhere.
/// Anything that comes back 2xx is either a leak or an intentional exception, and the intentional
/// ones are named in <see cref="OpenByDesign"/> with the reason. Adding an endpoint therefore adds
/// a case here on its own.
///
/// The sweep can only see what a caller sees, so it proves an endpoint REFUSES rather than that it
/// refuses for the right reason. That is the half a missing gate breaks; which grant should have
/// applied is <see cref="ProjectAccessTests"/>.
/// </remarks>
public class ControllerAuthorizationTests : IDisposable
{
    private readonly ApplicationDbContext _db = InMemoryDb.NewContext(Guid.NewGuid().ToString());

    public void Dispose() => _db.Dispose();

    /// <summary>
    /// The only controller that may be reached without signing in, and why.
    /// </summary>
    /// <remarks>
    /// A dictionary rather than a set so the reason travels with the entry. Anything added here is
    /// a decision to publish something to the unauthenticated internet, which should be hard to do
    /// by accident and impossible to do silently.
    /// </remarks>
    private static readonly Dictionary<string, string> AnonymousByDesign = new()
    {
        [nameof(PluginAssetsController)] =
            "Serves plugin frontend bundles, which the app fetches while booting, before anyone " +
            "has signed in. Static assets of the same kind as the SPA's own JavaScript. Plugin " +
            "DATA stays behind the plugin's own authorized endpoints.",
    };

    /// <summary>
    /// Endpoints that answer a caller with no role and no membership, and why that is correct.
    /// </summary>
    /// <remarks>
    /// Keyed "Controller.Action". Every one of these is a deliberate decision that the endpoint
    /// discloses nothing worth gating, so each carries the argument for itself. An entry added to
    /// silence a failure rather than to record a decision is the way this test stops working.
    /// </remarks>
    private static readonly Dictionary<string, string> OpenByDesign = new()
    {
        ["BannersController.GetVisible"] =
            "System banners are addressed to everyone, so a gate here would hide exactly " +
            "the notices the whole point is to show. It returns only ACTIVE banners; the full " +
            "list, including inactive drafts, is behind GetAll, which is system-admin only. " +
            "Which of them a given reader has hidden is per-browser state and never reaches " +
            "the server at all.",

        ["PartnerAppsController.Get"] =
            "The waffle menu, which every signed-in user needs in order to navigate. It discloses " +
            "the addresses of the apps this deployment is wired to, which anybody who uses them " +
            "already knows - and the menu exists so that people can find them. It returns only " +
            "entries that are switched ON and currently resolve; the full list, the disabled ones " +
            "and the reasons are behind GetForAdmin, which is system-admin only.",

        ["CardsController.Search"] =
            "Search with no project named covers every project the caller can read, and nothing " +
            "else: the scope is settled before the search is read, and every lookup and result stays " +
            "inside it. A caller who reads no project gets an empty page, which discloses nothing. " +
            "Naming a project the caller cannot read is refused with 403.",

        ["SearchController.Values"] =
            "Suggests values from the projects the caller can read, and nothing else, so a caller who " +
            "reads no project is offered nothing from one. People come from the same directory " +
            "UsersController.GetAll already serves to every signed-in user.",
        ["BuiltInCardTypesController.Get"] =
            "The built-in types are a global vocabulary every project already lists through its own " +
            "card-types endpoint. Changing them is system-admin only.",
        ["HierarchyLevelsController.Get"] =
            "The hierarchy's levels are a global vocabulary like link types, not project data: a " +
            "page needs their names and ranks to lay containers out by level. Changing them is " +
            "system-admin only.",
        ["LinkTypesController.GetAll"] =
            "Link types are a global vocabulary, not project data: the card editor needs the list " +
            "to render at all. Writing them is system-admin only.",

        ["UsersController.GetAll"] =
            "The assignee and mention pickers need the directory. It discloses no more than the " +
            "member list of any project the caller can already see.",
        ["UsersController.Get"] =
            "One directory entry, same disclosure as the listing above.",
        ["UsersController.Me"] =
            "Describes the caller to themselves.",
        ["UsersController.UpdateMe"] =
            "Edits the caller's own profile, which needs no role.",
        ["UsersController.GetMyPreferences"] =
            "The caller's own preferences, resolved from their token - there is no route taking " +
            "another user's id, so nothing here reaches anybody else's settings. The supported " +
            "locales it also returns describe the deployment, not any person.",
        ["UsersController.UpdateMyPreferences"] =
            "Changes only the caller's own preferences, and each value is checked against what the " +
            "deployment supports before it is stored, so the endpoint cannot be used to write " +
            "arbitrary data into the shared table.",

        ["ProjectController.GetAll"] =
            "A listing filtered to AccessibleProjectIdsAsync plus public projects, so the gate is " +
            "the filter rather than a refusal. What the filter admits is pinned by " +
            "ProjectAccessTests.",
        ["ProjectController.Unfavorite"] =
            "Clearing your own star. Deliberately open regardless of access, so a star stranded " +
            "by a project turning private can always be removed by the person who owns it.",
    };

    // ---- discovery -------------------------------------------------------------------------

    private static IReadOnlyList<Type> Controllers() =>
        [.. typeof(ProjectController).Assembly.GetTypes()
            .Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract)
            .OrderBy(t => t.Name)];

    private static IReadOnlyList<MethodInfo> Actions(Type controller) =>
        [.. controller.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => m.GetCustomAttributes().OfType<IActionHttpMethodProvider>().Any())
            .OrderBy(m => m.Name)];

    /// <summary>
    /// One row per endpoint: the controller type name and the action name.
    /// </summary>
    public static IEnumerable<object[]> AllEndpoints() =>
        Controllers()
            .Where(c => !AnonymousByDesign.ContainsKey(c.Name))
            .SelectMany(c => Actions(c).Select(a => new object[] { c.Name, a.Name }));

    // ---- the sweep -------------------------------------------------------------------------

    /// <summary>
    /// The whole point. A nobody calls every endpoint and is told nothing.
    /// </summary>
    [Theory]
    [MemberData(nameof(AllEndpoints))]
    public async Task An_endpoint_refuses_a_caller_with_no_role_and_no_membership(
        string controllerName, string actionName)
    {
        var controllerType = Controllers().Single(c => c.Name == controllerName);
        var action = Actions(controllerType).Single(m => m.Name == actionName);

        var status = await InvokeAsync(controllerType, action);

        if (OpenByDesign.ContainsKey($"{controllerName}.{actionName}"))
        {
            // Listed as open, so it must actually be open. An entry left behind after its endpoint
            // grew a gate is a hole in the sweep that reads like coverage.
            Assert.True(
                status < 400,
                $"{controllerName}.{actionName} is listed in OpenByDesign but refused with " +
                $"{status}. Remove the entry so the sweep covers it.");
            return;
        }

        Assert.True(
            status >= 400,
            $"{controllerName}.{actionName} answered {status} to a caller who is not a system " +
            "admin and is a member of no project. Either it is missing its permission check, or " +
            "it is deliberately open and belongs in OpenByDesign with the reason.");
    }

    // ---- the structural guards ---------------------------------------------------------------

    /// <summary>
    /// Authentication is a class-level attribute, so a controller written without it is not a
    /// weaker endpoint but an unauthenticated one, and no per-action reading would show it.
    /// </summary>
    [Fact]
    public void Every_controller_requires_authentication_except_the_documented_ones()
    {
        var anonymous = Controllers()
            .Where(c => c.GetCustomAttribute<AuthorizeAttribute>(inherit: true) is null)
            .Select(c => c.Name)
            .ToList();

        Assert.Equal(AnonymousByDesign.Keys.Order(), anonymous.Order());
    }

    /// <summary>
    /// A sweep that discovers nothing passes. This is the floor that says it found the API.
    /// </summary>
    [Fact]
    public void The_sweep_finds_every_controller_and_its_endpoints()
    {
        var controllers = Controllers();
        var endpoints = controllers.Sum(c => Actions(c).Count);

        Assert.True(controllers.Count >= 20, $"Only {controllers.Count} controllers discovered.");
        Assert.True(endpoints >= 100, $"Only {endpoints} endpoints discovered.");
    }

    /// <summary>
    /// Two actions on one controller sharing a name would make the sweep's key ambiguous, and
    /// <c>Single</c> above would throw rather than pick one. Said out loud so the failure names
    /// its cause.
    /// </summary>
    [Fact]
    public void No_controller_has_two_actions_of_the_same_name()
    {
        foreach (var controller in Controllers())
        {
            var duplicates = Actions(controller)
                .GroupBy(m => m.Name)
                .Where(g => g.Count() > 1)
                .Select(g => g.Key)
                .ToList();
            Assert.True(duplicates.Count == 0, $"{controller.Name}: {string.Join(", ", duplicates)}");
        }
    }

    /// <summary>
    /// Both exception lists name real things. An entry whose endpoint was renamed or deleted stops
    /// covering anything and starts hiding whatever later takes its name.
    /// </summary>
    [Fact]
    public void The_exception_lists_name_endpoints_that_still_exist()
    {
        var controllers = Controllers().Select(c => c.Name).ToHashSet();
        foreach (var name in AnonymousByDesign.Keys)
        {
            Assert.Contains(name, controllers);
        }

        var endpoints = Controllers()
            .SelectMany(c => Actions(c).Select(a => $"{c.Name}.{a.Name}"))
            .ToHashSet();
        foreach (var key in OpenByDesign.Keys)
        {
            Assert.Contains(key, endpoints);
        }
    }

    // ---- invoking an action ------------------------------------------------------------------

    /// <summary>
    /// Builds the controller, calls the action, and reports the HTTP status the caller would see.
    /// </summary>
    private async Task<int> InvokeAsync(Type controllerType, MethodInfo action)
    {
        var controller = (ControllerBase)Construct(controllerType);
        controller.ControllerContext = new ControllerContext
        {
            // A real HttpContext: several actions read HttpContext.RequestAborted, and User is
            // read off it rather than from the controller.
            HttpContext = new DefaultHttpContext { User = Nobody },
        };

        var args = action.GetParameters().Select(p => Argument(p.ParameterType)).ToArray();
        var returned = action.Invoke(controller, args);
        return StatusOf(await UnwrapAsync(returned));
    }

    /// <summary>
    /// A signed-in user who is nothing else. No realm_access claim, so not a system admin; the
    /// stub member service denies every project.
    /// </summary>
    private static ClaimsPrincipal Nobody =>
        new(new ClaimsIdentity(
            [new Claim("sub", "nobody"), new Claim("preferred_username", "nobody")], "test"));

    /// <summary>
    /// Awaits the action if it is asynchronous and reduces the outcome to an
    /// <see cref="IActionResult"/>.
    /// </summary>
    private static async Task<object?> UnwrapAsync(object? returned)
    {
        if (returned is Task task)
        {
            await task;
            var result = task.GetType().GetProperty("Result");
            returned = result is null || result.PropertyType.Name == "VoidTaskResult"
                ? null
                : result.GetValue(task);
        }

        // ActionResult<T> carries either a result or a bare value; Convert() normalizes it, and a
        // bare value means the action returned data.
        return returned is IConvertToActionResult convertible ? convertible.Convert() : returned;
    }

    /// <summary>
    /// The status code the framework would send for a returned result.
    /// </summary>
    private static int StatusOf(object? result) => result switch
    {
        // Neither is an ObjectResult or a StatusCodeResult, and both mean refused.
        ForbidResult => StatusCodes.Status403Forbidden,
        ChallengeResult => StatusCodes.Status401Unauthorized,

        // Ok/BadRequest/NotFound/CreatedAtAction with a body all land here.
        ObjectResult o => o.StatusCode ?? StatusCodes.Status200OK,

        // Ok/NoContent/NotFound/BadRequest without one.
        StatusCodeResult s => s.StatusCode,

        FileResult => StatusCodes.Status200OK,

        // Null means the action returned a bare value rather than a result, which is a 200 with
        // that value as the body.
        _ => StatusCodes.Status200OK,
    };

    // ---- building the controller and its arguments -------------------------------------------

    /// <summary>
    /// Constructs a type by resolving its single public constructor, recursively.
    /// </summary>
    /// <remarks>
    /// This is a container in miniature rather than a hand-written fake per controller, because a
    /// hand-written one is a thing to forget: a new controller would need a new fake, and the way
    /// that failure shows up is the endpoint quietly dropping out of the sweep.
    /// </remarks>
    private object Construct(Type type)
    {
        var ctor = type.GetConstructors().OrderByDescending(c => c.GetParameters().Length).First();
        return ctor.Invoke([.. ctor.GetParameters().Select(p => Argument(p.ParameterType))]);
    }

    /// <summary>
    /// A value for one constructor or action parameter.
    /// </summary>
    /// <remarks>
    /// Values are chosen so the action gets as FAR as it can: a lookup that returns null sends most
    /// actions to a 404 before they ever reach their gate, which would pass this sweep while
    /// proving nothing. So ids resolve, DTOs are constructed rather than left null, and only the
    /// permission answers are no.
    /// </remarks>
    private object? Argument(Type type)
    {
        if (type == typeof(CancellationToken))
        {
            return CancellationToken.None;
        }
        if (type == typeof(ApplicationDbContext))
        {
            return _db;
        }
        if (type == typeof(HealthCheckService))
        {
            // ABSTRACT with no public constructor, so the miniature container below cannot
            // reach it: `GetConstructors().First()` throws before the sweep ever sees the
            // endpoint, and the endpoint drops out of the sweep as an ERROR rather than a
            // pass. A real service over an empty registration is cheaper than a stub and
            // behaves the same here, because nothing in an authorization check reads the
            // report.
            var health = new ServiceCollection();
            health.AddLogging();
            health.AddHealthChecks();
            return health.BuildServiceProvider().GetRequiredService<HealthCheckService>();
        }
        if (type == typeof(IProjectMemberService))
        {
            return new DenyAllMembers();
        }
        if (type == typeof(AgilePlanner.PluginSdk.IProjectAccess))
        {
            return new DenyAllProjectAccess();
        }
        if (type == typeof(IMapper))
        {
            return TestMapper.Instance;
        }
        if (type == typeof(IConfiguration))
        {
            return new ConfigurationBuilder().Build();
        }
        if (type == typeof(IDataProtectionProvider))
        {
            return new ServiceCollection().AddDataProtection().Services
                .BuildServiceProvider().GetRequiredService<IDataProtectionProvider>();
        }
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(ILogger<>))
        {
            return Activator.CreateInstance(typeof(NullLogger<>).MakeGenericType(type.GetGenericArguments()));
        }
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Nullable<>))
        {
            // Non-null on purpose: a null id short-circuits to 404 before the gate.
            return Activator.CreateInstance(type.GetGenericArguments()[0]);
        }
        if (type == typeof(string))
        {
            return "x";
        }
        if (type.IsArray)
        {
            return Array.CreateInstance(type.GetElementType()!, 0);
        }
        if (type.IsInterface && typeof(IEnumerable).IsAssignableFrom(type) && type.IsGenericType)
        {
            return Array.CreateInstance(type.GetGenericArguments()[0], 0);
        }
        if (type.IsInterface)
        {
            return Stub.For(type);
        }
        if (type.IsValueType)
        {
            return Activator.CreateInstance(type);
        }

        return type.GetConstructor(Type.EmptyTypes) is not null
            ? Activator.CreateInstance(type)
            : Construct(type);
    }

    /// <summary>
    /// Every project permission answered no, which is what an ordinary signed-in user gets on a
    /// project they have nothing to do with.
    /// </summary>
    private sealed class DenyAllMembers : IProjectMemberService
    {
        public Task<bool> CanAccessAsync(long projectId, ClaimsPrincipal? principal) => False;
        public Task<bool> CanAccessAsync(long projectId, Guid userId) => False;
        public Task<bool> CanEditAsync(long projectId, ClaimsPrincipal? principal) => False;
        public Task<bool> IsAdminAsync(long projectId, ClaimsPrincipal? principal) => False;
        public Task<bool> CanPlanViaProgramAsync(long projectId, ClaimsPrincipal? principal) => False;

        // Resolves: the caller is a real signed-in person, they simply have no rights. Returning
        // null here would let an endpoint pass by rejecting the identity rather than the access.
        public Task<Guid?> ResolveUserIdAsync(ClaimsPrincipal? principal) =>
            Task.FromResult<Guid?>(Guid.Parse("00000000-0000-0000-0000-0000000000ff"));

        public Task<ProjectRole?> GetRoleAsync(long projectId, Guid userId) =>
            Task.FromResult<ProjectRole?>(null);

        public Task<IReadOnlyList<long>> AccessibleProjectIdsAsync(Guid userId) =>
            Task.FromResult<IReadOnlyList<long>>([]);

        public Task<IReadOnlyList<ProjectMemberDto>> ListAsync(long projectId) =>
            Task.FromResult<IReadOnlyList<ProjectMemberDto>>([]);

        public Task<ProjectMemberDto?> AddAsync(long projectId, AddProjectMemberDto dto) =>
            Task.FromResult<ProjectMemberDto?>(null);

        public Task<bool> UpdateRoleAsync(long projectId, Guid userId, int role) => False;
        public Task<bool> RemoveAsync(long projectId, Guid userId) => False;
        public Task EnsureCreatorAdminAsync(long projectId, Guid userId) => Task.CompletedTask;

        private static Task<bool> False => Task.FromResult(false);
    }

    /// <summary>
    /// The same denial through the plugin SDK's narrower view of project access.
    /// </summary>
    private sealed class DenyAllProjectAccess : AgilePlanner.PluginSdk.IProjectAccess
    {
        public Task<bool> CanAccessAsync(long projectId, ClaimsPrincipal? user) => Task.FromResult(false);
        public Task<bool> CanEditAsync(long projectId, ClaimsPrincipal? user) => Task.FromResult(false);
        public Task<bool> IsAdminAsync(long projectId, ClaimsPrincipal? user) => Task.FromResult(false);

        // Resolves for the same reason as above: refusing the identity would let an endpoint pass
        // this sweep without ever consulting a permission.
        public Task<Guid?> ResolveUserIdAsync(ClaimsPrincipal? user) =>
            Task.FromResult<Guid?>(Guid.Parse("00000000-0000-0000-0000-0000000000ff"));
    }

    /// <summary>
    /// An interface implementation that answers every call with a harmless value.
    /// </summary>
    /// <remarks>
    /// The services behind a gate are irrelevant to whether the gate holds, and standing one up for
    /// real would drag a database and a plugin catalog into a test about an <c>if</c> statement.
    /// What matters is that the stub never returns null where null would end the action early:
    /// nullable ids resolve and DTOs are constructed, so the action runs on into its check.
    /// </remarks>
    // Not sealed: DispatchProxy generates a subclass of this at runtime.
    private class Stub : DispatchProxy
    {
        internal static object For(Type interfaceType) =>
            // Selected by shape rather than by name: DispatchProxy.Create has more than one
            // overload, and GetMethod(name) throws on the ambiguity.
            typeof(DispatchProxy).GetMethods()
                .Single(m => m.Name == nameof(DispatchProxy.Create)
                             && m.GetGenericArguments().Length == 2
                             && m.GetParameters().Length == 0)
                .MakeGenericMethod(interfaceType, typeof(Stub))
                .Invoke(null, null)!;

        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            var returnType = method!.ReturnType;
            if (returnType == typeof(Task))
            {
                return Task.CompletedTask;
            }
            if (returnType.IsGenericType && returnType.GetGenericTypeDefinition() == typeof(Task<>))
            {
                var inner = returnType.GetGenericArguments()[0];
                return typeof(Task).GetMethod(nameof(Task.FromResult))!
                    .MakeGenericMethod(inner)
                    .Invoke(null, [Value(inner)]);
            }
            return Value(returnType);
        }

        private static object? Value(Type type)
        {
            if (type == typeof(void))
            {
                return null;
            }
            if (type == typeof(string))
            {
                return "x";
            }
            if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Nullable<>))
            {
                return Activator.CreateInstance(type.GetGenericArguments()[0]);
            }
            if (type.IsArray)
            {
                return Array.CreateInstance(type.GetElementType()!, 0);
            }
            if (type.IsInterface && type.IsGenericType && typeof(IEnumerable).IsAssignableFrom(type))
            {
                return Array.CreateInstance(type.GetGenericArguments()[0], 0);
            }
            if (type.IsValueType)
            {
                return Activator.CreateInstance(type);
            }
            // A DTO the action will read a project id off. Constructed rather than null so the
            // action reaches its gate instead of stopping at a 404.
            return type.GetConstructor(Type.EmptyTypes) is not null
                ? Activator.CreateInstance(type)
                : null;
        }
    }
}
