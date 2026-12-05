using AgilePlanner.ApiService.Errors;
using AgilePlanner.ApiService.Services;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.Dtos.Planner;
using AgilePlanner.Dtos.Search;
using AgilePlanner.PluginSdk;
using AutoMapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CardTypeKind = AgilePlanner.DataAccess.PlannerContext.Entities.Planner.CardTypeKind;

namespace AgilePlanner.ApiService.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/cards")]
public class CardsController(
    ICardService svc,
    IBoardService boards,
    ISprintService sprints,
    IProjectMemberService members,
    IMapper mapper) : PlannerControllerBase
{

    private Task<bool> CanAccessProject(long projectId) => members.CanAccessAsync(projectId, User);

    // Mutations require edit rights (Observers are read-only).
    private Task<bool> CanEditProject(long projectId) => members.CanEditAsync(projectId, User);

    private async Task<bool> CanEditCard(long cardId)
    {
        var projectId = await svc.GetProjectIdAsync(cardId);
        return projectId is not null && await CanEditProject(projectId.Value);
    }

    /// <summary>
    /// Program-level planning rights on someone else's card: editors of an ANCESTOR
    /// PROGRAM may schedule containers and markers and give them parents in the program - not
    /// touch the work itself.
    /// </summary>
    private async Task<bool> CanPlanCardViaProgram(long cardId)
    {
        var card = await svc.GetProjectAndKindAsync(cardId);
        var planned = card is { Kind: CardTypeKind.Container or CardTypeKind.Marker };
        return planned && await members.CanPlanViaProgramAsync(card!.Value.ProjectId, User);
    }

    // Plugin-contributed card fields for this project (see ICardFieldContributor). The card
    // editor renders these generically; values round-trip via UpdateCardDto.PluginFields.
    [HttpGet("fields")]
    public async Task<IActionResult> GetFields(
        [FromQuery] long projectId,
        [FromServices] IEnumerable<ICardFieldContributor> contributors,
        [FromServices] Resources.PluginGate gate)
    {
        if (!await CanAccessProject(projectId))
        {
            return Forbid();
        }
        var result = contributors
            .Where(c => gate.IsEnabledForProject(c, projectId))
            .Select(c => mapper.Map<ICardFieldContributor, CardFieldContributorDto>(c))
            .Where(c => c.Fields.Count > 0)
            .ToList();
        return Ok(result);
    }

    /// <summary>
    /// The project's container cards (epics and any custom container type) with their contents
    /// rolled up, plus the work that belongs to no container. Backs the Epics browse page, so it
    /// need not download every card in the project to derive the same thing client-side.
    /// </summary>
    [HttpGet("epics")]
    public async Task<IActionResult> GetEpics([FromQuery] long projectId)
    {
        if (!await CanAccessProject(projectId))
        {
            return Forbid();
        }
        return Ok(await svc.GetEpicsAsync(projectId));
    }

    /// <summary>
    /// The work inside one epic. Omit <paramref name="epicId"/> for the "no epic" bucket - work
    /// belonging to no container, which is where things go missing - or give
    /// <paramref name="levelId"/> instead for the work in no container on that level.
    /// </summary>
    [HttpGet("epics/items")]
    public async Task<IActionResult> GetEpicItems([FromQuery] long projectId, [FromQuery] long? epicId, [FromQuery] long? levelId)
    {
        if (!await CanAccessProject(projectId))
        {
            return Forbid();
        }
        if (epicId is null && levelId is long level)
        {
            return Ok(await svc.GetOutsideLevelAsync(projectId, level));
        }
        return Ok(await svc.GetEpicItemsAsync(projectId, epicId));
    }

    [HttpGet]
    public async Task<IActionResult> GetAll(
        [FromQuery] long? boardId,
        [FromQuery] long? sprintId,
        [FromQuery] long? backlogProjectId,
        [FromQuery] long? projectId,
        [FromQuery] string? search,
        [FromQuery] int? type,
        [FromQuery] int? limit,
        [FromQuery] bool assignedToMe = false)
    {
        // Each of these names a different listing, and the request gets exactly one. Which one
        // used to depend on the order of the checks below, so a request naming two was answered
        // with one of them and gave no sign the other was ignored.
        var named = new[]
        {
            projectId.HasValue || search is not null,
            assignedToMe,
            sprintId.HasValue,
            backlogProjectId.HasValue,
            boardId.HasValue,
        }.Count(n => n);
        if (named > 1)
        {
            return Invalid(CardErrors.OneScope());
        }

        if (projectId.HasValue)
        {
            if (!await CanAccessProject(projectId.Value))
            {
                return Forbid();
            }
            // Typeahead for dropdowns: filtered and capped server-side instead of shipping
            // the project's entire card set to the client.
            if (search is not null)
            {
                return Ok(await svc.SearchAsync(
                    projectId.Value,
                    search,
                    type,
                    limit ?? 20));
            }
            return Ok(await svc.GetByProjectAsync(projectId.Value));
        }
        // No projectId + search = cross-project typeahead (for dependency links between
        // projects): searches only the projects the caller can access.
        if (search is not null)
        {
            var searcherId = await members.ResolveUserIdAsync(User);
            if (searcherId is null)
            {
                return Ok(Array.Empty<CardDto>());
            }
            var accessibleIds = await members.AccessibleProjectIdsAsync(searcherId.Value);
            return Ok(await svc.SearchAcrossAsync(
                accessibleIds.ToList(),
                search,
                type,
                limit ?? 20));
        }
        if (assignedToMe)
        {
            var userId = await members.ResolveUserIdAsync(User);
            if (userId is null)
            {
                return Ok(Array.Empty<CardDto>());
            }
            var projectIds = await members.AccessibleProjectIdsAsync(userId.Value);
            return Ok(await svc.GetAssignedToAsync(userId.Value, projectIds.ToList()));
        }
        if (sprintId.HasValue)
        {
            var sprint = await sprints.GetDtoAsync(sprintId.Value);
            if (sprint is null || !await CanAccessProject(sprint.ProjectId))
            {
                return Forbid();
            }

            return Ok(await svc.GetBySprintAsync(sprintId.Value));
        }
        if (backlogProjectId.HasValue)
        {
            if (!await CanAccessProject(backlogProjectId.Value))
            {
                return Forbid();
            }

            return Ok(await svc.GetBacklogAsync(backlogProjectId.Value));
        }
        if (boardId.HasValue)
        {
            var board = await boards.GetDtoAsync(boardId.Value);
            if (board is null || !await CanAccessProject(board.ProjectId))
            {
                return Forbid();
            }

            return Ok(await svc.GetByBoardAsync(boardId.Value));
        }
        // Never the whole table: an unscoped listing would expose members-only projects'
        // cards to any signed-in user (visibility is enforced per scope above).
        return Invalid(CardErrors.ScopeRequired());
    }

    // Advanced search (the /search page): filters + sort + paging, scoped to one accessible
    // project or to everything the caller can access.
    [HttpGet("query")]
    public async Task<IActionResult> Query(
        [FromQuery] long? projectId,
        [FromQuery] string? search,
        [FromQuery] int? type,
        [FromQuery] string? state,
        [FromQuery] Guid? assignedUserId,
        [FromQuery] string? tag,
        [FromQuery] string? sort,
        [FromQuery] string? order,
        [FromQuery] int? offset,
        [FromQuery] int? limit)
    {
        IReadOnlyCollection<long> projectIds;
        if (projectId.HasValue)
        {
            if (!await CanAccessProject(projectId.Value))
            {
                return Forbid();
            }
            projectIds = [projectId.Value];
        }
        else
        {
            var userId = await members.ResolveUserIdAsync(User);
            if (userId is null)
            {
                return Ok(new QueryCardsResultDto());
            }
            projectIds = await members.AccessibleProjectIdsAsync(userId.Value);
        }

        var result = await svc.QueryAsync(new Repositories.Interfaces.CardQuery
        {
            ProjectIds = projectIds,
            Term = search,
            TypeId = type,
            State = state,
            AssignedUserId = assignedUserId,
            Tag = tag,
            Sort = sort,
            Descending = !string.Equals(order, "asc", StringComparison.OrdinalIgnoreCase),
            Offset = Math.Max(offset ?? 0, 0),
            Limit = Math.Clamp(limit ?? 50, 1, 100),
        });
        return Ok(result);
    }

    /// <summary>
    /// Searches work items with the search syntax or a filter (Specs/AdvancedSearch.md).
    /// </summary>
    /// <remarks>
    /// One project the caller can read, or every one they can. The scope is settled here, before
    /// the search is read, so nothing in it can widen what is looked up or returned. A search that
    /// does not read, or names something that is not there, is refused with a code saying where.
    /// </remarks>
    [HttpPost("search")]
    public async Task<IActionResult> Search(
        [FromBody] CardSearchRequestDto request, [FromServices] ICardSearchService search)
    {
        var userId = await members.ResolveUserIdAsync(User);
        IReadOnlyCollection<long> projectIds;
        if (request.ProjectId is long projectId)
        {
            if (!await CanAccessProject(projectId))
            {
                return Forbid();
            }
            projectIds = [projectId];
        }
        else
        {
            projectIds = userId is null ? [] : await members.AccessibleProjectIdsAsync(userId.Value);
        }
        return Ok(await search.SearchAsync(request, userId, projectIds));
    }

    [HttpGet("{id:long}")]
    public async Task<IActionResult> Get(long id)
    {
        var dto = await svc.GetDtoAsync(id);
        if (dto is null)
        {
            return NotFound();
        }

        if (!await CanAccessProject(dto.ProjectId))
        {
            return Forbid();
        }

        return Ok(dto);
    }

    // Human-readable ref lookup backing the /cards/LAND-1 URLs; same gate as Get.
    [HttpGet("by-ref/{cardRef}")]
    public async Task<IActionResult> GetByRef(string cardRef)
    {
        var dash = cardRef.LastIndexOf('-');
        if (dash <= 0 || !int.TryParse(cardRef[(dash + 1)..], out var number))
        {
            return NotFound();
        }

        var dto = await svc.GetDtoByRefAsync(cardRef[..dash], number);
        if (dto is null)
        {
            return NotFound();
        }

        if (!await CanAccessProject(dto.ProjectId))
        {
            return Forbid();
        }

        return Ok(dto);
    }

    [HttpPost]
    public async Task<IActionResult> Create(CreateCardDto c)
    {
        if (!await CanEditProject(c.ProjectId))
        {
            return Forbid();
        }

        var created = await svc.AddAsync(c, CurrentUser);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpPut("{id:long}")]
    public async Task<IActionResult> Update(long id, UpdateCardDto dto)
    {
        if (!await CanEditCard(id))
        {
            return Forbid();
        }

        var updated = await svc.UpdateAsync(id, dto);
        return updated is null ? NotFound() : Ok(updated);
    }

    [HttpPut("{id:long}/move")]
    public async Task<IActionResult> Move(long id, MoveCardDto move)
    {
        if (!await CanEditCard(id))
        {
            return Forbid();
        }

        var moved = await svc.MoveAsync(id, move);
        return moved is null ? NotFound() : Ok(moved);
    }

    // List drag on the backlog/epics pages: repositions the card in the project ordering.
    [HttpPut("{id:long}/reorder")]
    public async Task<IActionResult> Reorder(long id, ReorderCardDto dto)
    {
        if (!await CanEditCard(id))
        {
            return Forbid();
        }

        var updated = await svc.ReorderAsync(id, dto);
        return updated is null ? NotFound() : Ok(updated);
    }

    // Planning-board drag: changes only the card's sprint, preserving points/assignee/etc.
    [HttpPut("{id:long}/sprint")]
    public async Task<IActionResult> AssignSprint(long id, AssignCardSprintDto dto)
    {
        if (!await CanEditCard(id))
        {
            return Forbid();
        }

        var updated = await svc.AssignToSprintAsync(id, dto.SprintId);
        return updated is null ? NotFound() : Ok(updated);
    }

    // Board context menu: changes only the flag/blocked markers.
    [HttpPut("{id:long}/flags")]
    public async Task<IActionResult> SetFlags(long id, FlagCardDto dto)
    {
        if (!await CanEditCard(id))
        {
            return Forbid();
        }

        var updated = await svc.SetFlagsAsync(id, dto);
        return updated is null ? NotFound() : Ok(updated);
    }

    // Timeline drag: changes only the card's planned start/due dates.
    [HttpPut("{id:long}/schedule")]
    public async Task<IActionResult> Schedule(long id, ScheduleCardDto dto)
    {
        if (!await CanEditCard(id) && !await CanPlanCardViaProgram(id))
        {
            return Forbid();
        }

        var updated = await svc.ScheduleAsync(id, dto);
        return updated is null ? NotFound() : Ok(updated);
    }

    // Assignee-lane drag: changes only the card's assignee.
    [HttpPut("{id:long}/assignee")]
    public async Task<IActionResult> AssignUser(long id, AssignCardUserDto dto)
    {
        if (!await CanEditCard(id))
        {
            return Forbid();
        }

        var updated = await svc.AssignToUserAsync(id, dto.UserId);
        return updated is null ? NotFound() : Ok(updated);
    }

    // Epic-board drag: changes only the card's parent. The older name for PUT {id}/parent.
    [HttpPut("{id:long}/epic")]
    public async Task<IActionResult> AssignEpic(long id, AssignCardEpicDto dto)
    {
        if (!await CanEditCard(id))
        {
            return Forbid();
        }

        var updated = await svc.AssignToParentAsync(id, dto.EpicId);
        return updated is null ? NotFound() : Ok(updated);
    }

    // Sets only a card's workflow state.
    [HttpPut("{id:long}/state")]
    public async Task<IActionResult> SetState(long id, SetCardStateDto dto)
    {
        if (!await CanEditCard(id))
        {
            return Forbid();
        }
        var updated = await svc.SetStateAsync(id, dto.State);
        return updated is null ? NotFound() : Ok(updated);
    }

    // Sets (or clears) a card's parent: the container it sits in.
    [HttpPut("{id:long}/parent")]
    public async Task<IActionResult> AssignParent(long id, AssignCardParentDto dto)
    {
        if (!await CanEditCard(id))
        {
            return Forbid();
        }
        var updated = await svc.AssignToParentAsync(id, dto.ParentId);
        return updated is null ? NotFound() : Ok(updated);
    }

    /// <summary>
    /// What planning a plannable container into a sprint would do: the open work under it that
    /// moves, and what stays and why. Omit <paramref name="sprintId"/> for the backlog.
    /// </summary>
    [HttpGet("{id:long}/plan")]
    public async Task<IActionResult> PreviewPlan(long id, [FromQuery] long? sprintId, [FromServices] ContainerPlanning planning)
    {
        var projectId = await svc.GetProjectIdAsync(id);
        if (projectId is null)
        {
            return NotFound();
        }
        if (!await CanAccessProject(projectId.Value))
        {
            return Forbid();
        }
        var preview = await planning.PreviewAsync(id, sprintId);
        return preview is null ? NotFound() : Ok(preview);
    }

    /// <summary>
    /// Plans a plannable container into a sprint, or back to the backlog: the open work under it
    /// moves, as if each card were dragged. See Specs/CardHierarchy.md, "Planning a container".
    /// </summary>
    [HttpPut("{id:long}/plan")]
    public async Task<IActionResult> Plan(long id, PlanContainerDto dto, [FromServices] ContainerPlanning planning)
    {
        if (!await CanEditCard(id))
        {
            return Forbid();
        }
        var done = await planning.CommitAsync(id, dto.SprintId);
        return done is null ? NotFound() : Ok(done);
    }

    // Program timeline: changes only the card's parent (bulk-assign workflow). The older name for
    // PUT {id}/parent, which program planners may also call on a card in a child project.
    [HttpPut("{id:long}/program-epic")]
    public async Task<IActionResult> AssignProgramEpic(long id, AssignCardProgramEpicDto dto)
    {
        if (!await CanEditCard(id) && !await CanPlanCardViaProgram(id))
        {
            return Forbid();
        }

        var updated = await svc.AssignToParentAsync(id, dto.ProgramEpicId);
        return updated is null ? NotFound() : Ok(updated);
    }

    [HttpDelete("{id:long}")]
    public async Task<IActionResult> Delete(long id)
    {
        if (!await CanEditCard(id))
        {
            return Forbid();
        }

        var deleted = await svc.DeleteAsync(id);
        return deleted ? NoContent() : NotFound();
    }

    /// <summary>
    /// The project's archive: closed work, or soft-deleted cards. Reading it needs project access
    /// only - an archived card is ordinary project data, not a privileged record.
    /// </summary>
    [HttpGet("archive")]
    public async Task<IActionResult> GetArchive([FromQuery] long projectId, [FromQuery] string? scope)
    {
        if (!await CanAccessProject(projectId))
        {
            return Forbid();
        }
        var deleted = string.Equals(scope, "deleted", StringComparison.OrdinalIgnoreCase);
        return Ok(await svc.GetArchivedAsync(projectId, deleted));
    }

    /// <summary>
    /// Brings a deleted card back, to the backlog - the recovery the settings page and the delete
    /// dialog have always promised.
    /// </summary>
    /// <remarks>
    /// The gate resolves the project from the DELETED row: the usual card lookup filters
    /// soft-deleted cards out, so it would refuse every restore.
    /// </remarks>
    [HttpPost("{id:long}/restore")]
    public async Task<IActionResult> Restore(long id)
    {
        var projectId = await svc.GetDeletedProjectIdAsync(id);
        if (projectId is null)
        {
            // Not deleted, or never existed. Same answer either way: there is nothing here to bring
            // back, and saying which would leak whether the id exists.
            return NotFound();
        }
        if (!await CanEditProject(projectId.Value))
        {
            return Forbid();
        }

        var restored = await svc.RestoreAsync(id);
        return restored is null ? NotFound() : Ok(restored);
    }
}
