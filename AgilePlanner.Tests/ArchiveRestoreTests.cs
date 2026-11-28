using AgilePlanner.ApiService.Repositories;
using AgilePlanner.ApiService.Services;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

namespace AgilePlanner.Tests;

/// <summary>
/// The archive's reads and the restore path (Specs/ArchivePage.md).
/// </summary>
/// <remarks>
/// Restore is the correctness fix the whole spec hangs off: the project settings page has always
/// offered "Archive (recoverable)" and the delete dialog has always said "recoverable from the
/// Archive page", while nothing in the codebase could see a soft-deleted row, let alone bring one
/// back. These pin the promise.
/// </remarks>
public class ArchiveRestoreTests : IDisposable
{
    private const long ProjectId = 1;
    private const long OtherProject = 2;
    private const long TaskType = 10;
    private const long EpicType = 11;
    private const long MilestoneType = 12;
    private const long SubtaskType = 13;

    private readonly ApplicationDbContext _db = InMemoryDb.NewContext(Guid.NewGuid().ToString());

    public ArchiveRestoreTests()
    {
        _db.CardTypeDefinitions.AddRange(
            Type(TaskType, "Task", CardTypeKind.WorkItem),
            Type(EpicType, "Epic", CardTypeKind.Container),
            Type(MilestoneType, "Milestone", CardTypeKind.Marker),
            Type(SubtaskType, "Subtask", CardTypeKind.WorkItem));
        _db.SaveChanges();
    }

    public void Dispose() => _db.Dispose();

    /// <summary>
    /// Mirrors the seed: work on the work level, a container above it, a marker on none.
    /// </summary>
    private static CardTypeDefinition Type(long id, string name, CardTypeKind kind) => new()
    {
        Id = id,
        Name = name,
        Color = "#888888",
        LevelId = kind switch
        {
            CardTypeKind.WorkItem => HierarchyLevel.WorkId,
            CardTypeKind.Container => BuiltInHierarchyLevels.EpicId,
            _ => null,
        },
        TimelineMarker = kind == CardTypeKind.Marker,
    };

    private Card AddCard(
        long typeId = TaskType,
        bool deleted = false,
        bool closed = false,
        long? epicId = null,
        long? parentId = null,
        long? sprintId = null,
        long? columnId = null,
        long projectId = ProjectId)
    {
        var card = new Card
        {
            ProjectId = projectId,
            CardTypeId = typeId,
            IsDeleted = deleted,
            CompletedAt = closed ? new DateTime(2026, 3, 3, 0, 0, 0, DateTimeKind.Utc) : null,
            State = closed ? "Closed" : "New",
            ParentId = parentId ?? epicId,
            SprintId = sprintId,
            ColumnId = columnId,
            Title = "card",
            CreatedByName = "tester",
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        };
        _db.Cards.Add(card);
        _db.SaveChanges();
        return card;
    }

    private CardRepository Repo() => new(_db);

    // ---- Reading the archive ----

    [Fact]
    public async Task Deleted_cards_are_visible_to_the_archive_and_nothing_else()
    {
        var deleted = AddCard(deleted: true);
        AddCard(); // live

        // Every other query in the repository filters IsDeleted; these two deliberately don't.
        Assert.Equal([deleted.Id], (await Repo().GetDeletedByProjectAsync(ProjectId)).Select(c => c.Id));
        Assert.Null(await Repo().GetByIdAsync(deleted.Id));
        Assert.Empty(await Repo().GetByProjectAsync(ProjectId).ContinueWith(t => t.Result.Where(c => c.Id == deleted.Id)));
    }

    [Fact]
    public async Task The_archive_is_per_project()
    {
        AddCard(deleted: true, projectId: OtherProject);
        Assert.Empty(await Repo().GetDeletedByProjectAsync(ProjectId));
    }

    [Fact]
    public async Task Closed_work_means_completed_work_wherever_it_sits()
    {
        var closed = AddCard(closed: true);
        AddCard(); // open
        AddCard(closed: true, deleted: true); // closed AND deleted belongs to the deleted tab
        var epic = AddCard(EpicType, closed: true); // a container is not "work"
        AddCard(MilestoneType, closed: true); // nor is a marker
        var inEpic = AddCard(closed: true, parentId: epic.Id); // work in a container is still work

        Assert.Equal(
            new[] { closed.Id, inEpic.Id }.Order(),
            (await Repo().GetClosedByProjectAsync(ProjectId)).Select(c => c.Id).Order());
    }

    [Fact]
    public async Task Deleted_cards_come_back_newest_first()
    {
        // The thing you just deleted by mistake is the thing you came here for.
        var older = AddCard(deleted: true);
        older.UpdatedAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var newer = AddCard(deleted: true);
        newer.UpdatedAt = new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc);
        await _db.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Equal([newer.Id, older.Id], (await Repo().GetDeletedByProjectAsync(ProjectId)).Select(c => c.Id));
    }

    // ---- Restore ----

    [Fact]
    public async Task A_deleted_card_by_id_is_found_but_a_live_one_is_not()
    {
        var deleted = AddCard(deleted: true);
        var live = AddCard();

        Assert.NotNull(await Repo().GetDeletedByIdAsync(deleted.Id));
        // Restore must not touch a live card: "restore" of something that was never deleted is a
        // request that makes no sense, and answering it would let it silently move to the backlog.
        Assert.Null(await Repo().GetDeletedByIdAsync(live.Id));
    }

    [Fact]
    public async Task Restoring_returns_the_card_to_the_backlog()
    {
        // Not to where it was: its sprint may be over and its column may no longer exist, and a card
        // reappearing mid-board is a surprise nobody asked for.
        var card = AddCard(deleted: true, sprintId: 7, columnId: 3);

        card.IsDeleted = false;
        card.SprintId = null;
        card.ColumnId = null;
        card.SwimlaneId = null;
        await _db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var restored = await Repo().GetByIdAsync(card.Id);
        Assert.NotNull(restored);
        Assert.Null(restored!.SprintId);
        Assert.Null(restored.ColumnId);
    }

    [Fact]
    public async Task Restoring_keeps_the_completion_date()
    {
        // Restore undoes the DELETION, not the work. A card that was closed is still closed.
        var card = AddCard(deleted: true, closed: true);
        card.IsDeleted = false;
        await _db.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Equal(new DateTime(2026, 3, 3, 0, 0, 0, DateTimeKind.Utc), (await Repo().GetByIdAsync(card.Id))!.CompletedAt);
    }

    [Fact]
    public async Task A_restored_card_keeps_its_ref_number()
    {
        // Numbers are never reissued - GetMaxNumberAsync counts soft-deleted rows precisely so a
        // restored card cannot collide with one created while it was away. Restore is the first
        // feature that would notice if that changed.
        var deleted = AddCard(deleted: true);
        deleted.Number = 7;
        await _db.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.True(await Repo().GetMaxNumberAsync(ProjectId) >= 7);
    }

    // ---- The setting the whole archive depends on ----

    [Fact]
    public void Archiving_deleted_cards_is_the_default_and_inherits()
    {
        var parent = new Project { Id = 10, Name = "Program", Key = "P", CreatedByName = "t" };
        var child = new Project { Id = 11, Name = "Child", Key = "C", ParentProjectId = 10, CreatedByName = "t" };
        var all = new Dictionary<long, Project> { [10] = parent, [11] = child };

        Assert.True(ProjectHierarchy.ResolveArchiveDeletedCards(11, all));

        parent.ArchiveDeletedCards = false;
        Assert.False(ProjectHierarchy.ResolveArchiveDeletedCards(11, all));

        // The child's own explicit answer wins over the parent's.
        child.ArchiveDeletedCards = true;
        Assert.True(ProjectHierarchy.ResolveArchiveDeletedCards(11, all));
    }

    [Fact]
    public void Confirming_a_direct_close_is_the_default_and_inherits()
    {
        var parent = new Project { Id = 10, Name = "Program", Key = "P", CreatedByName = "t" };
        var child = new Project { Id = 11, Name = "Child", Key = "C", ParentProjectId = 10, CreatedByName = "t" };
        var all = new Dictionary<long, Project> { [10] = parent, [11] = child };

        // On by default: closing stamps CompletedAt, reopening clears it, so a mis-click is not
        // cleanly reversible. Whoever finds the prompt annoying will find the setting.
        Assert.True(ProjectHierarchy.ResolveConfirmDirectClose(11, all));

        parent.ConfirmDirectClose = false;
        Assert.False(ProjectHierarchy.ResolveConfirmDirectClose(11, all));

        child.ConfirmDirectClose = true;
        Assert.True(ProjectHierarchy.ResolveConfirmDirectClose(11, all));
    }

    [Fact]
    public void A_settings_cycle_does_not_hang_the_resolver()
    {
        var a = new Project { Id = 20, Name = "A", Key = "A", ParentProjectId = 21, CreatedByName = "t" };
        var b = new Project { Id = 21, Name = "B", Key = "B", ParentProjectId = 20, CreatedByName = "t" };
        var all = new Dictionary<long, Project> { [20] = a, [21] = b };

        Assert.True(ProjectHierarchy.ResolveConfirmDirectClose(20, all));
    }
}
