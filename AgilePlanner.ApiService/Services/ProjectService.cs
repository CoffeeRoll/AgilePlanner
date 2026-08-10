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

public class ProjectService(
    IProjectRepository _projectRepository,
    ProjectGraphCache _projectGraph,
    IBoardRepository _boardRepository,
    IColumnRepository _columnRepository,
    IProjectFavoriteRepository _favorites,
    IProjectMemberService _members,
    IMapper _mapper,
    ILogger<ProjectService> _logger) : IProjectService
{
    public async Task<ProjectDto?> GetDtoAsync(long id)
    {
        var project = await _projectRepository.GetByIdAsync(id);
        if (project is null)
        {
            return null;
        }
        var dto = _mapper.Map<ProjectDto>(project);
        var all = await _projectGraph.GetAsync();
        dto.EffectiveArchiveDeletedCards = ProjectHierarchy.ResolveArchiveDeletedCards(id, all);
        dto.EffectiveConfirmDirectClose = ProjectHierarchy.ResolveConfirmDirectClose(id, all);
        if (project.ParentProjectId is long parentId && all.TryGetValue(parentId, out var parent))
        {
            dto.ParentProjectName = parent.Name;
        }
        return dto;
    }

    public async Task<IReadOnlyList<ProjectDto>> GetByIdsAsync(IReadOnlyCollection<long> ids)
    {
        var projects = await _projectRepository.GetByIdsAsync(ids);
        var all = await _projectGraph.GetAsync();
        var dtos = projects.Select(_mapper.Map<ProjectDto>).ToList();
        foreach (var dto in dtos)
        {
            dto.EffectiveArchiveDeletedCards = ProjectHierarchy.ResolveArchiveDeletedCards(dto.Id, all);
            dto.EffectiveConfirmDirectClose = ProjectHierarchy.ResolveConfirmDirectClose(dto.Id, all);
            if (dto.ParentProjectId is long parentId && all.TryGetValue(parentId, out var parent))
            {
                dto.ParentProjectName = parent.Name;
            }
        }
        return dtos;
    }

    /// <summary>Ids of projects any signed-in user may view read-only.</summary>
    public async Task<IReadOnlyList<long>> PublicProjectIdsAsync()
        => (await _projectRepository.GetAllAsync()).Where(p => p.IsPublic).Select(p => p.Id).ToList();

    public async Task<ProjectDto> AddAsync(CreateProjectDto dto, string createdBy)
    {
        var project = _mapper.Map<Project>(dto);
        project.Key = await GenerateKeyAsync(dto.Key, dto.Name);
        project.CreatedAt = DateTime.UtcNow;
        project.UpdatedAt = DateTime.UtcNow;
        project.CreatedByName = createdBy;
        ApplyFeatureTemplate(project);

        project = await _projectRepository.AddAsync(project);
        _logger.LogInformation("Created project {ProjectId} ({Key})", project.Id, project.Key);

        // Every project gets a ready-to-use default board with template columns, so the user
        // lands on a working board without any extra setup. Programs are the exception:
        // they're planning-only environments with no board at all.
        if (project.Type != ProjectType.Program)
        {
            await CreateDefaultBoardAsync(project, createdBy);
        }

        return _mapper.Map<ProjectDto>(project);
    }

    /// <summary>Seeds the feature flags from the project type. The type is only a starting
    /// template - admins can toggle every feature afterwards in project settings.</summary>
    private static void ApplyFeatureTemplate(Project project)
    {
        switch (project.Type)
        {
            case ProjectType.Kanban:
                project.EnableSprints = false;
                project.EnableReports = false;
                project.EnableGantt = false;
                project.EnforceWipLimits = true;
                break;
            case ProjectType.Scrum:
                // Iteration-based rather than date-based; the timeline stays opt-in.
                project.EnableGantt = false;
                break;
            case ProjectType.Waterfall:
                project.EnableSprints = false;
                project.EnableStoryPoints = false;
                project.EnableReports = false;
                break;
            case ProjectType.IssueTracker:
                project.EnableSprints = false;
                project.EnableEpics = false;
                project.EnableStoryPoints = false;
                project.EnableReports = false;
                project.EnableGantt = false;
                project.DefaultCardType = CardType.Bug;
                break;
            case ProjectType.Program:
                // Pure planning/visibility environment: the timeline is the only tool.
                project.EnableSprints = false;
                project.EnableEpics = false;
                project.EnableStoryPoints = false;
                project.EnableReports = false;
                project.EnableTestPlans = false;
                project.EnableGantt = true;
                project.DefaultCardType = CardType.ProgramEpic;
                break;
                // Generic keeps everything enabled (the entity defaults).
        }
    }

    /// <summary>
    /// Resolves the project key: sanitizes a requested key, or derives one from the name
    /// (word initials, else first letters), then de-dupes against existing project keys.
    /// </summary>
    private async Task<string> GenerateKeyAsync(string? requested, string name)
    {
        var key = new string((requested ?? "").Where(char.IsLetterOrDigit).Take(6).ToArray()).ToUpperInvariant();

        if (key.Length == 0)
        {
            var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Where(w => char.IsLetterOrDigit(w[0]))
                .ToList();
            key = words.Count >= 2
                ? string.Concat(words.Take(4).Select(w => char.ToUpperInvariant(w[0])))
                : new string(name.Where(char.IsLetter).Take(3).ToArray()).ToUpperInvariant();
        }
        if (key.Length == 0)
        {
            key = "PRJ";
        }

        var existing = (await _projectRepository.GetAllAsync())
            .Select(p => p.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!existing.Contains(key))
        {
            return key;
        }
        for (var i = 2; ; i++)
        {
            var candidate = key + i;
            if (!existing.Contains(candidate))
            {
                return candidate;
            }
        }
    }

    private async Task CreateDefaultBoardAsync(Project project, string createdBy)
    {
        var board = await _boardRepository.AddAsync(new Board
        {
            ProjectId = project.Id,
            Name = "Board",
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
            CreatedByName = createdBy,
        });

        var columns = BoardTemplates.ColumnsFor(project.Type);
        for (var i = 0; i < columns.Count; i++)
        {
            await _columnRepository.AddAsync(new BoardColumn
            {
                BoardId = board.Id,
                Name = columns[i],
                Position = i,
                MappedState = BoardTemplates.MappedStateFor(i, columns.Count, columns[i]),
            });
        }
    }

    public async Task<ProjectDto?> UpdateAsync(long id, UpdateProjectDto dto)
    {
        var project = await _projectRepository.GetByIdAsync(id);
        if (project is null)
        {
            return null;
        }

        // Parenting is managed exclusively through the program child endpoints (admin of both
        // sides required) - a project can no longer choose its own parent here. And a project
        // can't morph into/out of a Program after creation (boards, cards, and children all
        // assume the kind is stable).
        var newType = (ProjectType)dto.Type;
        if ((project.Type == ProjectType.Program) != (newType == ProjectType.Program))
        {
            throw new InvalidOperationException("A project can't be converted to or from a program.");
        }

        project.Name = dto.Name;
        project.Description = dto.Description;
        project.Type = newType;
        project.ArchiveDeletedCards = dto.ArchiveDeletedCards;
        project.ConfirmDirectClose = dto.ConfirmDirectClose;
        var wentPrivate = false;
        if (dto.IsPublic is bool isPublic)
        {
            wentPrivate = project.IsPublic && !isPublic;
            project.IsPublic = isPublic;
        }
        if (dto.EnableSprints is bool sprints)
        {
            project.EnableSprints = sprints;
        }

        if (dto.EnableEpics is bool epics)
        {
            project.EnableEpics = epics;
        }

        if (dto.EnableStoryPoints is bool points)
        {
            project.EnableStoryPoints = points;
        }

        if (dto.EnableReports is bool reports)
        {
            project.EnableReports = reports;
        }

        if (dto.EnforceWipLimits is bool wip)
        {
            project.EnforceWipLimits = wip;
        }

        if (dto.EnableGantt is bool gantt)
        {
            project.EnableGantt = gantt;
        }

        if (dto.EnableTestPlans is bool testPlans)
        {
            project.EnableTestPlans = testPlans;
        }

        if (dto.DefaultCardType is int defaultType)
        {
            project.DefaultCardType = (CardType)defaultType;
        }

        if (dto.DisabledPlugins is not null)
        {
            project.DisabledPlugins = string.Join(",",
                dto.DisabledPlugins.Select(p => p.Trim()).Where(p => p.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase));
        }

        project.UpdatedAt = DateTime.UtcNow;

        project = await _projectRepository.UpdateAsync(project);

        // Save first, then prune: the access check below reads the project's new visibility.
        if (wentPrivate)
        {
            await PruneFavoritesForLostAccessAsync(project.Id);
        }
        return (await GetDtoAsync(project.Id))!;
    }

    /// <summary>
    /// A project just turned private, so anyone who starred it while it was public but can't
    /// see it any more loses the star - a favorite should never point at something the user
    /// can no longer open. Access, not bare membership, is the test: a user who still reaches
    /// the project through an ancestor program keeps theirs.
    /// </summary>
    private async Task PruneFavoritesForLostAccessAsync(long projectId)
    {
        var starredBy = await _favorites.GetUserIdsForProjectAsync(projectId);
        var lost = new List<Guid>();
        foreach (var userId in starredBy)
        {
            if (!await _members.CanAccessAsync(projectId, userId))
            {
                lost.Add(userId);
            }
        }
        if (lost.Count == 0)
        {
            return;
        }
        await _favorites.RemoveForUsersAsync(projectId, lost);
        _logger.LogInformation(
            "Project {ProjectId} turned private: removed {Count} favorite(s) from users who lost access",
            projectId, lost.Count);
    }

    public Task<IReadOnlyList<long>> FavoriteProjectIdsAsync(Guid userId)
        => _favorites.GetProjectIdsForUserAsync(userId);

    public Task SetFavoriteAsync(long projectId, Guid userId, bool favorite)
        => favorite ? _favorites.AddAsync(projectId, userId) : _favorites.RemoveAsync(projectId, userId);

    public Task<bool> DeleteAsync(long id) => _projectRepository.DeleteAsync(id);
}
