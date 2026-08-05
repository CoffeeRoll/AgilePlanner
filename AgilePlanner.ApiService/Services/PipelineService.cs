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
/// Pipeline definitions (Jenkinsfiles) as first-class project artifacts. They join the
/// reference graph via the "pipeline" provider, linking to the Jenkins job that runs them
/// and the repositories / work items they build.
/// </summary>
public class PipelineService(
    IPipelineRepository _pipelines,
    IResourceRepository _resources,
    ILogger<PipelineService> _logger) : IPipelineService
{
    /// <summary>Starter declarative Jenkinsfile for new pipelines.</summary>
    public const string DefaultDefinition =
        """
        pipeline {
            agent any

            stages {
                stage('Checkout') {
                    steps {
                        checkout scm
                    }
                }
                stage('Build') {
                    steps {
                        echo 'Building...'
                    }
                }
                stage('Test') {
                    steps {
                        echo 'Testing...'
                    }
                }
            }
        }
        """;

    public async Task<long?> GetProjectIdAsync(long id)
        => (await _pipelines.GetByIdAsync(id))?.ProjectId;

    public async Task<PipelineDto?> GetDtoAsync(long id)
    {
        var pipeline = await _pipelines.GetByIdAsync(id);
        return pipeline is null ? null : ToDto(pipeline);
    }

    public async Task<IReadOnlyList<PipelineDto>> GetByProjectAsync(long projectId)
    {
        var pipelines = await _pipelines.GetByProjectAsync(projectId);
        if (pipelines.Count == 0)
        {
            return [];
        }

        // Preferred: each pipeline's OWN provisioned job, matched by its stored job url — every
        // pipeline runs an independent job, so its status is its own. This is unambiguous even
        // when a legacy/shared job is also linked in the references panel.
        var ownUrls = pipelines.Where(p => p.JobUrl != null).Select(p => p.JobUrl!).ToList();
        var ownJobs = ownUrls.Count > 0
            ? await _resources.GetRefsByUrlsAsync(projectId, ownUrls)
            : new Dictionary<string, ResourceRef>();

        // Fallback for pipelines never run through provisioning but with a manually linked job.
        var jobByPipeline = await _resources.GetLinkedJobRefsForPipelinesAsync(
            projectId, pipelines.Select(p => p.Id).ToList());

        return pipelines.Select(p =>
        {
            var dto = ToDto(p);
            ResourceRef? job = p.JobUrl is not null && ownJobs.TryGetValue(p.JobUrl, out var own)
                ? own
                : jobByPipeline.GetValueOrDefault(p.Id);
            if (job is not null)
            {
                dto.LastRunStatus = job.Status;
                dto.LastRunUrl = job.Url ?? p.JobUrl;
                dto.LastRunSyncedAt = job.LastSyncedAt;
            }
            else if (p.JobUrl is not null)
            {
                // Own job provisioned but its status hasn't synced yet — still enable "Open in CI".
                dto.LastRunUrl = p.JobUrl;
            }
            return dto;
        }).ToList();
    }

    public async Task SetJobUrlAsync(long id, string jobUrl)
    {
        var pipeline = await _pipelines.GetByIdAsync(id);
        if (pipeline is null || pipeline.JobUrl == jobUrl)
        {
            return;
        }
        pipeline.JobUrl = jobUrl;
        await _pipelines.UpdateAsync(pipeline);
    }

    public async Task<PipelineDto> AddAsync(CreatePipelineDto dto, string createdBy)
    {
        var pipeline = await _pipelines.AddAsync(new Pipeline
        {
            ProjectId = dto.ProjectId,
            Number = await _pipelines.GetMaxNumberAsync(dto.ProjectId) + 1,
            Name = dto.Name.Trim(),
            Definition = string.IsNullOrWhiteSpace(dto.Definition) ? DefaultDefinition : dto.Definition,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
            CreatedByName = createdBy,
        });

        _logger.LogInformation("Created pipeline PL-{Number} in project {ProjectId}",
            pipeline.Number, pipeline.ProjectId);
        return ToDto(pipeline);
    }

    public async Task<PipelineDto?> UpdateAsync(long id, UpdatePipelineDto dto)
    {
        var pipeline = await _pipelines.GetByIdAsync(id);
        if (pipeline is null)
        {
            return null;
        }

        pipeline.Name = dto.Name.Trim();
        pipeline.Definition = dto.Definition;
        pipeline.UpdatedAt = DateTime.UtcNow;

        return ToDto(await _pipelines.UpdateAsync(pipeline));
    }

    public Task<bool> DeleteAsync(long id) => _pipelines.DeleteAsync(id);

    internal static PipelineDto ToDto(Pipeline p) => new()
    {
        Id = p.Id,
        ProjectId = p.ProjectId,
        Number = p.Number,
        RefCode = $"PL-{p.Number}",
        Name = p.Name,
        Definition = p.Definition,
        CreatedAt = p.CreatedAt,
        UpdatedAt = p.UpdatedAt,
        CreatedByName = p.CreatedByName,
    };
}
