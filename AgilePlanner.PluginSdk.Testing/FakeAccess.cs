using AgilePlanner.Dtos.Planner;
using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.PluginSdk.Testing;

/// <summary>
/// An <see cref="IProjectAccess"/> whose answers a test sets directly.
/// </summary>
/// <remarks>
/// Defaults to refusing everything. A permissive default would mean a plugin that never checks
/// rights passes its tests, which is the opposite of useful: the whole reason a plugin is handed
/// this interface is that it is expected to ask before acting.
/// </remarks>
public sealed class FakeProjectAccess : IProjectAccess
{
    private readonly HashSet<long> _readable = [];
    private readonly HashSet<long> _editable = [];
    private readonly HashSet<long> _administered = [];

    /// <summary>The id <see cref="ResolveUserIdAsync"/> returns. Null models an unresolvable caller.</summary>
    public Guid? UserId { get; set; } = Guid.NewGuid();

    public FakeProjectAccess CanRead(params long[] projectIds)
    {
        foreach (var id in projectIds)
        {
            _readable.Add(id);
        }
        return this;
    }

    /// <summary>Grants edit, and read with it - edit without read is not a state the host produces.</summary>
    public FakeProjectAccess CanEdit(params long[] projectIds)
    {
        foreach (var id in projectIds)
        {
            _editable.Add(id);
            _readable.Add(id);
        }
        return this;
    }

    /// <summary>Grants administration, and edit and read with it.</summary>
    public FakeProjectAccess IsAdmin(params long[] projectIds)
    {
        foreach (var id in projectIds)
        {
            _administered.Add(id);
        }
        return CanEdit(projectIds);
    }

    public Task<bool> CanAccessAsync(long projectId, ClaimsPrincipal? principal) =>
        Task.FromResult(_readable.Contains(projectId));

    public Task<bool> CanEditAsync(long projectId, ClaimsPrincipal? principal) =>
        Task.FromResult(_editable.Contains(projectId));

    public Task<bool> IsAdminAsync(long projectId, ClaimsPrincipal? principal) =>
        Task.FromResult(_administered.Contains(projectId));

    public Task<Guid?> ResolveUserIdAsync(ClaimsPrincipal? principal) => Task.FromResult(UserId);
}

/// <summary>
/// An <see cref="IWorkItemAccess"/> backed by a dictionary.
/// </summary>
/// <remarks>
/// Returns null for an item in a project the caller cannot read, rather than throwing. That
/// matches the host: this interface is the *visibility* view, and "you cannot see it" and "it does
/// not exist" are deliberately indistinguishable through it - telling them apart would make it a
/// way to probe for work items in projects you have no rights to.
/// <para>
/// Kept, not deleted, for the same reason the host keeps its adapter: a published testing package
/// that drops a type turns an out-of-tree plugin's test suite from a warning naming the
/// replacement into a compile error naming nothing.
/// </para>
/// </remarks>
[Obsolete("Doubles the obsolete IWorkItemAccess. New plugin tests use FakePluginData: "
    + "data.AsUser(principal).WorkItems.GetAsync(cardId, ct), which enforces capability grants "
    + "the way the host does. See Specs/PluginDataAccess.md.")]
public sealed class FakeWorkItemAccess(FakeProjectAccess access) : IWorkItemAccess
{
    private readonly Dictionary<long, CardDto> _cards = [];

    public FakeWorkItemAccess Seed(CardDto card)
    {
        _cards[card.Id] = card;
        return this;
    }

    public async Task<CardDto?> GetAsync(long projectId, long cardId, CancellationToken ct)
    {
        if (!await access.CanAccessAsync(projectId, principal: null))
        {
            return null;
        }
        return _cards.TryGetValue(cardId, out var card) && card.ProjectId == projectId ? card : null;
    }
}
