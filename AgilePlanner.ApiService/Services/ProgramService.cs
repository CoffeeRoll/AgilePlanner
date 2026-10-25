using AgilePlanner.ApiService.Errors;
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
/// Program hierarchy management (attach/detach children) and the program master timeline.
/// Progress at the program level is measured in TASKS COMPLETED - story points are
/// deliberately not considered (Specs/Programs.md).
/// </summary>
public class ProgramService(
    IProjectRepository _projectRepository,
    ICardRepository _cardRepository,
    ProjectGraphCache _projectGraph,
    IMapper _mapper,
    ILogger<ProgramService> _logger) : IProgramService
{
    public async Task<IReadOnlyList<ProjectDto>> GetChildrenAsync(long programId)
    {
        var all = await _projectGraph.GetAsync();
        return all.Values
            .Where(p => p.ParentProjectId == programId)
            .OrderBy(p => p.Name)
            .Select(_mapper.Map<ProjectDto>)
            .ToList();
    }

    public async Task AttachChildAsync(long programId, long childProjectId)
    {
        var program = await _projectRepository.GetByIdAsync(programId);
        if (program is null || program.Type != ProjectType.Program)
        {
            throw new ApiErrorException(ProgramErrors.NotAProgram());
        }
        var child = await _projectRepository.GetByIdAsync(childProjectId);
        if (child is null || child.Id == programId)
        {
            throw new ApiErrorException(ProgramErrors.InvalidChild());
        }
        if (child.ParentProjectId is not null)
        {
            throw new ApiErrorException(child.ParentProjectId == programId
                ? ProgramErrors.AlreadyChild()
                : ProgramErrors.HasAnotherParent());
        }
        var all = await _projectGraph.GetAsync();
        if (ProjectHierarchy.WouldCreateCycle(childProjectId, programId, all))
        {
            throw new ApiErrorException(ProgramErrors.WouldCycle());
        }

        child.ParentProjectId = programId;
        child.UpdatedAt = DateTime.UtcNow;
        await _projectRepository.UpdateAsync(child);
        _logger.LogInformation("Attached project {ChildId} under program {ProgramId}", childProjectId, programId);
    }

    public async Task<bool> DetachChildAsync(long programId, long childProjectId)
    {
        var child = await _projectRepository.GetByIdAsync(childProjectId);
        if (child is null || child.ParentProjectId != programId)
        {
            return false;
        }
        // Forward-only: existing ProgramEpicId links on the child's epics are left in place;
        // the next edit of each epic clears them (they no longer apply once unparented).
        child.ParentProjectId = null;
        child.UpdatedAt = DateTime.UtcNow;
        await _projectRepository.UpdateAsync(child);
        _logger.LogInformation("Detached project {ChildId} from program {ProgramId}", childProjectId, programId);
        return true;
    }

    public async Task<ProgramTimelineDto?> GetTimelineAsync(long programId)
    {
        var all = await _projectGraph.GetAsync();
        if (!all.TryGetValue(programId, out var program) || program.Type != ProjectType.Program)
        {
            return null;
        }

        var directChildren = all.Values
            .Where(p => p.ParentProjectId == programId)
            .OrderBy(p => p.Name)
            .ToList();

        // Every descendant project (for the recursive task rollup), then all their cards.
        var cards = await _cardRepository.GetByProjectsAsync(ProjectHierarchy.SubtreeIds(programId, all));

        // Task counts per project-level epic: tasks are everything that isn't an epic-like type.
        var taskCounts = new Dictionary<long, (int Done, int Total)>();
        foreach (var c in cards)
        {
            if (c.EpicId is not long epicId ||
                c.BuiltInType is CardType.Epic or CardType.ProgramEpic or CardType.Milestone)
            {
                continue;
            }
            var (done, total) = taskCounts.GetValueOrDefault(epicId);
            taskCounts[epicId] = (done + (c.CompletedAt != null ? 1 : 0), total + 1);
        }

        // Program-epic tree: roll leaf-epic task counts up through ProgramEpicId links.
        var byProgramEpic = cards
            .Where(c => c.ProgramEpicId.HasValue && c.BuiltInType is CardType.Epic or CardType.ProgramEpic)
            .ToLookup(c => c.ProgramEpicId!.Value);
        var rollup = new Dictionary<long, (int Done, int Total)>();
        (int Done, int Total) Progress(Card card)
        {
            if (card.BuiltInType == CardType.Epic)
            {
                return taskCounts.GetValueOrDefault(card.Id);
            }
            if (rollup.TryGetValue(card.Id, out var cached))
            {
                return cached;
            }
            rollup[card.Id] = (0, 0); // cycle guard
            var done = 0;
            var total = 0;
            foreach (var child in byProgramEpic[card.Id])
            {
                var (d, t) = Progress(child);
                done += d;
                total += t;
            }
            rollup[card.Id] = (done, total);
            return (done, total);
        }

        // Items: this program's ProgramEpics + Milestones, plus each DIRECT child's epics
        // and milestones (child milestones feed the expandable per-project milestone rows).
        var directChildIds = directChildren.Select(p => p.Id).ToHashSet();
        var items = cards
            .Where(c =>
                (c.ProjectId == programId && c.BuiltInType is CardType.ProgramEpic or CardType.Milestone) ||
                (directChildIds.Contains(c.ProjectId) && c.BuiltInType == CardType.Milestone) ||
                (directChildIds.Contains(c.ProjectId) && all[c.ProjectId].Type == ProjectType.Program && c.BuiltInType == CardType.ProgramEpic) ||
                (directChildIds.Contains(c.ProjectId) && all[c.ProjectId].Type != ProjectType.Program && c.BuiltInType == CardType.Epic))
            .Select(c =>
            {
                var (done, total) = c.BuiltInType == CardType.Milestone ? (0, 0) : Progress(c);
                return new ProgramTimelineItemDto
                {
                    CardId = c.Id,
                    ProjectId = c.ProjectId,
                    ProjectKey = all[c.ProjectId].Key,
                    Number = c.Number,
                    Title = c.Title,
                    Type = (int)c.CardTypeId,
                    Color = c.Color,
                    // Every item here is a built-in type, by the filter above.
                    TypeColor = BuiltInCardTypes.For(c.BuiltInType!.Value).Color,
                    StartDate = c.StartDate,
                    DueDate = c.DueDate,
                    ProgramEpicId = c.ProgramEpicId,
                    DoneTasks = done,
                    TotalTasks = total,
                    Completed = c.CompletedAt != null,
                };
            })
            .ToList();

        return new ProgramTimelineDto
        {
            ProgramId = programId,
            ProgramName = program.Name,
            ProgramKey = program.Key,
            Children = directChildren.Select(p => new ProgramChildDto
            {
                ProjectId = p.Id,
                Name = p.Name,
                Key = p.Key,
                IsProgram = p.Type == ProjectType.Program,
            }).ToList(),
            Items = items,
        };
    }

    public async Task<ProgramReportDto?> GetReportAsync(long programId)
    {
        var all = await _projectGraph.GetAsync();
        if (!all.TryGetValue(programId, out var program) || program.Type != ProjectType.Program)
        {
            return null;
        }

        var directChildren = all.Values
            .Where(p => p.ParentProjectId == programId)
            .OrderBy(p => p.Name)
            .ToList();

        // Every descendant, remembering which DIRECT child's subtree it belongs to, so one
        // card query serves every row.
        var topOf = new Dictionary<long, long>();
        foreach (var child in directChildren)
        {
            foreach (var id in ProjectHierarchy.SubtreeIds(child.Id, all))
            {
                topOf[id] = child.Id;
            }
        }
        var cards = await _cardRepository.GetByProjectsAsync([programId, .. topOf.Keys]);

        var rowByTop = directChildren.ToDictionary(p => p.Id, p => new ProgramReportRowDto
        {
            ProjectId = p.Id,
            Key = p.Key,
            Name = p.Name,
            IsProgram = p.Type == ProjectType.Program,
        });
        var own = new ProgramReportRowDto
        {
            ProjectId = programId,
            Key = program.Key,
            Name = program.Name,
            IsProgram = true,
        };

        var today = DateTime.UtcNow.Date;
        foreach (var c in cards)
        {
            var row = c.ProjectId == programId
                ? own
                : rowByTop[topOf[c.ProjectId]];
            ProgramPlanning.Apply(row, c, today);
        }

        return new ProgramReportDto
        {
            ProgramId = programId,
            ProgramName = program.Name,
            ProgramKey = program.Key,
            Own = own,
            Rows = directChildren.Select(p => rowByTop[p.Id]).ToList(),
        };
    }
}
