using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.ApiService.Services.Interfaces;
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
/// Host implementations of the SDK's host-context contracts (Specs/PluginArchitecture.md section C) -
/// thin adapters over existing core services, registered once so every plugin gets them with no
/// per-plugin core edits.
/// </summary>
public sealed class ProjectAccessAdapter(IProjectMemberService _members) : IProjectAccess
{
    public Task<bool> CanAccessAsync(long projectId, ClaimsPrincipal? principal)
        => _members.CanAccessAsync(projectId, principal);

    public Task<bool> CanEditAsync(long projectId, ClaimsPrincipal? principal)
        => _members.CanEditAsync(projectId, principal);

    public Task<bool> IsAdminAsync(long projectId, ClaimsPrincipal? principal)
        => _members.IsAdminAsync(projectId, principal);

    public Task<Guid?> ResolveUserIdAsync(ClaimsPrincipal? principal)
        => _members.ResolveUserIdAsync(principal);
}

/// <summary>Read-only work-item access for plugins. The project scope is enforced HERE, not
/// trusted from the caller: an item from another project is reported as missing.</summary>
/// <remarks>Kept working, not deleted: an out-of-tree plugin built against the obsolete contract
/// should get a compiler warning telling it what to move to, not a DI failure at startup.</remarks>
[Obsolete("Backs the obsolete IWorkItemAccess. New code uses IPluginData<TPlugin>.")]
public sealed class WorkItemAccessAdapter(ICardService _cards) : IWorkItemAccess
{
    public async Task<CardDto?> GetAsync(long projectId, long cardId, CancellationToken ct)
    {
        var card = await _cards.GetDtoAsync(cardId);
        return card is null || card.ProjectId != projectId ? null : card;
    }
}

/// <summary>The one core mutation plugins may perform: writing an agreed estimate onto a work
/// item. Deliberately a field-level update - nothing else on the card is touched.</summary>
/// <remarks>Note what this does NOT do, and why it is superseded: it writes through the repository,
/// so it bypasses the card service's invariants and lifecycle hooks, and it takes the actor as a
/// STRING with no principal to check anything against.</remarks>
[Obsolete("Backs the obsolete IEstimateWriter. New code uses IPluginData<TPlugin>.")]
public sealed class EstimateWriterAdapter(
    ICardRepository _cards,
    ILogger<EstimateWriterAdapter> _logger) : IEstimateWriter
{
    public async Task<bool> SetStoryPointsAsync(
        long projectId, long cardId, int points, string actor, CancellationToken ct)
    {
        var card = await _cards.GetByIdAsync(cardId);
        if (card is null || card.ProjectId != projectId)
        {
            return false;
        }
        card.StoryPoints = Math.Max(0, points);
        card.UpdatedAt = DateTime.UtcNow;
        await _cards.UpdateAsync(card);
        _logger.LogInformation("{Actor} set story points of card {CardId} to {Points} (plugin estimate)",
            actor, cardId, card.StoryPoints);
        return true;
    }
}

/// <summary>Display identity (name + avatar) for user ids a plugin already holds.</summary>
public sealed class UserDirectoryAdapter(IUserRepository _users) : IUserDirectory
{
    public async Task<IReadOnlyDictionary<Guid, UserSummary>> GetAsync(
        IReadOnlyCollection<Guid> userIds, CancellationToken ct)
    {
        if (userIds.Count == 0)
        {
            return new Dictionary<Guid, UserSummary>();
        }
        var users = await _users.GetByIdsAsync(userIds.Distinct().ToList());
        return users.ToDictionary(
            u => u.Id,
            u =>
            {
                var fullName = $"{u.FirstName} {u.LastName}".Trim();
                return new UserSummary(u.Id, fullName.Length > 0 ? fullName : u.Username, u.ProfileImageUrl);
            });
    }
}

/// <summary>SDK-visible view of <see cref="PluginGate"/> for plugin-side gating (e.g. a plugin's
/// own Run endpoint honoring its enable/disable switch).</summary>
public sealed class PluginGateAdapter(PluginGate _gate) : IPluginGate
{
    public bool IsEnabledForProject(object service, long projectId)
        => _gate.IsEnabledForProject(service, projectId);
}
