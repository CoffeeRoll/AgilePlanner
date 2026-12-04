using AgilePlanner.ApiService.Repositories;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AgilePlanner.Tests;

/// <summary>
/// A card's number is unique in its project, and stays so when two are created at once.
/// </summary>
/// <remarks>
/// Against a real PostgreSQL (<see cref="PostgresTestDatabase"/>), because the in-memory provider
/// has no locks and enforces no unique index: there, two cards can share a number and nothing
/// objects, which is exactly the fault these guard against.
/// </remarks>
public class CardNumberingPostgresTests
{
    /// <summary>
    /// The migration before the one that makes the number unique.
    /// </summary>
    private const string BeforeUniqueNumbers = "20261114091925_LookupIndexes";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static PostgresTestDatabase Database()
    {
        Assert.SkipUnless(PostgresTestDatabase.Available, "AGP_TEST_POSTGRES is not set.");
        return PostgresTestDatabase.Create("agp_numbering");
    }

    /// <summary>
    /// A request numbering in a project while another one is waits for that one's transaction to
    /// end, and only then reads the highest number, so it reads past what the first one saved.
    /// </summary>
    /// <remarks>
    /// The first request is driven by hand, so the test can stop it while it holds the project.
    /// Reading before the wait would read too low, and the insert would then be refused.
    /// </remarks>
    [Fact]
    public async Task A_card_created_while_another_is_being_saved_waits_and_takes_the_next_number()
    {
        await using var database = Database();
        await using (var setup = database.NewContext())
        {
            await SeedProjectAsync(setup, numbers: [1]);
        }
        await using var first = database.NewContext();
        await using var transaction = await first.Database.BeginTransactionAsync(Cancel);
        var firstCard = NewCard(projectId: 1);
        await new CardRepository(first).AddNumberedAsync(1, [firstCard]);

        await using var request = database.NewRetryingContext();
        var repository = new Counting(request);
        var secondCard = NewCard(projectId: 1);
        var second = Task.Run(() => repository.AddNumberedAsync(1, [secondCard]), Cancel);

        Assert.True(await database.WaitUntilBlockedAsync(second, Cancel), "The second request did not wait for the first.");
        Assert.Equal(0, repository.Reads);
        await transaction.CommitAsync(Cancel);
        await second;

        Assert.Equal((2, 3, 1), (firstCard.Number, secondCard.Number, repository.Reads));
        Assert.Equal([1, 2, 3], await NumbersAsync(request, projectId: 1));
    }

    /// <summary>
    /// However many arrive at once, each takes its turn, so there is no limit to run out of. Each
    /// stays open a moment past its save, as creating a card through the API does while it tells
    /// plugins and updates the card's sprint and epic.
    /// </summary>
    [Fact]
    public async Task Cards_created_at_the_same_moment_get_consecutive_numbers()
    {
        await using var database = Database();
        await using (var setup = database.NewContext())
        {
            await SeedProjectAsync(setup, numbers: []);
        }

        const int racers = 25;
        await Task.WhenAll(Enumerable.Range(0, racers).Select(_ => Task.Run(async () =>
        {
            await using var db = database.NewRetryingContext();
            await new PlannerTransaction(db).RunAsync(async () =>
            {
                await new CardRepository(db).AddNumberedAsync(1, [NewCard(projectId: 1)]);
                await Task.Delay(20, Cancel);
            });
        }, Cancel)));

        await using var check = database.NewContext();
        Assert.Equal(Enumerable.Range(1, racers), await NumbersAsync(check, projectId: 1));
    }

    /// <summary>
    /// A save refused for any reason fails at once, and leaves nothing held: the next request in
    /// the project goes ahead while the refused one's context is still open.
    /// </summary>
    [Fact]
    public async Task A_refused_save_fails_at_once_and_holds_nothing()
    {
        await using var database = Database();
        await using var db = database.NewContext();
        await SeedProjectAsync(db, numbers: [1]);
        var repository = new Counting(db);
        var card = NewCard(projectId: 1);
        card.CardTypeId = 987_654; // no such type, which the foreign key refuses

        await Assert.ThrowsAsync<DbUpdateException>(() => repository.AddNumberedAsync(1, [card]));

        Assert.Equal(1, repository.Reads);
        await using var next = database.NewContext();
        var nextCard = NewCard(projectId: 1);
        await new CardRepository(next).AddNumberedAsync(1, [nextCard]).WaitAsync(TimeSpan.FromSeconds(30), Cancel);
        Assert.Equal(2, nextCard.Number);
    }

    /// <summary>
    /// Before the index was unique, nothing stopped two cards sharing a number. The upgrade has to
    /// separate any that do, or the index cannot be built and the upgrade stops there.
    /// </summary>
    [Fact]
    public async Task Upgrading_separates_cards_that_share_a_number()
    {
        await using var database = Database();
        await using var db = database.NewContext();
        var migrator = db.GetInfrastructure().GetRequiredService<IMigrator>();
        await migrator.MigrateAsync(BeforeUniqueNumbers, Cancel);
        db.Projects.AddRange(Project(1, "AGP"), Project(2, "APOL"));
        db.Cards.AddRange(
            Existing(projectId: 1, number: 1, id: 1),
            Existing(projectId: 1, number: 2, id: 2),
            Existing(projectId: 1, number: 2, id: 3),
            Existing(projectId: 1, number: 2, id: 4, deleted: true),
            Existing(projectId: 1, number: 3, id: 5),
            Existing(projectId: 2, number: 1, id: 6),
            Existing(projectId: 2, number: 1, id: 7));
        await PostgresTestDatabase.SaveIntoOlderTablesAsync(db, Cancel);

        await migrator.MigrateAsync(cancellationToken: Cancel);

        await using var after = database.NewContext();
        var numbers = await after.Cards.OrderBy(c => c.Id).Select(c => c.Number).ToListAsync(Cancel);
        // In each project the first card with a number keeps it, so its ref still opens it. The
        // later ones follow the project's highest, deleted cards counted, in the order they were
        // created.
        Assert.Equal([1, 2, 4, 5, 3, 1, 2], numbers);
    }

    private static async Task SeedProjectAsync(ApplicationDbContext db, int[] numbers)
    {
        await db.Database.MigrateAsync(Cancel);
        db.Projects.Add(Project(1, "AGP"));
        db.Cards.AddRange(numbers.Select(n => Existing(projectId: 1, number: n)));
        await db.SaveChangesAsync(Cancel);
    }

    private static Task<List<int>> NumbersAsync(ApplicationDbContext db, long projectId) =>
        db.Cards.Where(c => c.ProjectId == projectId).OrderBy(c => c.Number).Select(c => c.Number).ToListAsync(Cancel);

    private static Project Project(long id, string key) =>
        new() { Id = id, Name = key, Key = key, CreatedByName = "admin" };

    /// <summary>
    /// A card already in the project. The id is the database's to choose unless a test needs to
    /// say which card was created first.
    /// </summary>
    private static Card Existing(long projectId, int number, long? id = null, bool deleted = false)
    {
        var card = NewCard(projectId);
        card.Id = id ?? 0;
        card.Number = number;
        card.IsDeleted = deleted;
        return card;
    }

    private static Card NewCard(long projectId) => new()
    {
        ProjectId = projectId,
        CardTypeId = (long)CardType.Task,
        Title = "A card",
        State = "New",
        CreatedByName = "admin",
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow,
    };

    /// <summary>
    /// The repository, counting how often it reads a project's highest number.
    /// </summary>
    private sealed class Counting(ApplicationDbContext db) : CardRepository(db)
    {
        public int Reads { get; private set; }

        public override async Task<int> GetMaxNumberAsync(long projectId)
        {
            Reads++;
            return await base.GetMaxNumberAsync(projectId);
        }
    }
}
