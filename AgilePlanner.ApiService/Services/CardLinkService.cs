using AgilePlanner.ApiService.Repositories;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services;

/// <summary>Card-to-card associations (dependencies and related work).</summary>
public class CardLinkService(
    CardLinkRepository _links,
    CardRepository _cards,
    ProjectRepository _projects,
    LinkTypeService _linkTypes,
    ILogger<CardLinkService> _logger)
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

    public async Task<IReadOnlyList<CardLinkDto>> GetForCardAsync(long cardId)
    {
        var links = await _links.GetForCardAsync(cardId);
        return await ToDtosAsync(links);
    }

    /// <summary>Creates a link; returns null when invalid (missing cards, self-link,
    /// cross-project link, unknown/invisible link type, or a duplicate in either direction).</summary>
    public async Task<CardLinkDto?> AddAsync(CreateCardLinkDto dto)
    {
        if (dto.SourceCardId == dto.TargetCardId)
        {
            return null;
        }

        var source = await _cards.GetByIdAsync(dto.SourceCardId);
        var target = await _cards.GetByIdAsync(dto.TargetCardId);
        if (source is null || target is null || source.ProjectId != target.ProjectId)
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

        return (await ToDtosAsync([link])).FirstOrDefault();
    }

    public Task<bool> DeleteAsync(long id) => _links.DeleteAsync(id);

    private async Task<IReadOnlyList<CardLinkDto>> ToDtosAsync(IReadOnlyList<CardLink> links)
    {
        if (links.Count == 0)
        {
            return [];
        }

        var cardIds = links.SelectMany(l => new[] { l.SourceCardId, l.TargetCardId }).Distinct().ToList();
        var cards = (await _cards.GetByIdsAsync(cardIds)).ToDictionary(c => c.Id);
        var projectIds = cards.Values.Select(c => c.ProjectId).Distinct().ToList();
        var keys = (await _projects.GetByIdsAsync(projectIds)).ToDictionary(p => p.Id, p => p.Key);

        var result = new List<CardLinkDto>();
        foreach (var link in links)
        {
            // Links to deleted cards are silently hidden rather than shown broken.
            if (!cards.TryGetValue(link.SourceCardId, out var source) ||
                !cards.TryGetValue(link.TargetCardId, out var target))
            {
                continue;
            }

            result.Add(new CardLinkDto
            {
                Id = link.Id,
                LinkTypeId = link.LinkTypeId,
                SourceCardId = source.Id,
                SourceRef = $"{keys.GetValueOrDefault(source.ProjectId, "")}-{source.Number}",
                SourceTitle = source.Title,
                TargetCardId = target.Id,
                TargetRef = $"{keys.GetValueOrDefault(target.ProjectId, "")}-{target.Number}",
                TargetTitle = target.Title,
            });
        }
        return result;
    }
}
