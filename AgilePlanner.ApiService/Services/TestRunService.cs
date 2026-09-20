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
/// Manual test executions. A run snapshots its plan's steps at start (so the record survives
/// later plan edits), collects a per-step outcome plus notes as the tester works, and carries
/// an overall status the tester sets when finishing. Runs are reference-graph nodes
/// ("RUN-{n}"), so work items can cite the run that verified them.
/// </summary>
public class TestRunService(
    ITestRunRepository _runs,
    ITestPlanRepository _testPlans,
    ITestPlanService _testPlanService,
    ILogger<TestRunService> _logger) : ITestRunService
{
    /// <summary>
    /// The one status that means "still being worked"; everything else is an outcome.
    /// </summary>
    private const string InProgress = "in-progress";

    public async Task<long?> GetProjectIdAsync(long runId)
        => (await _runs.GetByIdAsync(runId))?.ProjectId;

    public async Task<long?> GetProjectIdForStepAsync(long stepId)
    {
        var step = await _runs.GetStepByIdAsync(stepId);
        return step is null ? null : (await _runs.GetByIdAsync(step.TestRunId))?.ProjectId;
    }

    public async Task<TestRunDto?> GetDtoAsync(long runId)
    {
        var run = await _runs.GetByIdAsync(runId, includeSteps: true);
        return run is null ? null : await ToDtoAsync(run, includeSteps: true);
    }

    public async Task<IReadOnlyList<TestRunDto>> GetByPlanAsync(long testPlanId)
    {
        var dtos = new List<TestRunDto>();
        foreach (var run in await _runs.GetByPlanAsync(testPlanId))
        {
            dtos.Add(await ToDtoAsync(run, includeSteps: false));
        }
        return dtos;
    }

    public async Task<IReadOnlyList<TestRunDto>> GetByProjectAsync(long projectId)
    {
        var dtos = new List<TestRunDto>();
        foreach (var run in await _runs.GetByProjectAsync(projectId))
        {
            dtos.Add(await ToDtoAsync(run, includeSteps: false));
        }
        return dtos;
    }

    public async Task<TestRunDto?> StartAsync(long testPlanId, string createdBy)
    {
        var plan = await _testPlans.GetByIdAsync(testPlanId);
        if (plan is null)
        {
            return null;
        }
        // Reference entries are expanded to their set's CURRENT steps here, so the run
        // captures whatever the shared workflow says at start time.
        var steps = await _testPlanService.GetEffectiveStepsAsync(testPlanId);

        var run = await _runs.AddAsync(new TestRun
        {
            TestPlanId = testPlanId,
            ProjectId = plan.ProjectId,
            Number = await _runs.GetMaxNumberAsync(plan.ProjectId) + 1,
            Status = InProgress,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
            CreatedByName = createdBy,
            Steps = steps.Select((s, i) => new TestRunStep
            {
                Position = i,
                Description = s.Description,
                ExpectedResult = s.ExpectedResult,
                ImageDataUrl = s.ImageDataUrl,
                Status = "pending",
            }).ToList(),
        });

        _logger.LogInformation("Started test run RUN-{Number} of plan TST-{Plan} in project {ProjectId}",
            run.Number, plan.Number, plan.ProjectId);
        return await GetDtoAsync(run.Id);
    }

    public async Task<bool> IsCompletedAsync(long runId)
        => await _runs.GetByIdAsync(runId) is { } run && run.Status != InProgress;

    public async Task<bool> IsStepRunCompletedAsync(long stepId)
    {
        var step = await _runs.GetStepByIdAsync(stepId);
        return step is not null && await IsCompletedAsync(step.TestRunId);
    }

    public async Task<TestRunDto?> UpdateAsync(long runId, UpdateTestRunDto dto)
    {
        var run = await _runs.GetByIdAsync(runId);
        if (run is null)
        {
            return null;
        }

        run.Status = string.IsNullOrWhiteSpace(dto.Status) ? run.Status : dto.Status.Trim().ToLowerInvariant();
        run.Notes = dto.Notes;
        // Reopening clears the completion stamp so a live run never claims a finish time;
        // finishing again stamps it fresh.
        run.CompletedAt = run.Status == InProgress ? null : run.CompletedAt ?? DateTime.UtcNow;
        run.UpdatedAt = DateTime.UtcNow;

        await _runs.UpdateAsync(run);
        return await GetDtoAsync(runId);
    }

    public async Task<TestRunStepDto?> UpdateStepAsync(long stepId, UpdateTestRunStepDto dto)
    {
        var step = await _runs.GetStepByIdAsync(stepId);
        if (step is null)
        {
            return null;
        }
        step.Status = string.IsNullOrWhiteSpace(dto.Status) ? step.Status : dto.Status.Trim().ToLowerInvariant();
        step.Notes = dto.Notes;
        await _runs.UpdateStepAsync(step);
        return ToStepDto(step);
    }

    public Task<bool> DeleteAsync(long runId) => _runs.DeleteAsync(runId);

    private async Task<TestRunDto> ToDtoAsync(TestRun run, bool includeSteps)
    {
        // The plan may have been (soft-)deleted since; the run remains meaningful.
        var plan = await _testPlans.GetByIdAsync(run.TestPlanId);
        return new TestRunDto
        {
            Id = run.Id,
            TestPlanId = run.TestPlanId,
            ProjectId = run.ProjectId,
            Number = run.Number,
            RefCode = $"RUN-{run.Number}",
            PlanRefCode = plan is null ? "" : $"TST-{plan.Number}",
            PlanTitle = plan?.Title ?? "(deleted test plan)",
            Status = run.Status,
            StartedAt = run.CreatedAt,
            CompletedAt = run.CompletedAt,
            Notes = run.Notes,
            CreatedByName = run.CreatedByName,
            Steps = includeSteps
                ? run.Steps.OrderBy(s => s.Position).Select(ToStepDto).ToList()
                : null,
        };
    }

    private static TestRunStepDto ToStepDto(TestRunStep s) => new()
    {
        Id = s.Id,
        Position = s.Position,
        Description = s.Description,
        ExpectedResult = s.ExpectedResult,
        ImageDataUrl = s.ImageDataUrl,
        Status = s.Status,
        Notes = s.Notes,
    };
}
