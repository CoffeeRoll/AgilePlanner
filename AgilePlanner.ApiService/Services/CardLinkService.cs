using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using AutoMapper;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services;

/// <summary>
/// Card-to-card associations (dependencies and related work), including links across
/// projects - the caller's project visibility is enforced when listing.
/// </summary>
public class CardLinkService(
    ICardLinkRepository _links,
    ICardRepository _cards,
    IProjectRepository _projects,
    ILinkTypeService _linkTypes,
    IMapper _mapper,
    ILogger<CardLinkService> _logger) : ICardLinkService
{
    public async Task<long?> GetProjectIdForCardAsync(long cardId)
        => (await _cards.GetByIdAsync(cardId))?.ProjectId;

    public async Task<long?> GetProjectIdForLinkAsync(long linkId)
    {
        var link = await _links.GetByIdAsync(linkId);
        if (link is null)
        {
            return null;
        }
        return await GetProjectIdForCardAsync(link.SourceCardId);
    }

    /// <summary>
    /// Both ends' project ids (a cross-project link has two); empty when missing.
    /// </summary>
    public async Task<IReadOnlyList<long>> GetProjectIdsForLinkAsync(long linkId)
    {
        var link = await _links.GetByIdAsync(linkId);
        if (link is null)
        {
            return [];
        }
        var cards = await _cards.GetByIdsAsync(new[] { link.SourceCardId, link.TargetCardId });
        return cards.Select(c => c.ProjectId).Distinct().ToList();
    }

    public async Task<IReadOnlyList<CardLinkDto>> GetForCardAsync(long cardId, Func<long, Task<bool>>? canAccessProject)
    {
        var links = await _links.GetForCardAsync(cardId);
        return await ToDtosAsync(links, canAccessProject);
    }

    /// <summary>
    /// Creates a link; returns null when invalid (missing cards, self-link,
    /// unknown/invisible link type, or a duplicate in either direction). Cross-project links
    /// are allowed - the controller verifies the caller can see the target project.
    /// </summary>
    public async Task<CardLinkDto?> AddAsync(CreateCardLinkDto dto)
    {
        if (dto.SourceCardId == dto.TargetCardId)
        {
            return null;
        }

        var source = await _cards.GetByIdAsync(dto.SourceCardId);
        var target = await _cards.GetByIdAsync(dto.TargetCardId);
        if (source is null || target is null)
        {
            return null;
        }
        if (!await _linkTypes.ExistsAsync(dto.LinkTypeId))
        {
            return null;
        }
        if (await _links.ExistsBetweenAsync(dto.SourceCardId, dto.TargetCardId))
        {
            return null;
        }

        var link = await _links.AddAsync(new CardLink
        {
            SourceCardId = dto.SourceCardId,
            TargetCardId = dto.TargetCardId,
            LinkTypeId = dto.LinkTypeId,
            CreatedAt = DateTime.UtcNow,
        });
        _logger.LogInformation("Linked card {Source} -> {Target} (type {Type})", link.SourceCardId, link.TargetCardId, link.LinkTypeId);

        return (await ToDtosAsync([link], canAccessProject: null)).FirstOrDefault();
    }

    public Task<bool> DeleteAsync(long id) => _links.DeleteAsync(id);

    public async Task<(long SourceCardId, long TargetCardId)?> GetEndsAsync(long id)
        => await _links.GetByIdAsync(id) is { } link ? (link.SourceCardId, link.TargetCardId) : null;

    /// <summary>
    /// Changes a link's type, swaps its ends, or both, in one save. A pair is linked at most once
    /// in either direction, so swapping the ends cannot make a duplicate.
    /// </summary>
    public async Task<CardLinkDto?> UpdateAsync(long id, UpdateCardLinkDto dto)
    {
        var link = await _links.GetByIdAsync(id);
        if (link is null || !await _linkTypes.ExistsAsync(dto.LinkTypeId))
        {
            return null;
        }
        if (dto.Reverse)
        {
            (link.SourceCardId, link.TargetCardId) = (link.TargetCardId, link.SourceCardId);
        }
        link.LinkTypeId = dto.LinkTypeId;
        await _links.UpdateAsync(link);
        _logger.LogInformation("Changed link {Id} to {Source} -> {Target} (type {Type})", link.Id, link.SourceCardId, link.TargetCardId, link.LinkTypeId);
        return (await ToDtosAsync([link], canAccessProject: null)).FirstOrDefault();
    }

    private async Task<IReadOnlyList<CardLinkDto>> ToDtosAsync(IReadOnlyList<CardLink> links, Func<long, Task<bool>>? canAccessProject)
    {
        if (links.Count == 0)
        {
            return [];
        }

        var cardIds = links.SelectMany(l => new[] { l.SourceCardId, l.TargetCardId }).Distinct().ToList();
        var cards = (await _cards.GetByIdsAsync(cardIds)).ToDictionary(c => c.Id);
        var projectIds = cards.Values.Select(c => c.ProjectId).Distinct().ToList();
        var keys = (await _projects.GetByIdsAsync(projectIds)).ToDictionary(p => p.Id, p => p.Key);

        // Visibility: links may cross projects; the caller only sees links whose OTHER end
        // lives in a project they can access. The check comes in as a delegate so the web
        // identity (ClaimsPrincipal) never enters the service layer; null = internal use,
        // no filtering.
        var accessible = new Dictionary<long, bool>();
        foreach (var projectId in projectIds)
        {
            accessible[projectId] = canAccessProject is null || await canAccessProject(projectId);
        }

        var result = new List<CardLinkDto>();
        foreach (var link in links)
        {
            // Links to deleted cards are silently hidden rather than shown broken.
            if (!cards.TryGetValue(link.SourceCardId, out var source) ||
                !cards.TryGetValue(link.TargetCardId, out var target))
            {
                continue;
            }
            if (!accessible[source.ProjectId] || !accessible[target.ProjectId])
            {
                continue;
            }

            var dto = _mapper.Map<CardLinkDto>(link);
            dto.SourceRef = $"{keys.GetValueOrDefault(source.ProjectId, "")}-{source.Number}";
            dto.SourceTitle = source.Title;
            dto.TargetRef = $"{keys.GetValueOrDefault(target.ProjectId, "")}-{target.Number}";
            dto.TargetTitle = target.Title;
            result.Add(dto);
        }
        return result;
    }
}
