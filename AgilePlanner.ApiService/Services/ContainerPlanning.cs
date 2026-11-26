using AgilePlanner.ApiService.Errors;
using AgilePlanner.ApiService.Repositories;
using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using AutoMapper;
using Microsoft.Extensions.Logging;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services;

/// <summary>
/// Plans a container into a sprint, or back to the backlog, by moving the open work under it (Specs/
/// CardHierarchy.md, "Planning a container").
/// </summary>
/// <remarks>
/// <para>
/// The container itself never gets a sprint. A sprint would then have two truths about its scope,
/// and work added to a feature later would quietly join a running sprint. Planning is a bulk action
/// on the work: each card that moves is moved as a drag would move it, through
/// <see cref="ICardService.AssignToSprintAsync"/>, so its scope event, audit entry and roll-up are
/// the same as if it had been dragged on its own.
/// </para>
/// <para>
/// Work in the running sprint stays put: taking it out changes that sprint's scope, which should be
/// done on the card. Closed work stays where it was done, so no finished sprint's history changes.
/// Only work in the container's own project is planned, since only that project's sprints are on
/// offer.
/// </para>
/// </remarks>
public sealed class ContainerPlanning(
    ICardRepository _cards,
    ISprintRepository _sprints,
    IProjectRepository _projects,
    ICardTypeCatalog _cardTypes,
    ICardService _cardService,
    PlannerTransaction _transaction,
    IMapper _mapper,
    ILogger<ContainerPlanning> _logger)
{
    /// <summary>
    /// What planning the container into <paramref name="sprintId"/> (null: the backlog) would do.
    /// Null when the container is not there.
    /// </summary>
    public async Task<PlanPreviewDto?> PreviewAsync(long containerId, long? sprintId)
        => await PlanAsync(containerId, sprintId);

    /// <summary>
    /// Plans it, in one transaction, and says what it did.
    /// </summary>
    public Task<PlanPreviewDto?> CommitAsync(long containerId, long? sprintId) => _transaction.RunAsync(async () =>
    {
        var plan = await PlanAsync(containerId, sprintId);
        if (plan is null)
        {
            return null;
        }
        foreach (var item in plan.Moving)
        {
            await _cardService.AssignToSprintAsync(item.Id, sprintId);
        }
        _logger.LogInformation(
            "Planned container {ContainerId} into sprint {SprintId}: {Moved} moved, {Stayed} stayed in the running sprint",
            containerId, sprintId, plan.Moving.Count, plan.InRunningSprint.Count);
        return plan;
    });

    /// <summary>
    /// What happens to one piece of work. Pure, so the table in the spec is what is tested.
    /// </summary>
    /// <param name="work">The work item.</param>
    /// <param name="target">The sprint planned into, or null for the backlog.</param>
    /// <param name="sprints">The project's sprints by id.</param>
    public static PlanOutcome Outcome(Card work, long? target, IReadOnlyDictionary<long, Sprint> sprints)
    {
        if (work.CompletedAt != null)
        {
            return PlanOutcome.Closed;
        }
        if (work.SprintId == target)
        {
            return PlanOutcome.AlreadyThere;
        }
        if (work.SprintId is long current && sprints.TryGetValue(current, out var sprint)
            && (sprint.IsActive || sprint.Status == SprintStatus.Active))
        {
            return PlanOutcome.StaysInRunningSprint;
        }
        return PlanOutcome.Moves;
    }

    private async Task<PlanPreviewDto?> PlanAsync(long containerId, long? sprintId)
    {
        var container = await _cards.GetByIdAsync(containerId);
        if (container is null)
        {
            return null;
        }
        var type = await _cardTypes.ResolveAsync(container.CardTypeId);
        if (type.Kind != CardTypeKind.Container || !type.Plannable)
        {
            throw new ApiErrorException(CardErrors.NotPlannable(type.Name));
        }

        var sprints = (await _sprints.GetByProjectAsync(container.ProjectId)).ToDictionary(s => s.Id);
        if (sprintId is long target)
        {
            if (!sprints.TryGetValue(target, out var sprint))
            {
                throw new ApiErrorException(CardErrors.PlanSprintElsewhere());
            }
            if (sprint.Status == SprintStatus.Completed)
            {
                throw new ApiErrorException(CardErrors.PlanSprintCompleted(sprint.Name));
            }
        }

        var work = await WorkUnderAsync(container);
        var key = (await _projects.GetByIdAsync(container.ProjectId))?.Key ?? "";
        var preview = new PlanPreviewDto { ContainerId = containerId, SprintId = sprintId };
        foreach (var card in work)
        {
            switch (Outcome(card, sprintId, sprints))
            {
                case PlanOutcome.Moves:
                    preview.Moving.Add(Item(card, key, sprints));
                    break;
                case PlanOutcome.StaysInRunningSprint:
                    preview.InRunningSprint.Add(Item(card, key, sprints));
                    break;
                case PlanOutcome.Closed:
                    preview.Closed++;
                    break;
                default:
                    preview.AlreadyThere++;
                    break;
            }
        }
        return preview;
    }

    /// <summary>
    /// The work under a container at any depth, in its project, in the project's order.
    /// </summary>
    private async Task<List<Card>> WorkUnderAsync(Card container)
    {
        var cards = await _cards.GetByProjectAsync(container.ProjectId);
        var byParent = cards.Where(c => c.ParentId.HasValue).ToLookup(c => c.ParentId!.Value);
        var under = new HashSet<long>();
        var queue = new Queue<long>([container.Id]);
        var seen = new HashSet<long> { container.Id };
        while (queue.Count > 0)
        {
            foreach (var child in byParent[queue.Dequeue()])
            {
                if (!seen.Add(child.Id))
                {
                    continue;
                }
                switch ((await _cardTypes.ResolveAsync(child.CardTypeId)).Kind)
                {
                    case CardTypeKind.WorkItem:
                        under.Add(child.Id);
                        break;
                    case CardTypeKind.Container:
                        queue.Enqueue(child.Id);
                        break;
                }
            }
        }
        return cards.Where(c => under.Contains(c.Id)).ToList();
    }

    private PlanItemDto Item(Card card, string projectKey, IReadOnlyDictionary<long, Sprint> sprints)
    {
        var item = _mapper.Map<PlanItemDto>(card);
        item.Ref = $"{projectKey}-{card.Number}";
        item.SprintName = card.SprintId is long id && sprints.TryGetValue(id, out var sprint) ? sprint.Name : null;
        return item;
    }
}
