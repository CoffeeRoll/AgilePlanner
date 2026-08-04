using System;

namespace AgilePlanner.Dtos.Planner
{
    /// <summary>A reusable pipeline stage from the project's stage library.</summary>
    public class StageTemplateDto
    {
        public long Id { get; set; }
        public long ProjectId { get; set; }
        public int Number { get; set; }

        /// <summary>Display ref, e.g. "ST-2" — also the link marker used in Jenkinsfiles.</summary>
        public string RefCode { get; set; } = string.Empty;

        public string Name { get; set; } = string.Empty;

        /// <summary>Steps as JSON ([{"type":"sh","text":"…"}, …]); opaque to the server.</summary>
        public string StepsJson { get; set; } = "[]";

        /// <summary>Number of pipelines whose Jenkinsfile references this stage (its "// shared:
        /// ST-n" marker). Informational — the link is a copy-with-back-link, not a hard dependency.
        /// Enriched on LIST responses.</summary>
        public int UsedByPipelineCount { get; set; }

        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
        public string CreatedByName { get; set; } = string.Empty;
    }

    public class CreateStageTemplateDto
    {
        public long ProjectId { get; set; }
        public required string Name { get; set; }
        public required string StepsJson { get; set; }
    }

    public class UpdateStageTemplateDto
    {
        public required string Name { get; set; }
        public required string StepsJson { get; set; }
    }
}
