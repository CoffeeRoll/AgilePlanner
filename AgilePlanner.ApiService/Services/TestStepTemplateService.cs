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

/// <summary>The project's test-step library: reusable step sets (common workflows) shared
/// across test plans.</summary>
public class TestStepTemplateService(
    ITestStepTemplateRepository _templates,
    ITestPlanRepository _testPlans,
    ILogger<TestStepTemplateService> _logger) : ITestStepTemplateService
{
    public async Task<long?> GetProjectIdAsync(long id)
        => (await _templates.GetByIdAsync(id))?.ProjectId;

    public async Task<IReadOnlyList<TestStepTemplateDto>> GetByProjectAsync(long projectId)
    {
        // Enrich each set with its blast radius: how many plans live-reference it.
        var usage = await _testPlans.GetTemplateReferenceCountsAsync(projectId);
        return (await _templates.GetByProjectAsync(projectId))
            .Select(t =>
            {
                var dto = ToDto(t);
                dto.UsedByPlanCount = usage.GetValueOrDefault(t.Id);
                return dto;
            })
            .ToList();
    }

    public async Task<TestStepTemplateDto> AddAsync(CreateTestStepTemplateDto dto, string createdBy)
    {
        var template = await _templates.AddAsync(new TestStepTemplate
        {
            ProjectId = dto.ProjectId,
            Number = await _templates.GetMaxNumberAsync(dto.ProjectId) + 1,
            Name = dto.Name.Trim(),
            StepsJson = dto.StepsJson,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
            CreatedByName = createdBy,
        });

        _logger.LogInformation("Created test step set SET-{Number} in project {ProjectId}",
            template.Number, template.ProjectId);
        return ToDto(template);
    }

    public async Task<TestStepTemplateDto?> UpdateAsync(long id, UpdateTestStepTemplateDto dto)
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

    private static TestStepTemplateDto ToDto(TestStepTemplate t) => new()
    {
        Id = t.Id,
        ProjectId = t.ProjectId,
        Number = t.Number,
        RefCode = $"SET-{t.Number}",
        Name = t.Name,
        StepsJson = t.StepsJson,
        CreatedAt = t.CreatedAt,
        UpdatedAt = t.UpdatedAt,
        CreatedByName = t.CreatedByName,
    };
}
