using System;

namespace AgilePlanner.Dtos.Planner
{
    /// <summary>A CI/CD pipeline definition (Jenkinsfile), linked via the reference graph to
    /// the Jenkins job that runs it and the repo/work it builds.</summary>
    public class PipelineDto
    {
        public long Id { get; set; }
        public long ProjectId { get; set; }
        public int Number { get; set; }

        /// <summary>Display ref, e.g. "PL-3".</summary>
        public string RefCode { get; set; } = string.Empty;

        public string Name { get; set; } = string.Empty;
        public string Definition { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
        public string CreatedByName { get; set; } = string.Empty;

        // ---- linked-CI summary (enriched on LIST responses from the linked "job" reference) ----
        // Pipelines run externally, so this is the last-synced status of the CI job the pipeline
        // references (any provider). Null when no job is linked / never synced.

        /// <summary>The linked CI job's last status ("success", "failure", "building", …).</summary>
        public string? LastRunStatus { get; set; }

        /// <summary>The linked CI job's browser URL, for "Open in CI".</summary>
        public string? LastRunUrl { get; set; }

        /// <summary>When that CI status was last synced from the provider.</summary>
        public DateTime? LastRunSyncedAt { get; set; }
    }

    public class CreatePipelineDto
    {
        public long ProjectId { get; set; }
        public required string Name { get; set; }
        public string? Definition { get; set; }
    }

    public class UpdatePipelineDto
    {
        public required string Name { get; set; }
        public string Definition { get; set; } = string.Empty;
    }
}
