using AgilePlanner.DataAccess.PlannerContext.Entities;

namespace AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

/// <summary>
/// A reusable pipeline stage: a named list of steps kept in the project's stage library.
/// Pipelines insert library stages as linked copies (the link marker lives in the generated
/// Jenkinsfile), and the editor offers explicit two-way sync — pull library updates into a
/// pipeline, or push local edits back to the library.
/// </summary>
public class PipelineStageTemplate : AuditableEntity
{
    public long ProjectId { get; set; }
    public Project Project { get; set; } = default!;

    /// <summary>Per-project sequence number; displayed as "ST-{Number}".</summary>
    public int Number { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>The steps as JSON (same shape the pipeline editor uses:
    /// [{"type":"sh","text":"make build"}, …]); opaque to the server.</summary>
    public string StepsJson { get; set; } = "[]";
}
