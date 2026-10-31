using AgilePlanner.ApiService.Errors;
using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.ApiService.Repositories.Search;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.Dtos.Planner;
using AutoMapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using AgilePlanner.ApiService.Resources;
using Microsoft.AspNetCore.RateLimiting;

namespace AgilePlanner.ApiService.Controllers;

/// <summary>
/// Getting a project's work items out as a file, and back in (Specs/ImportExport.md).
/// </summary>
/// <remarks>
/// The two halves are deliberately asymmetric in permission and in shape. Export needs project
/// READ - it is the data the caller can already see, in a file - and is a plain download. Import
/// needs project EDIT, because it creates work items, and is a preview-then-confirm pair: nothing
/// is written until somebody has seen what will happen, exactly as a plugin install works here.
/// </remarks>
[ApiController]
[Authorize]
[Route("api/v1/projects/{projectId:long}/tasks")]
public class TaskTransferController(
    ITaskExportService _export,
    ITaskImportService _import,
    IProjectMemberService _members,
    ICardSearchService _search,
    IMapper _mapper) : PlannerControllerBase
{
    /// <summary>
    /// The file is meant to be read before it is trusted, so it is indented rather than
    /// packed: a diff of an edited export should show the lines that changed.
    /// </summary>
    private static readonly JsonSerializerOptions FileFormat =
        new(JsonSerializerDefaults.Web) { WriteIndented = true };

    /// <summary>
    /// How many items a scope would export, and whether an import would accept that many.
    /// </summary>
    /// <remarks>
    /// The export dialog asks this first so it can say "23 items" on the button. For a search that
    /// matters more than it looks: the results page is paged, and the count here is of everything
    /// the query matches, not of what happens to be on screen.
    /// </remarks>
    [HttpGet("export/count")]
    public async Task<IActionResult> Count(
        long projectId,
        [FromQuery] string? scope,
        [FromQuery] long? sprintId,
        [FromQuery] long? epicId,
        [FromQuery] string? search,
        [FromQuery] long? type,
        [FromQuery] string? state,
        [FromQuery] Guid? assignedUserId,
        [FromQuery] string? tag,
        [FromQuery] string? sort,
        [FromQuery] string? order,
        [FromQuery] string? q,
        [FromQuery] string? timeZone)
    {
        if (!await _members.CanAccessAsync(projectId, User))
        {
            return Forbid();
        }
        return Ok(await _export.CountAsync(await ScopeAsync(
            projectId, scope, sprintId, epicId, search, type, state, assignedUserId, tag, sort, order, q, timeZone)));
    }

    /// <summary>
    /// The export itself, as a downloadable file.
    /// </summary>
    [HttpGet("export")]
    public async Task<IActionResult> Export(
        long projectId,
        [FromQuery] string? scope,
        [FromQuery] long? sprintId,
        [FromQuery] long? epicId,
        [FromQuery] string? search,
        [FromQuery] long? type,
        [FromQuery] string? state,
        [FromQuery] Guid? assignedUserId,
        [FromQuery] string? tag,
        [FromQuery] string? sort,
        [FromQuery] string? order,
        [FromQuery] string? q,
        [FromQuery] string? timeZone,
        [FromQuery] TaskExportOptionsDto options)
    {
        if (!await _members.CanAccessAsync(projectId, User))
        {
            return Forbid();
        }

        var document = await _export.ExportAsync(
            await ScopeAsync(projectId, scope, sprintId, epicId, search, type, state, assignedUserId, tag, sort, order, q, timeZone),
            options);

        var key = (document.ExportedFrom?.ProjectKey ?? "project").ToLowerInvariant();
        var name = $"agileplanner-{key}-tasks-{DateTime.UtcNow:yyyy-MM-dd}.json";
        return File(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(document, FileFormat)),
            "application/json", name);
    }

    /// <summary>
    /// What a file would do to this project. Writes nothing.
    /// </summary>
    /// <remarks>
    /// EDIT rights, not read: a preview resolves the file against everything in the project -
    /// members, sprints, titles - and reporting that back to someone who could not import anyway
    /// would make this a way to read a project's shape sideways.
    /// </remarks>
    // Size-capped and rate-limited: both read a whole export document into memory before
    // the 1,000-item cap can even be counted (Specs/CodeQualityReview.md A4).
    [RequestSizeLimit(RateLimiting.ImportBodyLimitBytes)]
    [EnableRateLimiting(RateLimiting.ImportPolicy)]
    [HttpPost("import/preview")]
    public async Task<IActionResult> Preview(long projectId, [FromBody] ImportRequestDto request)
    {
        if (!await _members.CanEditAsync(projectId, User))
        {
            return Forbid();
        }
        if (request?.Document is null)
        {
            return Invalid(TransferErrors.NotAnExport());
        }
        return Ok(await _import.PreviewAsync(projectId, request.Document, request.Decisions ?? new()));
    }

    /// <summary>
    /// Applies it.
    /// </summary>
    // Size-capped and rate-limited: both read a whole export document into memory before
    // the 1,000-item cap can even be counted (Specs/CodeQualityReview.md A4).
    [RequestSizeLimit(RateLimiting.ImportBodyLimitBytes)]
    [EnableRateLimiting(RateLimiting.ImportPolicy)]
    [HttpPost("import")]
    public async Task<IActionResult> Import(long projectId, [FromBody] ImportRequestDto request)
    {
        if (!await _members.CanEditAsync(projectId, User))
        {
            return Forbid();
        }
        if (request?.Document is null)
        {
            return Invalid(TransferErrors.NotAnExport());
        }

        return Ok(await _import.ImportAsync(
            projectId, request.Document, request.Decisions ?? new(), CurrentUser));
    }

    /// <summary>
    /// The set of work to export, from the query string.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The parameters above are FLAT - a scalar per filter - rather than one class bound with
    /// <c>[FromQuery]</c>, and that is load-bearing. MVC binds a complex parameter using the
    /// PARAMETER NAME as a prefix whenever the query contains a matching key, so a parameter named
    /// <c>scope</c> alongside a <c>?scope=backlog</c> key made the binder look for <c>scope.Scope</c>
    /// and <c>scope.EpicId</c>, find neither, and hand the action an empty request. Every bucket
    /// export silently became a whole-project export, while the options object - which shares no
    /// name with any key - bound correctly and made the file look deliberate.
    /// </para>
    /// <para>
    /// A search arrives as <c>q</c>, the search text the search page runs at POST cards/search, read
    /// the same way and in the caller's <c>timeZone</c>. The flat filters (<c>search</c>,
    /// <c>type</c>, ...) are the ones GET cards/query takes, for a caller that still sends those.
    /// Neither carries paging: an export covers every match, so an offset would be meaningless and
    /// a limit would silently truncate.
    /// </para>
    /// </remarks>
    private async Task<TaskExportScope> ScopeAsync(
        long projectId,
        string? scope,
        long? sprintId,
        long? epicId,
        string? search,
        long? type,
        string? state,
        Guid? assignedUserId,
        string? tag,
        string? sort,
        string? order,
        string? q,
        string? timeZone)
    {
        var kind = scope?.ToLowerInvariant() switch
        {
            "backlog" => TaskExportScopeKind.Backlog,
            "sprint" => TaskExportScopeKind.Sprint,
            "epic" => TaskExportScopeKind.Epic,
            "search" => TaskExportScopeKind.Query,
            _ => TaskExportScopeKind.Project,
        };

        return new TaskExportScope
        {
            ProjectId = projectId,
            Kind = kind,
            SprintId = sprintId,
            EpicId = epicId,
            // Scoped to the one project the caller was authorized against, whatever the query says.
            Search = kind != TaskExportScopeKind.Query ? null
                : q is not null ? await _search.PrepareAsync(q, timeZone, await _members.ResolveUserIdAsync(User), [projectId])
                : _mapper.Map<CardSearch>(new CardQuery
                {
                    ProjectIds = [projectId],
                    Term = search,
                    TypeId = type,
                    State = state,
                    AssignedUserId = assignedUserId,
                    Tag = tag,
                    Sort = sort,
                    Descending = !string.Equals(order, "asc", StringComparison.OrdinalIgnoreCase),
                }),
        };
    }
}
