using AgilePlanner.ApiService.Repositories;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services;

/// <summary>
/// Owns per-project, per-card-type workflows. Every workflow is bracketed by the fixed
/// "New" and "Closed" states; admins add/remove the intermediate states. Workflows are
/// created lazily on first read, seeding intermediates from the project's current board
/// columns so existing boards keep working unchanged.
/// </summary>
public class WorkflowService(
    WorkflowStateRepository _states,
    BoardRepository _boards,
    ColumnRepository _columns,
    ILogger<WorkflowService> _logger)
{
    public async Task<IReadOnlyList<WorkflowStateDto>> ListAsync(long projectId, CardType cardType)
    {
        var states = await _states.GetForWorkflowAsync(projectId, cardType);
        if (states.Count == 0)
        {
            states = await SeedAsync(projectId, cardType);
        }
        return states.Select(ToDto).ToList();
    }

    public async Task<WorkflowStateDto?> AddAsync(long projectId, CreateWorkflowStateDto dto)
    {
        var name = (dto.Name ?? "").Trim();
        if (name.Length == 0)
        {
            throw new InvalidOperationException("State name is required.");
        }
        if (name.Equals(WorkflowState.NewName, StringComparison.OrdinalIgnoreCase)
            || name.Equals(WorkflowState.ClosedName, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"\"{WorkflowState.NewName}\" and \"{WorkflowState.ClosedName}\" are built-in and always part of every workflow.");
        }

        var existing = await ListEntitiesAsync(projectId, (CardType)dto.CardType);
        if (existing.Any(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException($"State \"{name}\" already exists in this workflow.");
        }

        var maxIntermediate = existing.Where(s => !s.IsFixed).Select(s => s.Position).DefaultIfEmpty(0).Max();
        var state = await _states.AddAsync(new WorkflowState
        {
            ProjectId = projectId,
            CardType = (CardType)dto.CardType,
            Name = name,
            Position = maxIntermediate + 1,
            IsFixed = false,
        });
        return ToDto(state);
    }

    /// <summary>Deletes an intermediate state. Cards in it keep the state name and surface
    /// in the board's orphan list. Returns false when the state is fixed or not in the project.</summary>
    public async Task<bool> DeleteAsync(long projectId, long stateId)
    {
        var state = await _states.GetByIdAsync(stateId);
        if (state is null || state.ProjectId != projectId || state.IsFixed)
        {
            return false;
        }
        await _states.RemoveAsync(state);
        return true;
    }

    private async Task<IReadOnlyList<WorkflowState>> ListEntitiesAsync(long projectId, CardType cardType)
    {
        var states = await _states.GetForWorkflowAsync(projectId, cardType);
        return states.Count == 0 ? await SeedAsync(projectId, cardType) : states;
    }

    /// <summary>First read of a workflow: create New/Closed plus intermediates taken from the
    /// project's board columns, so the default workflow matches the board the team already uses.</summary>
    private async Task<IReadOnlyList<WorkflowState>> SeedAsync(long projectId, CardType cardType)
    {
        var seeded = new List<WorkflowState>
        {
            new() { ProjectId = projectId, CardType = cardType, Name = WorkflowState.NewName, Position = 0, IsFixed = true },
            new() { ProjectId = projectId, CardType = cardType, Name = WorkflowState.ClosedName, Position = WorkflowState.ClosedPosition, IsFixed = true },
        };

        var position = 1;
        foreach (var board in await _boards.GetByProjectAsync(projectId))
        {
            foreach (var column in (await _columns.GetByBoardAsync(board.Id)).OrderBy(c => c.Position))
            {
                var mapped = (column.MappedState ?? column.Name).Trim();
                if (mapped.Length == 0
                    || mapped.Equals(WorkflowState.NewName, StringComparison.OrdinalIgnoreCase)
                    || mapped.Equals(WorkflowState.ClosedName, StringComparison.OrdinalIgnoreCase)
                    || seeded.Any(s => s.Name.Equals(mapped, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }
                seeded.Add(new WorkflowState { ProjectId = projectId, CardType = cardType, Name = mapped, Position = position++ });
            }
        }

        await _states.AddRangeAsync(seeded);
        _logger.LogInformation("Seeded workflow for project {ProjectId} card type {CardType} with {Count} states",
            projectId, cardType, seeded.Count);
        return seeded.OrderBy(s => s.Position).ToList();
    }

    private static WorkflowStateDto ToDto(WorkflowState s) => new()
    {
        Id = s.Id,
        ProjectId = s.ProjectId,
        CardType = (int)s.CardType,
        Name = s.Name,
        Position = s.Position,
        IsFixed = s.IsFixed,
    };
}
