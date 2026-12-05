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
    ICardTypeCatalog _cardTypes,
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
        // Forward-only: the child's cards keep parents in the program; a parent there is no longer
        // in the place a parent may be, so each is dropped by the next save of its card.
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

        // Every descendant project, then all their cards, and what each card's type does.
        var cards = await _cardRepository.GetByProjectsAsync(ProjectHierarchy.SubtreeIds(programId, all));
        var types = new Dictionary<long, CardTypeInfo>();
        foreach (var typeId in cards.Select(c => c.CardTypeId).Distinct())
        {
            types[typeId] = await _cardTypes.ResolveAsync(typeId);
        }
        var byId = cards.ToDictionary(c => c.Id);
        var byParent = cards.Where(c => c.ParentId.HasValue).ToLookup(c => c.ParentId!.Value);

        // Task progress: the work under a card at any depth, in any project of the program. A
        // marker under a container counts as nothing.
        var progress = new Dictionary<long, (int Done, int Total)>();
        (int Done, int Total) Progress(Card card)
        {
            if (progress.TryGetValue(card.Id, out var cached))
            {
                return cached;
            }
            progress[card.Id] = (0, 0); // guards a loop the rules forbid, should one ever be stored
            var done = 0;
            var total = 0;
            foreach (var child in byParent[card.Id])
            {
                switch (types[child.CardTypeId].Kind)
                {
                    case CardTypeKind.WorkItem:
                        total++;
                        done += child.CompletedAt != null ? 1 : 0;
                        break;
                    case CardTypeKind.Container:
                        var (d, t) = Progress(child);
                        done += d;
                        total += t;
                        break;
                }
            }
            return progress[card.Id] = (done, total);
        }

        // Where the open work under each container falls, across every project of the program.
        var spans = ContainerSpans.Of(cards.Select(c => (c, types[c.CardTypeId].Kind)).ToList());

        // The top of a project's own tree: a container with no parent in its own project, either
        // no parent at all or one in the program above.
        bool TopOfItsProject(Card c) =>
            c.ParentId is not long parentId || !byId.TryGetValue(parentId, out var parent) || parent.ProjectId != c.ProjectId;

        // Items: this program's own containers and markers, plus each DIRECT child's markers (they
        // feed the expandable per-project milestone rows) and the containers at the top of it.
        var directChildIds = directChildren.Select(p => p.Id).ToHashSet();
        var items = cards
            .Where(c =>
            {
                var kind = types[c.CardTypeId].Kind;
                return (c.ProjectId == programId && kind != CardTypeKind.WorkItem)
                    || (directChildIds.Contains(c.ProjectId) && kind == CardTypeKind.Marker)
                    || (directChildIds.Contains(c.ProjectId) && kind == CardTypeKind.Container && TopOfItsProject(c));
            })
            .Select(c =>
            {
                var type = types[c.CardTypeId];
                var (done, total) = type.Kind == CardTypeKind.Marker ? (0, 0) : Progress(c);
                var item = _mapper.Map<ProgramTimelineItemDto>(c);
                item.ProjectKey = all[c.ProjectId].Key;
                item.TypeColor = type.Color;
                item.TimelineMarker = type.TimelineMarker;
                item.LevelRank = type.Level;
                item.ProgramEpicId = c.ParentId is long parentId && byId.TryGetValue(parentId, out var parent)
                    && parent.ProjectId != c.ProjectId ? parentId : null;
                item.DoneTasks = done;
                item.TotalTasks = total;
                if (spans.TryGetValue(c.Id, out var span))
                {
                    item.RollUpStartDate = span.Start;
                    item.RollUpDueDate = span.Due;
                }
                return item;
            })
            .ToList();

        return new ProgramTimelineDto
        {
            ProgramId = programId,
            ProgramName = program.Name,
            ProgramKey = program.Key,
            Children = _mapper.Map<List<ProgramChildDto>>(directChildren),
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
            ProgramPlanning.Apply(row, c, (await _cardTypes.ResolveAsync(c.CardTypeId)).Kind, today);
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
