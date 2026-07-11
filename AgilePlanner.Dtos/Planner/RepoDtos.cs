namespace AgilePlanner.Dtos.Planner
{
    /// <summary>A repository from a source-control provider plugin (e.g. Gitea).</summary>
    public class RepositoryDto
    {
        /// <summary>Provider key ("gitea") — routes branch calls back to the right plugin.</summary>
        public string Provider { get; set; } = string.Empty;

        public string FullName { get; set; } = string.Empty;
        public string? DefaultBranch { get; set; }
        public string? HtmlUrl { get; set; }

        /// <summary>URL a CI agent would clone (used by the pipeline clone step).</summary>
        public string? CloneUrl { get; set; }
    }

    /// <summary>Create a branch for a task ("create branch" dialog).</summary>
    public class CreateBranchDto
    {
        public long ProjectId { get; set; }
        public string Provider { get; set; } = string.Empty;
        public string Repository { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string FromBranch { get; set; } = string.Empty;

        /// <summary>When set, the new branch is attached to this card as a reference.</summary>
        public long? CardId { get; set; }
    }

    public class CreatedBranchDto
    {
        public string Name { get; set; } = string.Empty;
        public string? Url { get; set; }
    }

    /// <summary>Outcome of triggering a pipeline's linked CI job.</summary>
    public class PipelineRunResultDto
    {
        public bool Started { get; set; }
        public string? Message { get; set; }
        public string? Url { get; set; }
    }
}
