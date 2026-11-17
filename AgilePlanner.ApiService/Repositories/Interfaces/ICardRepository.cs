using AgilePlanner.ApiService.Repositories.Search;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories.Interfaces
{
    /// <summary>
    /// Filters for the advanced card search. ProjectIds is the ACCESS SCOPE - the
    /// caller must have resolved it to projects the user may read before querying.
    /// </summary>
    /// <summary>
    /// The flat search filter: a term and four fields, one sort key, and a page. What the search
    /// page's GET cards/query, the export's search scope and the plugin data surface send.
    /// </summary>
    /// <remarks>
    /// It runs on the same engine as POST cards/search: <c>CardQueryProfile</c> maps it to a
    /// <see cref="Search.CardSearch"/> (Specs/AdvancedSearch.md D5).
    /// </remarks>
    public sealed class CardQuery
    {
        public required IReadOnlyCollection<long> ProjectIds { get; init; }
        /// <summary>
        /// Matches the title (contains) or a card ref/number ("AGP-42" or "42").
        /// </summary>
        public string? Term { get; init; }
        /// <summary>
        /// Card type id filter (a built-in enum value or a custom type's row id).
        /// </summary>
        public long? TypeId { get; init; }
        /// <summary>
        /// Workflow state name (case-insensitive exact match).
        /// </summary>
        public string? State { get; init; }
        public Guid? AssignedUserId { get; init; }
        /// <summary>
        /// Exact tag match.
        /// </summary>
        public string? Tag { get; init; }
        /// <summary>
        /// updated (default) | created | due | priority | title.
        /// </summary>
        public string? Sort { get; init; }
        public bool Descending { get; init; } = true;
        public int Offset { get; init; }
        public int Limit { get; init; } = 50;
    }

    /// <summary>
    /// A container's contents in numbers: how many items, how many points, how many of those points
    /// are done. The three figures a progress bar needs, so a list of containers never has to fetch
    /// each one's cards to draw one.
    /// </summary>
    /// <remarks>
    /// <b>Direct membership only.</b> A subtask is not counted toward its parent's sprint or epic:
    /// subtasks carry neither (see <c>CardSubtasks</c>, which creates them with a parent and nothing
    /// else), and their parent is the card that holds the membership and usually the estimate.
    /// Counting both would double-count an estimated parent against its own breakdown.
    /// </remarks>
    public readonly record struct ContainerCounts(int ItemCount, int DoneItemCount, int TotalPoints, int DonePoints)
    {
        public static readonly ContainerCounts Empty = new(0, 0, 0, 0);
    }

    public interface ICardRepository : IRepository<Card>
    {
        /// <summary>
        /// Per-sprint roll-ups for one project, in ONE grouped query. Sprints with no cards
        /// are absent (callers read that as empty).
        /// </summary>
        Task<IReadOnlyDictionary<long, ContainerCounts>> GetSprintRollupsAsync(long projectId);

        /// <summary>
        /// The WORK inside one epic, or - with a null epicId - the work belonging to no
        /// epic at all. Uses the same predicate as the roll-up, so the list and the count agree.
        /// </summary>
        Task<IReadOnlyList<Card>> GetEpicItemsAsync(long projectId, long? epicId);

        /// <summary>
        /// Soft-deleted cards - the archive. <b>The only queries in this repository that do not
        /// filter <c>IsDeleted</c>.</b>
        /// </summary>
        /// <remarks>
        /// Two named methods rather than an <c>includeDeleted</c> flag threaded through the existing
        /// ones: every other query MUST keep filtering, and a flag is a thing someone eventually
        /// passes true to by accident. Deliberately narrow - deleted cards are reachable from the
        /// Archive page and from restore, and nowhere else.
        /// </remarks>
        Task<IReadOnlyList<Card>> GetDeletedByProjectAsync(long projectId);

        /// <summary>
        /// A deleted card by id, for restore. Null when it does not exist or is not
        /// deleted - a live card is not something restore should touch.
        /// </summary>
        Task<Card?> GetDeletedByIdAsync(long id);

        /// <summary>
        /// Closed work: completed, not deleted, and not a container or marker - the same
        /// notion of "work" the epic roll-up uses, so "closed" means one thing across pages.
        /// </summary>
        Task<IReadOnlyList<Card>> GetClosedByProjectAsync(long projectId);

        /// <summary>
        /// Per-epic roll-ups for one project, in ONE grouped query. The <b>0 key</b> is the
        /// "no epic" bucket - work belonging to no container - which comes from the same pass so it
        /// cannot disagree with the epic rows.
        /// </summary>
        Task<IReadOnlyDictionary<long, ContainerCounts>> GetEpicRollupsAsync(long projectId);

        /// <summary>
        /// Runs a search (Specs/AdvancedSearch.md D5): the scope, then the condition, then the
        /// order and the page. Returns the pre-paging total alongside the page.
        /// </summary>
        Task<(int Total, IReadOnlyList<Card> Items)> QueryAsync(CardSearch search);

        /// <summary>
        /// Every tag spelling in use on these projects' live cards, which is what a tag typed in
        /// any case resolves to.
        /// </summary>
        Task<IReadOnlyList<string>> GetTagsAsync(IReadOnlyCollection<long> projectIds);

        /// <summary>
        /// Every state name these projects' live cards are in, which is what search suggests
        /// after <c>state:</c>.
        /// </summary>
        Task<IReadOnlyList<string>> GetStatesAsync(IReadOnlyCollection<long> projectIds);
        Task<long?> GetProjectIdAsync(long cardId);
        Task<IReadOnlyList<Card>> GetBacklogByProjectAsync(long projectId);
        Task<IReadOnlyList<Card>> GetByAssigneeAsync(Guid userId, IReadOnlyCollection<long> projectIds);
        Task<IReadOnlyList<Card>> GetByBoardAsync(long boardId);
        Task<List<Card>> GetByCellOrderedAsync(long? columnId, long? swimlaneId);
        Task<IReadOnlyList<Card>> GetByIdsAsync(IReadOnlyCollection<long> ids);
        Task<IReadOnlyList<Card>> GetByProjectAsync(long projectId);
        /// <summary>
        /// The card by project + per-project number (ref lookup, e.g. "LAND-1").
        /// </summary>
        Task<Card?> GetByProjectAndNumberAsync(long projectId, int number);
        Task<IReadOnlyList<Card>> GetByProjectsAsync(IReadOnlyCollection<long> projectIds);
        /// <summary>
        /// Cards (any project) whose ProgramEpicId points at the given ProgramEpic.
        /// </summary>
        Task<IReadOnlyList<Card>> GetByProgramEpicAsync(long programEpicId);
        /// <summary>
        /// An epic's child cards (same project) - its EpicId members.
        /// </summary>
        Task<IReadOnlyList<Card>> GetByEpicAsync(long epicId);
        /// <summary>
        /// A card's subtasks - its ParentId children (same project), sorted.
        /// </summary>
        Task<IReadOnlyList<Card>> GetByParentAsync(long parentId);
        Task<IReadOnlyList<Card>> GetBySprintAsync(long sprintId);
        Task<int> GetMaxNumberAsync(long projectId);

        /// <summary>
        /// The card that comes last in a project's order, leaving one card out of the count
        /// (the one being placed), or null when there is no other.
        /// </summary>
        Task<Card?> GetLastInOrderAsync(long projectId, long exceptCardId = 0);

        /// <summary>
        /// The card directly before or after another in their project's order, leaving one
        /// card out of the count (the one being placed). Null at either end.
        /// </summary>
        Task<Card?> GetNeighbourInOrderAsync(Card anchor, bool before, long exceptCardId);
        Task HardDeleteAsync(Card card);
        Task SaveChangesAsync();

        /// <summary>
        /// Inserts new cards of one project under its next numbers, in the order given, in ONE
        /// save, filling their numbers and generated ids.
        /// </summary>
        /// <remarks>
        /// <para>
        /// The only way a card gets a number. The next number is the project's highest plus one,
        /// read before the insert, so two requests at the same moment read the same one. A unique
        /// index refuses the second; this numbers the cards again from what the project has now
        /// and saves again, a few times at most. Callers never see the collision.
        /// </para>
        /// <para>
        /// One save for however many cards, because of import (Specs/ImportExport.md): the
        /// alternative is a save per card, a hundred round trips and a hundred points at which a
        /// failure leaves a half-written file behind. One save is one transaction, so the set
        /// lands or none of it does.
        /// </para>
        /// </remarks>
        Task AddNumberedAsync(long projectId, IReadOnlyList<Card> cards);

        /// <summary>
        /// Which of the rows a card would name are there: its board, column, lane and sprint.
        /// </summary>
        /// <remarks>
        /// Each id comes back as given when its row exists, and null when it does not. An
        /// archived board or sprint still exists. The database refuses a card that names a
        /// missing row, so a caller asks first and decides what a missing one means.
        /// </remarks>
        Task<CardPlacement> ExistingPlacementAsync(CardPlacement named);

        /// <summary>
        /// Holds a card for the rest of the transaction if it is still at the version given,
        /// and says whether it was.
        /// </summary>
        /// <remarks>
        /// For a write that replaces the whole card from a copy the caller loaded earlier.
        /// Comparing and holding are one statement, so no other write can land between the
        /// two: one that arrives afterwards waits until this transaction ends. Outside a
        /// transaction it still compares, and holds nothing.
        /// </remarks>
        Task<bool> ClaimVersionAsync(Card card, uint version);
        Task<IReadOnlyList<Card>> SearchAsync(long projectId, string term, long? typeId, int limit);
        Task<IReadOnlyList<Card>> SearchAcrossAsync(IReadOnlyCollection<long> projectIds, string term, long? typeId, int limit);
        /// <summary>
        /// Any card (including soft-deleted) of the given type - the custom-type delete guard.
        /// </summary>
        Task<bool> AnyOfTypeAsync(long cardTypeId);
    }
}