using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using AgilePlanner.PluginSdk;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Resources;

/// <summary>
/// One plugin acting as one actor. Every operation in every area goes through
/// <see cref="AuthorizeAsync"/> or <see cref="WriteAsync{T}"/>, so there is one place the checks,
/// the attribution, and the ceilings are applied - and one place to look when asking whether an
/// operation is safe.
/// </summary>
internal sealed class PluginCallContext(
    PluginIdentity identity,
    PluginCaller caller,
    AuditActor actor,
    string authorName,
    PluginCallBudget budget,
    PluginDataDependencies deps)
{
    public PluginIdentity Identity { get; } = identity;
    public PluginCaller Caller { get; } = caller;

    /// <summary>
    /// Whose name lands in CreatedByName - the acting user, or the plugin when it acts
    /// alone, so the UI never implies a person did something a robot did.
    /// </summary>
    public string AuthorName { get; } = authorName;

    public PluginDataDependencies Deps { get; } = deps;

    public ICardService Cards => Deps.Cards;
    public ICommentService Comments => Deps.Comments;
    public ISprintService Sprints => Deps.Sprints;
    public OwningProjectResolver Owners => Deps.Owners;

#pragma warning disable CS0618 // Superseded for plugins; still the host's own graph contract.
    public IResourceGraph Graph => Deps.Graph;
#pragma warning restore CS0618

    /// <summary>
    /// Authorizes against the record's owning project, or throws.
    /// </summary>
    public Task AuthorizeAsync(string capability, long projectId, bool isWrite, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Deps.Authorizer.EnsureAsync(Identity, Caller, capability, projectId, isWrite, ct);
    }

    /// <summary>
    /// The same question, answered rather than thrown - for narrowing a search scope.
    /// </summary>
    public Task<bool> MayAsync(string capability, long projectId, CancellationToken ct)
        => Deps.Authorizer.IsAllowedAsync(Identity, Caller, capability, projectId, isWrite: false, ct);

    /// <summary>
    /// Runs an authorized write with attribution and the ceilings applied. The audit actor is set
    /// for the duration and handed back after: the same DbContext serves the rest of the request,
    /// and it must not keep blaming the plugin.
    /// </summary>
    public async Task<T> WriteAsync<T>(Func<Task<T>> operation)
    {
        try
        {
            budget.EnterWrite(Identity.Name);
        }
        catch (PluginQuotaExceededException ex)
        {
            // Worth surfacing for the same reason a denial is: a plugin hitting a ceiling is either
            // looping or doing far more than anyone expected of it.
            Deps.Logger.LogWarning(
                "Plugin '{Plugin}' hit the {Limit} limit of {Value}", ex.Plugin, ex.Limit, ex.Value);
            throw;
        }

        var previous = Deps.Db.AuditActor;
        Deps.Db.AuditActor = actor;
        try
        {
            return await operation();
        }
        finally
        {
            Deps.Db.AuditActor = previous;
            budget.ExitWrite();
        }
    }

    /// <summary>
    /// The projects this actor may search. <c>AsUser</c> gets the user's own; a plugin
    /// acting alone gets nothing implicitly - it must name where it is working.
    /// </summary>
    public async Task<IReadOnlyList<long>> SearchableProjectsAsync(CancellationToken ct)
    {
        if (Caller.Kind != PluginActorKind.User)
        {
            // There is no "everywhere" for a plugin with no user: system-actor mode is granted per
            // project, so an unscoped search would be asking the host to guess.
            throw new PluginAccessDeniedException(Identity.Name, PluginCapabilities.WorkItemsRead, 0,
                "a query made without a user must name the projects to search");
        }

        var userId = await Deps.Members.ResolveUserIdAsync(Caller.Principal);
        return userId is null ? [] : await Deps.Members.AccessibleProjectIdsAsync(userId.Value);
    }
}
