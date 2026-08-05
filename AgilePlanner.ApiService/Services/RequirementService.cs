using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services;

/// <summary>
/// Requirement documents: WHAT must be built, as first-class project artifacts. They join the
/// reference graph via the "requirement" provider, linking to the documentation pages that elaborate
/// them and the work items / pull requests that implement them.
/// </summary>
public class RequirementService(
    IRequirementRepository _requirements,
    ILogger<RequirementService> _logger) : IRequirementService
{
    public async Task<long?> GetProjectIdAsync(long id)
        => (await _requirements.GetByIdAsync(id))?.ProjectId;

    public async Task<RequirementDto?> GetDtoAsync(long id)
    {
        var requirement = await _requirements.GetByIdAsync(id);
        return requirement is null ? null : ToDto(requirement);
    }

    public async Task<IReadOnlyList<RequirementDto>> GetByProjectAsync(long projectId)
        => (await _requirements.GetByProjectAsync(projectId)).Select(ToDto).ToList();

    public async Task<RequirementDto> AddAsync(CreateRequirementDto dto, string createdBy)
    {
        var requirement = await _requirements.AddAsync(new Requirement
        {
            ProjectId = dto.ProjectId,
            Number = await _requirements.GetMaxNumberAsync(dto.ProjectId) + 1,
            Title = dto.Title.Trim(),
            Body = dto.Body ?? string.Empty,
            Status = NormalizeStatus(dto.Status),
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
            CreatedByName = createdBy,
        });

        _logger.LogInformation("Created requirement REQ-{Number} in project {ProjectId}",
            requirement.Number, requirement.ProjectId);
        return ToDto(requirement);
    }

    public async Task<RequirementDto?> UpdateAsync(long id, UpdateRequirementDto dto)
    {
        var requirement = await _requirements.GetByIdAsync(id);
        if (requirement is null)
        {
            return null;
        }

        requirement.Title = dto.Title.Trim();
        requirement.Body = dto.Body;
        requirement.Status = NormalizeStatus(dto.Status);
        requirement.UpdatedAt = DateTime.UtcNow;

        return ToDto(await _requirements.UpdateAsync(requirement));
    }

    public Task<bool> DeleteAsync(long id) => _requirements.DeleteAsync(id);

    private static string NormalizeStatus(string? status)
        => string.IsNullOrWhiteSpace(status) ? "draft" : status.Trim().ToLowerInvariant();

    internal static RequirementDto ToDto(Requirement r) => new()
    {
        Id = r.Id,
        ProjectId = r.ProjectId,
        Number = r.Number,
        RefCode = $"REQ-{r.Number}",
        Title = r.Title,
        Body = r.Body,
        Status = r.Status,
        CreatedAt = r.CreatedAt,
        UpdatedAt = r.UpdatedAt,
        CreatedByName = r.CreatedByName,
    };
}
