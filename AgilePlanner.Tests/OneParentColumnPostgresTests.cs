using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AgilePlanner.Tests;

/// <summary>
/// The upgrade to one parent column makes each card's program epic, else its epic, its parent, and
/// leaves an archived subtask under the task it was under.
/// </summary>
public class OneParentColumnPostgresTests
{
    /// <summary>
    /// The migration before the one that folds the parent columns into one.
    /// </summary>
    private const string BeforeOneParent = "20261125212219_CardTypeLevels";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Each_card_keeps_the_container_it_was_in_as_its_parent()
    {
        Assert.SkipUnless(PostgresTestDatabase.Available, "AGP_TEST_POSTGRES is not set.");
        await using var database = PostgresTestDatabase.Create("agp_parent");
        await using var db = database.NewContext();
        var migrator = db.GetInfrastructure().GetRequiredService<IMigrator>();
        await migrator.MigrateAsync(BeforeOneParent, Cancel);

        db.Projects.AddRange(
            new Project { Id = 1, Name = "Program", Key = "PRG", Type = ProjectType.Program, CreatedByName = "admin" },
            new Project { Id = 2, Name = "Child", Key = "CHD", ParentProjectId = 1, CreatedByName = "admin" });
        db.Cards.AddRange(
            Card(1, projectId: 1, CardType.ProgramEpic),
            Card(2, projectId: 2, CardType.Epic),
            Card(3, projectId: 2, CardType.Task),
            Card(4, projectId: 2, CardType.Milestone),
            Card(5, projectId: 2, CardType.Task),
            Card(6, projectId: 2, CardType.Subtask, parentId: 3, deleted: true));
        await PostgresTestDatabase.SaveIntoOlderTablesAsync(db, Cancel);
        // The columns of the time, which the model no longer has.
        await db.Database.ExecuteSqlAsync($"UPDATE \"Cards\" SET \"ProgramEpicId\" = 1 WHERE \"Id\" = 2", Cancel);
        await db.Database.ExecuteSqlAsync($"UPDATE \"Cards\" SET \"EpicId\" = 2 WHERE \"Id\" IN (3, 4)", Cancel);

        await migrator.MigrateAsync(cancellationToken: Cancel);

        await using var after = database.NewContext();
        var parents = await after.Cards.IgnoreQueryFilters().OrderBy(c => c.Id).Select(c => new { c.Id, c.ParentId }).ToListAsync(Cancel);
        Assert.Equal(
            [(1L, (long?)null), (2L, 1L), (3L, 2L), (4L, 2L), (5L, null), (6L, 3L)],
            parents.Select(p => (p.Id, p.ParentId)));
    }

    private static Card Card(long id, long projectId, CardType type, long? parentId = null, bool deleted = false) => new()
    {
        Id = id,
        ProjectId = projectId,
        Number = (int)id,
        Title = $"Card {id}",
        CardTypeId = (long)type,
        ParentId = parentId,
        IsDeleted = deleted,
        State = "New",
        CreatedByName = "admin",
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow,
    };
}
