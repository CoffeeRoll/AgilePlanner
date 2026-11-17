using AgilePlanner.ApiService.Repositories;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AgilePlanner.Tests;

/// <summary>
/// The rows a card names by id are there, and stay consistent when one is removed.
/// </summary>
/// <remarks>
/// Against a real PostgreSQL, because the in-memory provider enforces no foreign key: there a card
/// can name a column that was never created and nothing objects. Each context here is a fresh one,
/// as each request's is, so that what is asserted is what the database did and not what the
/// change tracker happened to be holding.
/// </remarks>
public class CardReferencePostgresTests
{
    private const long ProjectId = 1;
    private const long BoardId = 10;
    private const long ColumnId = 20;
    private const long LaneId = 30;
    private const long SprintId = 40;
    private const long Missing = 987_654;

    /// <summary>
    /// The migration before the one that adds the foreign keys.
    /// </summary>
    private const string BeforeForeignKeys = "20261114175827_UniqueDocumentNumbers";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static PostgresTestDatabase Database()
    {
        Assert.SkipUnless(PostgresTestDatabase.Available, "AGP_TEST_POSTGRES is not set.");
        return PostgresTestDatabase.Create("agp_references");
    }

    private static async Task<PostgresTestDatabase> SeededAsync()
    {
        var database = Database();
        await using var db = database.NewContext();
        await db.Database.MigrateAsync(Cancel);
        CardPlacementWorld.Seed(db, ProjectId, BoardId, ColumnId, LaneId, SprintId);
        return database;
    }

    [Fact]
    public async Task Removing_a_column_and_a_lane_leaves_their_cards_in_place_without_them()
    {
        await using var database = await SeededAsync();
        var cardId = await AddAsync(database, Card(c =>
        {
            c.BoardId = BoardId;
            c.ColumnId = ColumnId;
            c.SwimlaneId = LaneId;
        }));

        await using (var db = database.NewContext())
        {
            Assert.True(await new ColumnRepository(db).DeleteAsync(ColumnId));
            Assert.True(await new SwimlaneRepository(db).DeleteAsync(LaneId));
        }

        var card = await ReadAsync(database, cardId);
        Assert.Equal((BoardId, null, null), (card.BoardId, card.ColumnId, card.SwimlaneId));
    }

    /// <summary>
    /// A project that does not archive removes a card outright. What named it as an epic, a
    /// parent or a program epic is left naming nothing, not a card that is gone.
    /// </summary>
    [Fact]
    public async Task Removing_a_card_outright_leaves_the_cards_that_named_it_without_it()
    {
        await using var database = await SeededAsync();
        var namedId = await AddAsync(database, Card(c => c.CardTypeId = (long)CardType.Epic));
        var byEpic = await AddAsync(database, Card(c => c.EpicId = namedId));
        var byParent = await AddAsync(database, Card(c => c.ParentId = namedId));
        var byProgramEpic = await AddAsync(database, Card(c => c.ProgramEpicId = namedId));

        await using (var db = database.NewContext())
        {
            var repository = new CardRepository(db);
            await repository.HardDeleteAsync((await repository.GetByIdAsync(namedId))!);
        }

        Assert.Null((await ReadAsync(database, byEpic)).EpicId);
        Assert.Null((await ReadAsync(database, byParent)).ParentId);
        Assert.Null((await ReadAsync(database, byProgramEpic)).ProgramEpicId);
    }

    [Fact]
    public async Task A_card_that_names_a_row_that_is_not_there_is_refused()
    {
        await using var database = await SeededAsync();

        await RefusedAsync(database, Card(c => c.ProjectId = Missing));
        await RefusedAsync(database, Card(c => c.BoardId = Missing));
        await RefusedAsync(database, Card(c => c.ColumnId = Missing));
        await RefusedAsync(database, Card(c => c.SwimlaneId = Missing));
        await RefusedAsync(database, Card(c => c.SprintId = Missing));
        await RefusedAsync(database, Card(c => c.EpicId = Missing));
        await RefusedAsync(database, Card(c => c.ParentId = Missing));
        await RefusedAsync(database, Card(c => c.ProgramEpicId = Missing));
    }

    [Fact]
    public async Task A_sprint_a_column_and_a_lane_each_belong_to_something_that_is_there()
    {
        await using var database = await SeededAsync();

        await RefusedAsync(database, new Sprint { ProjectId = Missing, Name = "Sprint", CreatedByName = "admin" });
        await RefusedAsync(database, new BoardColumn { BoardId = Missing, Name = "Column" });
        await RefusedAsync(database, new Swimlane { BoardId = Missing, Name = "Lane" });
    }

    /// <summary>
    /// The service drops what is missing before it saves, so the database has nothing to refuse:
    /// the editor's save goes through, where naming the removed column would be a server error.
    /// </summary>
    [Fact]
    public async Task The_editor_s_save_goes_through_after_its_column_was_removed()
    {
        await using var database = await SeededAsync();
        var cardId = await AddAsync(database, Card(c =>
        {
            c.BoardId = BoardId;
            c.ColumnId = ColumnId;
        }));
        await using (var db = database.NewContext())
        {
            await new ColumnRepository(db).DeleteAsync(ColumnId);
        }

        await using var request = database.NewContext();
        var saved = await CardServiceHarness.Build(request).UpdateAsync(cardId, new UpdateCardDto
        {
            Title = "Renamed",
            Type = (int)CardType.Task,
            BoardId = BoardId,
            ColumnId = ColumnId,
        });

        Assert.Equal(("Renamed", null), (saved!.Title, saved.ColumnId));
    }

    /// <summary>
    /// Nothing enforced these before, so a database being upgraded may hold cards that name rows
    /// which are gone. The upgrade clears those references and keeps every card.
    /// </summary>
    [Fact]
    public async Task Upgrading_clears_references_to_rows_that_are_gone_and_keeps_the_rest()
    {
        await using var database = Database();
        await using var db = database.NewContext();
        var migrator = db.GetInfrastructure().GetRequiredService<IMigrator>();
        await migrator.MigrateAsync(BeforeForeignKeys, Cancel);
        CardPlacementWorld.Seed(db, ProjectId, BoardId, ColumnId, LaneId, SprintId);
        var epic = Card(c => c.CardTypeId = (long)CardType.Epic);
        epic.Id = 1;
        var sound = Card(c =>
        {
            c.BoardId = BoardId;
            c.ColumnId = ColumnId;
            c.SwimlaneId = LaneId;
            c.SprintId = SprintId;
            c.EpicId = 1;
        });
        sound.Id = 2;
        var dangling = Card(c =>
        {
            c.BoardId = Missing;
            c.ColumnId = Missing;
            c.SwimlaneId = Missing;
            c.SprintId = Missing;
            c.EpicId = Missing;
            c.ParentId = Missing;
            c.ProgramEpicId = Missing;
        });
        dangling.Id = 3;
        db.Cards.AddRange(epic, sound, dangling);
        await db.SaveChangesAsync(Cancel);

        await migrator.MigrateAsync(cancellationToken: Cancel);

        var kept = await ReadAsync(database, 2);
        Assert.Equal(
            (BoardId, ColumnId, LaneId, SprintId, 1L),
            (kept.BoardId, kept.ColumnId, kept.SwimlaneId, kept.SprintId, kept.EpicId));
        var cleared = await ReadAsync(database, 3);
        Assert.Equal(
            (null, null, null, null, null, null, null),
            (cleared.BoardId, cleared.ColumnId, cleared.SwimlaneId, cleared.SprintId,
                cleared.EpicId, cleared.ParentId, cleared.ProgramEpicId));
    }

    private static async Task<long> AddAsync(PostgresTestDatabase database, Card card)
    {
        await using var db = database.NewContext();
        db.Cards.Add(card);
        await db.SaveChangesAsync(Cancel);
        return card.Id;
    }

    private static async Task<Card> ReadAsync(PostgresTestDatabase database, long cardId)
    {
        await using var db = database.NewContext();
        return await db.Cards.SingleAsync(c => c.Id == cardId, Cancel);
    }

    private static async Task RefusedAsync(PostgresTestDatabase database, object row)
    {
        await using var db = database.NewContext();
        db.Add(row);
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(Cancel));
    }

    private static int _number;

    /// <summary>
    /// A card in the seeded project, numbered apart from every other so that only what the test
    /// changes can be refused.
    /// </summary>
    private static Card Card(Action<Card> change)
    {
        var card = new Card
        {
            ProjectId = ProjectId,
            Number = Interlocked.Increment(ref _number),
            CardTypeId = (long)CardType.Task,
            Title = "A card",
            State = "New",
            CreatedByName = "admin",
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        };
        change(card);
        return card;
    }
}
