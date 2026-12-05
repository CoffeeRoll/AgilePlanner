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
/// Saved planning-page layouts (Specs/PlanningLayouts.md, "Layouts on the planning page"). Who may
/// change one is the controller's to decide: its owner while it is personal, the project's admins
/// once it is shared.
/// </summary>
public sealed class PlanningLayoutService(
    IPlanningLayoutRepository _layouts,
    ICardTypeCatalog _cardTypes,
    IMapper _mapper,
    ILogger<PlanningLayoutService> _logger)
{
    /// <summary>
    /// What a user sees in a project: their personal layouts, then the ones shared with it.
    /// </summary>
    public async Task<IReadOnlyList<PlanningLayoutDto>> ListAsync(Guid userId, long projectId) =>
        (await _layouts.GetVisibleAsync(userId, projectId)).Select(l => Dto(l, userId)).ToList();

    /// <summary>
    /// The layout as stored, for deciding who may change it; null when there is none.
    /// </summary>
    public Task<PlanningLayout?> FindAsync(long id) => _layouts.GetAsync(id);

    public async Task<PlanningLayoutDto> CreateAsync(Guid userId, long projectId, SavePlanningLayoutDto dto)
    {
        var name = ValidName(dto.Name);
        var columns = await ValidColumnsAsync(dto.Columns);
        var count = dto.Shared ? await _layouts.CountSharedAsync(projectId) : await _layouts.CountPersonalAsync(userId);
        if (count >= PlanningLayout.MaxLayouts)
        {
            throw new ApiErrorException(PlanningLayoutErrors.TooMany(PlanningLayout.MaxLayouts));
        }

        var now = DateTime.UtcNow;
        var layout = await _layouts.AddAsync(new PlanningLayout
        {
            OwnerUserId = userId,
            ProjectId = dto.Shared ? projectId : null,
            Name = name,
            SortOrder = dto.SortOrder ?? count,
            CreatedAt = now,
            UpdatedAt = now,
            Columns = columns,
        });
        _logger.LogInformation("User {UserId} saved planning layout {LayoutId} ({Shared})",
            userId, layout.Id, dto.Shared ? $"shared with project {projectId}" : "personal");
        return Dto(layout, userId);
    }

    public async Task<PlanningLayoutDto> UpdateAsync(Guid userId, PlanningLayout layout, SavePlanningLayoutDto dto)
    {
        if (dto.Name is not null)
        {
            layout.Name = ValidName(dto.Name);
        }
        if (dto.Columns is not null)
        {
            var columns = await ValidColumnsAsync(dto.Columns);
            layout.Columns.Clear();
            layout.Columns.AddRange(columns);
        }
        if (dto.SortOrder is int sortOrder)
        {
            layout.SortOrder = sortOrder;
        }
        layout.UpdatedAt = DateTime.UtcNow;
        await _layouts.SaveAsync();
        return Dto(layout, userId);
    }

    /// <summary>
    /// Shares a layout with a project, or makes it personal again. It stays its owner's either way.
    /// </summary>
    public async Task<PlanningLayoutDto> ShareAsync(Guid userId, PlanningLayout layout, long? projectId)
    {
        if (projectId is long target && layout.ProjectId != target
            && await _layouts.CountSharedAsync(target) >= PlanningLayout.MaxLayouts)
        {
            throw new ApiErrorException(PlanningLayoutErrors.TooMany(PlanningLayout.MaxLayouts));
        }
        layout.ProjectId = projectId;
        layout.UpdatedAt = DateTime.UtcNow;
        await _layouts.SaveAsync();
        _logger.LogInformation("Planning layout {LayoutId} is now {Shared}",
            layout.Id, projectId is long p ? $"shared with project {p}" : "personal");
        return Dto(layout, userId);
    }

    public async Task DeleteAsync(PlanningLayout layout)
    {
        await _layouts.DeleteAsync(layout);
        _logger.LogInformation("Deleted planning layout {LayoutId}", layout.Id);
    }

    private PlanningLayoutDto Dto(PlanningLayout layout, Guid userId)
    {
        var dto = _mapper.Map<PlanningLayoutDto>(layout);
        dto.IsMine = layout.OwnerUserId == userId;
        return dto;
    }

    private static string ValidName(string? name)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
        {
            throw new ApiErrorException(PlanningLayoutErrors.NameRequired());
        }
        if (trimmed.Length > PlanningLayout.NameMaxLength)
        {
            throw new ApiErrorException(PlanningLayoutErrors.NameTooLong(PlanningLayout.NameMaxLength));
        }
        return trimmed;
    }

    /// <summary>
    /// One to three columns, each a kind there is, a level column on a level above work, none
    /// shown twice; numbered left to right.
    /// </summary>
    private async Task<List<PlanningLayoutColumn>> ValidColumnsAsync(List<PlanningLayoutColumnDto>? columns)
    {
        if (columns is null || columns.Count == 0 || columns.Count > PlanningLayout.MaxColumns)
        {
            throw new ApiErrorException(PlanningLayoutErrors.ColumnCount(PlanningLayout.MaxColumns));
        }
        var levels = (await _cardTypes.GetLevelsAsync()).Where(l => l.Rank > 0).Select(l => l.Id).ToHashSet();
        var seen = new HashSet<(string, long?)>();
        var valid = new List<PlanningLayoutColumn>();
        foreach (var dto in columns)
        {
            var kind = dto.Kind?.Trim().ToLowerInvariant() ?? string.Empty;
            if (!PlanningColumnKinds.All.Contains(kind))
            {
                throw new ApiErrorException(PlanningLayoutErrors.UnknownColumn(dto.Kind ?? string.Empty));
            }
            var levelId = kind == PlanningColumnKinds.Level ? dto.LevelId : null;
            if (kind == PlanningColumnKinds.Level && (levelId is not long id || !levels.Contains(id)))
            {
                throw new ApiErrorException(PlanningLayoutErrors.LevelNotFound());
            }
            if (!seen.Add((kind, levelId)))
            {
                throw new ApiErrorException(PlanningLayoutErrors.DuplicateColumn());
            }
            var column = _mapper.Map<PlanningLayoutColumn>(dto);
            column.Kind = kind;
            column.LevelId = levelId;
            column.Position = valid.Count;
            valid.Add(column);
        }
        return valid;
    }
}
