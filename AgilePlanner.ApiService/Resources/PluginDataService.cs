using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.Dtos.Planner;
using AgilePlanner.PluginSdk;
using Microsoft.Extensions.Logging;
using System;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Resources;

/// <summary>
/// Resolves the OWNING project of a record — the authority boundary for every plugin operation
/// (Specs/PluginDataAccess.md §B). Deliberately TOTAL: a record whose owner cannot be resolved is
/// reported as unknown and the caller denies, never default-allows.
/// </summary>
public sealed class OwningProjectResolver(ICardService _cards)
{
    /// <summary>The project that owns the work item, or null when it does not exist.</summary>
    public Task<long?> OfWorkItemAsync(long cardId) => _cards.GetProjectIdAsync(cardId);
}

/// <summary>Mints per-plugin data accessors. Registered once by the host; the SDK's
/// <c>AddPluginData&lt;TPlugin&gt;</c> resolves it and binds the plugin's identity.</summary>
public sealed class PluginDataFactory(
    PluginAuthorizer _authorizer,
    OwningProjectResolver _owners,
    ICardService _cards,
    ICardRepository _cardRepo,
    ApplicationDbContext _db,
    ILogger<PluginDataFactory> _logger) : IPluginDataFactory
{
    public IPluginData For(PluginIdentity identity)
        => new PluginDataService(identity, _authorizer, _owners, _cards, _cardRepo, _db, _logger);
}

/// <summary>Data access bound to one plugin. Each call must pick an actor, which produces a scope.</summary>
public sealed class PluginDataService(
    PluginIdentity _identity,
    PluginAuthorizer _authorizer,
    OwningProjectResolver _owners,
    ICardService _cards,
    ICardRepository _cardRepo,
    ApplicationDbContext _db,
    ILogger _logger) : IPluginData
{
    public IPluginDataScope AsUser(ClaimsPrincipal principal)
    {
        // Both facts are recorded: the plugin carried it out, on this person's behalf. Attributing
        // it to only one of them would misrepresent what happened.
        var actor = AuditActor.PluginForUser(
            _identity.Name,
            principal?.Identity?.Name ?? principal?.FindFirst("preferred_username")?.Value ?? "unknown");
        return new Scope(_identity, PluginCaller.User(principal!), actor,
            _authorizer, _owners, _cards, _cardRepo, _db, _logger);
    }

    public IPluginDataScope AsPlugin()
        => new Scope(_identity, PluginCaller.Plugin(), AuditActor.PluginAlone(_identity.Name),
            _authorizer, _owners, _cards, _cardRepo, _db, _logger);

    private sealed class Scope(
        PluginIdentity identity,
        PluginCaller caller,
        AuditActor actor,
        PluginAuthorizer authorizer,
        OwningProjectResolver owners,
        ICardService cards,
        ICardRepository cardRepo,
        ApplicationDbContext db,
        ILogger logger) : IPluginDataScope
    {
        public IWorkItemData WorkItems { get; } =
            new WorkItemData(identity, caller, actor, authorizer, owners, cards, cardRepo, db, logger);
    }
}

/// <summary>
/// Work-item operations for one caller context. Phase 1 exposes exactly what plugins could already
/// do (read a card, set its estimate) — the point of this phase is the enforcement path, not new
/// powers.
/// </summary>
internal sealed class WorkItemData(
    PluginIdentity _identity,
    PluginCaller _caller,
    AuditActor _actor,
    PluginAuthorizer _authorizer,
    OwningProjectResolver _owners,
    ICardService _cards,
    ICardRepository _cardRepo,
    ApplicationDbContext _db,
    ILogger _logger) : IWorkItemData
{
    public async Task<CardDto?> GetAsync(long cardId, CancellationToken ct)
    {
        // Ownership first: rights are evaluated against the project that OWNS the card, never
        // against whatever project the plugin happens to be working in.
        var projectId = await _owners.OfWorkItemAsync(cardId);
        if (projectId is null)
        {
            return null; // doesn't exist — a different answer from "not allowed"
        }
        await _authorizer.EnsureAsync(_identity, _caller, PluginCapabilities.WorkItemsRead, projectId.Value, isWrite: false, ct);
        return await _cards.GetDtoAsync(cardId);
    }

    public async Task<bool> SetStoryPointsAsync(long cardId, int points, CancellationToken ct)
    {
        var projectId = await _owners.OfWorkItemAsync(cardId);
        if (projectId is null)
        {
            return false;
        }
        await _authorizer.EnsureAsync(_identity, _caller, PluginCapabilities.WorkItemsWrite, projectId.Value, isWrite: true, ct);

        var card = await _cardRepo.GetByIdAsync(cardId);
        if (card is null)
        {
            return false;
        }
        card.StoryPoints = Math.Max(0, points);
        card.UpdatedAt = DateTime.UtcNow;

        // Attribute the write to this plugin (and the user it acts for) for the duration of the
        // save, then hand the context back to the request's own actor — the same context serves
        // the rest of the request, and it must not keep blaming the plugin.
        var previous = _db.AuditActor;
        _db.AuditActor = _actor;
        try
        {
            await _cardRepo.UpdateAsync(card);
        }
        finally
        {
            _db.AuditActor = previous;
        }
        return true;
    }
}
