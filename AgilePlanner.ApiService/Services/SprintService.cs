using AgilePlanner.ApiService.LiveNotices;
using AgilePlanner.ApiService.Repositories;
using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.ApiService.Resources;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.PluginSdk;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using AutoMapper;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services;

public class SprintService(
    ISprintRepository _sprintRepository,
    ICardRepository _cardRepository,
    ISprintScopeEventRepository _scopeEvents,
    CardChanges _cardChanges,
    PlannerTransaction _transaction,
    EntityLifecycle _lifecycle,
    LiveNoticeBuffer _notices,
    IChangeOrigin _origin,
    IMapper _mapper,
    ILogger<SprintService> _logger) : ISprintService
{
    /// <summary>
    /// Whoever is making this request, as an event names them: the person, or the plugin acting
    /// with nobody present.
    /// </summary>
    private string Actor => _origin.UserName ?? _origin.PluginName ?? "system";

    public async Task<IReadOnlyList<SprintScopeEventDto>> GetScopeEventsAsync(long sprintId)
    {
        var events = await _scopeEvents.GetBySprintAsync(sprintId);
        return events.Select(_mapper.Map<SprintScopeEventDto>).ToList();
    }

    /// <summary>
    /// Completes a sprint: records its committed scope (for reports), marks it completed/inactive,
    /// and carries unfinished items back to the backlog so they can be re-planned. Finished cards
    /// stay on the sprint for reporting.
    /// </summary>
    public async Task<SprintDto?> CompleteAsync(long id)
    {
        // One transaction: the sprint is not left completed with half its unfinished work still
        // on it.
        var sprint = await _transaction.RunAsync(async () =>
        {
            var completing = await _sprintRepository.GetByIdAsync(id);
            if (completing is null)
            {
                return null;
            }

            var cards = await _cardRepository.GetBySprintAsync(id);
            completing.CommittedPoints = cards.Sum(c => c.StoryPoints ?? 0);
            completing.Status = SprintStatus.Completed;
            completing.IsActive = false;
            completing.CompletedAt = DateTime.UtcNow;
            completing.UpdatedAt = DateTime.UtcNow;
            await _sprintRepository.UpdateAsync(completing);

            // Each unfinished card changes as any card does, so plugins hear of it. No scope
            // change is recorded, because the sprint is no longer active: handing work back at
            // the end is not what the scope report is for.
            foreach (var card in cards.Where(c => c.CompletedAt is null))
            {
                var before = CardFacts.Of(card);
                card.SprintId = null;
                card.ColumnId = null;
                card.SwimlaneId = null;
                await _cardChanges.SaveAsync(card, before);
            }
            return completing;
        });
        if (sprint is null)
        {
            return null;
        }

        _logger.LogInformation("Completed sprint {SprintId} ({Points} pts committed)", id, sprint.CommittedPoints);

        // The first non-card lifecycle event. A sprint closing is the most obvious thing an
        // integration wants to know about, and until IEntityLifecycleHook existed there was no way
        // for a plugin to hear it (Specs/CodeQualityReview.md B1).
        await _lifecycle.RaiseAsync(
            EntityKinds.Sprint, sprint.Id, sprint.ProjectId, EntityLifecycleEvent.Transitioned,
            actorName: Actor, transition: "completed",
            details: new Dictionary<string, string?>
            {
                ["name"] = sprint.Name,
                ["committedPoints"] = sprint.CommittedPoints?.ToString(),
            });

        return _mapper.Map<SprintDto>(sprint);
    }

    public async Task<SprintDto?> GetDtoAsync(long id)
    {
        var sprint = await _sprintRepository.GetByIdAsync(id);
        return sprint is null ? null : _mapper.Map<SprintDto>(sprint);
    }

    public async Task<IReadOnlyList<SprintDto>> GetByProjectAsync(long projectId)
    {
        var sprints = await _sprintRepository.GetByProjectAsync(projectId);

        // One grouped query for every sprint's contents. Fetching each sprint's cards separately
        // to draw its progress bar would cost a request per sprint and pull every card of every
        // sprint the project has ever run.
        var rollups = await _cardRepository.GetSprintRollupsAsync(projectId);

        return sprints.Select(s =>
        {
            var dto = _mapper.Map<SprintDto>(s);
            var rollup = rollups.TryGetValue(s.Id, out var r) ? r : ContainerCounts.Empty;
            dto.ItemCount = rollup.ItemCount;
            dto.DoneItemCount = rollup.DoneItemCount;
            dto.TotalPoints = rollup.TotalPoints;
            dto.DonePoints = rollup.DonePoints;
            return dto;
        }).ToList();
    }

    public async Task<SprintDto?> GetActiveAsync(long projectId)
    {
        var sprint = await _sprintRepository.GetActiveByProjectAsync(projectId);
        return sprint is null ? null : _mapper.Map<SprintDto>(sprint);
    }

    public async Task<SprintDto> AddAsync(CreateSprintDto dto, string createdBy)
    {
        var sprint = _mapper.Map<Sprint>(dto);
        // Postgres timestamptz requires UTC-kind DateTimes.
        sprint.StartDate = Timestamps.ToUtc(dto.StartDate);
        sprint.EndDate = Timestamps.ToUtc(dto.EndDate);
        sprint.CreatedAt = DateTime.UtcNow;
        sprint.UpdatedAt = DateTime.UtcNow;
        sprint.CreatedByName = createdBy;
        sprint.Status = SprintStatus.Planned;

        sprint = await _sprintRepository.AddAsync(sprint);
        _logger.LogInformation("Created sprint {SprintId} in project {ProjectId}", sprint.Id, sprint.ProjectId);
        Notify(sprint, "created");
        return _mapper.Map<SprintDto>(sprint);
    }

    public async Task<SprintDto?> UpdateAsync(long id, UpdateSprintDto dto)
    {
        var sprint = await _sprintRepository.GetByIdAsync(id);
        if (sprint is null)
        {
            return null;
        }

        sprint.Name = dto.Name;
        sprint.Goal = dto.Goal;
        sprint.StartDate = Timestamps.ToUtc(dto.StartDate);
        sprint.EndDate = Timestamps.ToUtc(dto.EndDate);
        sprint.Status = (SprintStatus)dto.Status;
        sprint.UpdatedAt = DateTime.UtcNow;

        sprint = await _sprintRepository.UpdateAsync(sprint);
        Notify(sprint, "updated");
        return _mapper.Map<SprintDto>(sprint);
    }

    /// <summary>
    /// Mark this sprint active. Multiple sprints can be active at once; the project
    /// board unifies all of them. (The date-range requirement is enforced at the controller,
    /// which knows whether the project uses true sprints or dateless "boards".)
    /// </summary>
    public async Task<SprintDto?> ActivateAsync(long id)
    {
        var sprint = await _sprintRepository.GetByIdAsync(id);
        if (sprint is null)
        {
            return null;
        }

        sprint.IsActive = true;
        sprint.Status = SprintStatus.Active;
        sprint.UpdatedAt = DateTime.UtcNow;
        sprint = await _sprintRepository.UpdateAsync(sprint);

        await _lifecycle.RaiseAsync(
            EntityKinds.Sprint, sprint.Id, sprint.ProjectId, EntityLifecycleEvent.Transitioned,
            actorName: Actor, transition: "activated",
            details: new Dictionary<string, string?> { ["name"] = sprint.Name });

        return _mapper.Map<SprintDto>(sprint);
    }

    public async Task<bool> DeleteAsync(long id)
    {
        var sprint = await _sprintRepository.GetByIdAsync(id);
        if (sprint is null || !await _sprintRepository.DeleteAsync(id))
        {
            return false;
        }
        Notify(sprint, "deleted");
        return true;
    }

    /// <summary>
    /// Tells the pages open on the sprint's project. Starting and completing a sprint need no call
    /// here: they raise lifecycle events, which do it.
    /// </summary>
    private void Notify(Sprint sprint, string action) =>
        _notices.Add(sprint.ProjectId, new LiveNotice
        {
            Kind = LiveNoticeKinds.Sprint,
            Id = sprint.Id.ToString(System.Globalization.CultureInfo.InvariantCulture),
            Action = action,
        });
}
