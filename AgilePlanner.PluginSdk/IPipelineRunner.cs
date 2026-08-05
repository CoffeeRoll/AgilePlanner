using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.PluginSdk;

/// <summary>Who is triggering a run. All services share the same SSO (Keycloak), so a
/// runner can forward the caller's bearer token and the CI service — when configured
/// against the same realm — records the run as that user rather than a service account.</summary>
public sealed class PipelineRunContext
{
    /// <summary>The triggering user's name (for attribution in messages/causes).</summary>
    public string? UserName { get; init; }

    /// <summary>The caller's SSO access token, verbatim from the API request. Null when
    /// unavailable; runners must degrade to their own credentials.</summary>
    public string? UserAccessToken { get; init; }

    /// <summary>The pipeline definition to run (e.g. the Jenkinsfile text). Runners sync it
    /// onto the CI job before triggering when the service supports that, so the stages the
    /// user edited are what actually executes. Null = trigger the job as-is.</summary>
    public string? Definition { get; init; }

    // ---- pipeline identity, for provisioning the pipeline's OWN CI job (see ProvisionAndRunAsync) ----

    /// <summary>The owning project's id — used to derive a stable per-project CI folder/path.</summary>
    public long ProjectId { get; init; }

    /// <summary>The pipeline's per-project number (its "PL-{n}" ref) — used to derive a stable
    /// per-pipeline job name that survives renames.</summary>
    public int PipelineNumber { get; init; }
}

/// <summary>Outcome of asking a CI service to start a run.</summary>
public sealed class PipelineRunResult
{
    public bool Started { get; init; }

    /// <summary>Human-readable outcome ("Build queued", "Jenkins rejected the request…").</summary>
    public string? Message { get; init; }

    /// <summary>Browser URL to watch the run/queue item, when known.</summary>
    public string? Url { get; init; }
}

/// <summary>
/// Optional plugin capability: triggering CI runs. The host finds a pipeline's linked CI job
/// reference (e.g. a Jenkins job attached in its references panel) and hands its URL to the
/// runner whose Key matches the reference's provider.
/// </summary>
public interface IPipelineRunner
{
    /// <summary>Stable key, conventionally matching the plugin's resource provider ("jenkins").</summary>
    string Key { get; }

    string DisplayName { get; }

    /// <summary>Whether this runner can trigger the job at the given browser URL.</summary>
    bool CanRun(string jobUrl);

    /// <summary>Starts a run of the job, preferring the triggering user's identity from
    /// <paramref name="context"/> when the service accepts it. Always returns a result
    /// (Started=false with a message on failure) — never throw.</summary>
    Task<PipelineRunResult> TriggerAsync(string jobUrl, PipelineRunContext context, CancellationToken ct);

    /// <summary>Ensures the pipeline has its OWN CI job (derived from the identity in
    /// <paramref name="context"/>), creating it if missing, syncing the definition onto it,
    /// then triggering it. Gives every pipeline an independent run history in the CI service.
    /// Returns the job's browser URL in <see cref="PipelineRunResult.Url"/> so the host can
    /// remember it and read that job's status per-pipeline. Always returns a result
    /// (Started=false with a message on failure) — never throw.</summary>
    Task<PipelineRunResult> ProvisionAndRunAsync(PipelineRunContext context, CancellationToken ct);
}
