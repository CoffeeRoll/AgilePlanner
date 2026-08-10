using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services;

/// <summary>
/// Test plan documents: HOW the project's work is verified, as first-class artifacts. They
/// join the reference graph via the "testplan" provider, linking to the requirements they
/// verify and the work items / pull requests they exercise.
/// </summary>
public class TestPlanService(
    ITestPlanRepository _testPlans,
    ITestStepTemplateRepository _stepTemplates,
    ITestRunRepository _runs,
    ILogger<TestPlanService> _logger) : ITestPlanService
{
    private static readonly JsonSerializerOptions _json = new() { PropertyNameCaseInsensitive = true };

    /// <summary>The content shape stored inside a reusable set's StepsJson.</summary>
    private sealed record SetStepContent(string? Description, string? ExpectedResult, string? Notes, string? ImageDataUrl);

    public async Task<long?> GetProjectIdAsync(long id)
        => (await _testPlans.GetByIdAsync(id))?.ProjectId;

    public async Task<TestPlanDto?> GetDtoAsync(long id)
    {
        var plan = await _testPlans.GetByIdAsync(id);
        if (plan is null)
        {
            return null;
        }
        var dto = ToDto(plan);
        // Steps ride on single-plan GETs only - they carry images and would bloat lists.
        dto.Steps = (await _testPlans.GetStepsAsync(id)).Select(ToStepDto).ToList();
        return dto;
    }

    /// <summary>The plan's steps flattened for execution: inline steps as-is, reference
    /// entries expanded into their set's CURRENT steps (so a set edit reaches every run started
    /// afterwards). Deleted sets are skipped. Used by the run snapshot.</summary>
    public async Task<IReadOnlyList<TestPlanStepDto>> GetEffectiveStepsAsync(long planId)
    {
        var result = new List<TestPlanStepDto>();
        foreach (var step in await _testPlans.GetStepsAsync(planId))
        {
            if (step.TestStepTemplateId is not long templateId)
            {
                result.Add(ToStepDto(step));
                continue;
            }
            var template = await _stepTemplates.GetByIdAsync(templateId);
            if (template is null)
            {
                continue; // the set was deleted - nothing to run for this entry
            }
            foreach (var c in ParseSet(template.StepsJson))
            {
                result.Add(new TestPlanStepDto
                {
                    Description = c.Description ?? string.Empty,
                    ExpectedResult = c.ExpectedResult ?? string.Empty,
                    Notes = c.Notes,
                    ImageDataUrl = c.ImageDataUrl,
                });
            }
        }
        return result;
    }

    private static IReadOnlyList<SetStepContent> ParseSet(string stepsJson)
    {
        try
        {
            return JsonSerializer.Deserialize<List<SetStepContent>>(stepsJson, _json) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>Replaces the plan's ordered step list (the editor saves it whole).</summary>
    public async Task<IReadOnlyList<TestPlanStepDto>> SaveStepsAsync(long id, SaveTestPlanStepsDto dto)
    {
        var desired = dto.Steps.Select(s => s.TestStepTemplateId is long templateId
            ? new TestPlanStep { Id = s.Id ?? 0, TestStepTemplateId = templateId }
            : new TestPlanStep
            {
                Id = s.Id ?? 0,
                Description = s.Description.Trim(),
                ExpectedResult = s.ExpectedResult.Trim(),
                Notes = string.IsNullOrWhiteSpace(s.Notes) ? null : s.Notes,
                ImageDataUrl = string.IsNullOrWhiteSpace(s.ImageDataUrl) ? null : s.ImageDataUrl,
            }).ToList();
        var saved = await _testPlans.ReplaceStepsAsync(id, desired);

        var plan = await _testPlans.GetByIdAsync(id);
        if (plan is not null)
        {
            plan.UpdatedAt = DateTime.UtcNow;
            await _testPlans.UpdateAsync(plan);
        }
        return saved.Select(ToStepDto).ToList();
    }

    public async Task<IReadOnlyList<TestPlanDto>> GetByProjectAsync(long projectId)
    {
        var plans = await _testPlans.GetByProjectAsync(projectId);
        if (plans.Count == 0)
        {
            return [];
        }

        // Effective step counts: an inline step counts 1; a reference entry counts its set's
        // current size (a deleted set contributes 0). One steps query + one templates query.
        var stepRefs = await _testPlans.GetStepRefsForPlansAsync(plans.Select(p => p.Id).ToList());
        var setSize = (await _stepTemplates.GetByProjectAsync(projectId))
            .ToDictionary(t => t.Id, t => ParseSet(t.StepsJson).Count);
        var stepCount = stepRefs
            .GroupBy(s => s.TestPlanId)
            .ToDictionary(
                g => g.Key,
                g => g.Sum(s => s.TestStepTemplateId is long tid ? setSize.GetValueOrDefault(tid) : 1));

        // Last run + run count per plan (GetByProjectAsync returns runs newest-first).
        var runsByPlan = (await _runs.GetByProjectAsync(projectId))
            .GroupBy(r => r.TestPlanId)
            .ToDictionary(g => g.Key, g => g.ToList());

        return plans.Select(p =>
        {
            var dto = ToDto(p);
            dto.StepCount = stepCount.GetValueOrDefault(p.Id);
            if (runsByPlan.TryGetValue(p.Id, out var planRuns))
            {
                dto.RunCount = planRuns.Count;
                dto.LastRunStatus = planRuns[0].Status;
                dto.LastRunAt = planRuns[0].CreatedAt;
            }
            return dto;
        }).ToList();
    }

    public async Task<TestPlanDto> AddAsync(CreateTestPlanDto dto, string createdBy)
    {
        var plan = await _testPlans.AddAsync(new TestPlan
        {
            ProjectId = dto.ProjectId,
            Number = await _testPlans.GetMaxNumberAsync(dto.ProjectId) + 1,
            Title = dto.Title.Trim(),
            Body = dto.Body ?? string.Empty,
            Status = NormalizeStatus(dto.Status),
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
            CreatedByName = createdBy,
        });

        _logger.LogInformation("Created test plan TST-{Number} in project {ProjectId}",
            plan.Number, plan.ProjectId);
        return ToDto(plan);
    }

    public async Task<TestPlanDto?> UpdateAsync(long id, UpdateTestPlanDto dto)
    {
        var plan = await _testPlans.GetByIdAsync(id);
        if (plan is null)
        {
            return null;
        }

        plan.Title = dto.Title.Trim();
        plan.Body = dto.Body;
        plan.Status = NormalizeStatus(dto.Status);
        plan.UpdatedAt = DateTime.UtcNow;

        return ToDto(await _testPlans.UpdateAsync(plan));
    }

    public Task<bool> DeleteAsync(long id) => _testPlans.DeleteAsync(id);

    private static string NormalizeStatus(string? status)
        => string.IsNullOrWhiteSpace(status) ? "draft" : status.Trim().ToLowerInvariant();

    private static TestPlanStepDto ToStepDto(TestPlanStep s) => new()
    {
        Id = s.Id,
        Position = s.Position,
        Description = s.Description,
        ExpectedResult = s.ExpectedResult,
        Notes = s.Notes,
        ImageDataUrl = s.ImageDataUrl,
        TestStepTemplateId = s.TestStepTemplateId,
    };

    internal static TestPlanDto ToDto(TestPlan t) => new()
    {
        Id = t.Id,
        ProjectId = t.ProjectId,
        Number = t.Number,
        RefCode = $"TST-{t.Number}",
        Title = t.Title,
        Body = t.Body,
        Status = t.Status,
        CreatedAt = t.CreatedAt,
        UpdatedAt = t.UpdatedAt,
        CreatedByName = t.CreatedByName,
    };
}
