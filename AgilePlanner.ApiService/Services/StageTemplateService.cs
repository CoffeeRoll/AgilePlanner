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

/// <summary>The project's stage library: reusable pipeline stages shared across pipelines.</summary>
public class StageTemplateService(
    IStageTemplateRepository _templates,
    ILogger<StageTemplateService> _logger) : IStageTemplateService
{
    public async Task<long?> GetProjectIdAsync(long id)
        => (await _templates.GetByIdAsync(id))?.ProjectId;

    public async Task<IReadOnlyList<StageTemplateDto>> GetByProjectAsync(long projectId)
        => (await _templates.GetByProjectAsync(projectId)).Select(ToDto).ToList();

    public async Task<StageTemplateDto> AddAsync(CreateStageTemplateDto dto, string createdBy)
    {
        var template = await _templates.AddAsync(new PipelineStageTemplate
        {
            ProjectId = dto.ProjectId,
            Number = await _templates.GetMaxNumberAsync(dto.ProjectId) + 1,
            Name = dto.Name.Trim(),
            StepsJson = dto.StepsJson,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
            CreatedByName = createdBy,
        });

        _logger.LogInformation("Created stage template ST-{Number} in project {ProjectId}",
            template.Number, template.ProjectId);
        return ToDto(template);
    }

    public async Task<StageTemplateDto?> UpdateAsync(long id, UpdateStageTemplateDto dto)
    {
        var template = await _templates.GetByIdAsync(id);
        if (template is null)
        {
            return null;
        }

        template.Name = dto.Name.Trim();
        template.StepsJson = dto.StepsJson;
        template.UpdatedAt = DateTime.UtcNow;

        return ToDto(await _templates.UpdateAsync(template));
    }

    public Task<bool> DeleteAsync(long id) => _templates.DeleteAsync(id);

    private static StageTemplateDto ToDto(PipelineStageTemplate t) => new()
    {
        Id = t.Id,
        ProjectId = t.ProjectId,
        Number = t.Number,
        RefCode = $"ST-{t.Number}",
        Name = t.Name,
        StepsJson = t.StepsJson,
        CreatedAt = t.CreatedAt,
        UpdatedAt = t.UpdatedAt,
        CreatedByName = t.CreatedByName,
    };
}
