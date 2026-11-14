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
/// enforces no unique index: there, two cards can share a number and nothing objects, which is
/// exactly the fault these guard against.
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
    /// Two requests read the project's highest number before either inserts, so both pick the same
    /// next one. The second is refused by the index, reads again, and takes the one after.
    /// </summary>
    [Fact]
    public async Task A_number_taken_between_the_read_and_the_insert_is_read_again()
    {
        await using var database = Database();
        await using var db = database.NewContext();
        await SeedProjectAsync(db, numbers: [1]);
        var repository = new Counting(db) { FirstReadIsStale = true };
        var card = NewCard(projectId: 1);

        await repository.AddNumberedAsync(1, [card]);

        Assert.Equal(2, card.Number);
        Assert.Equal(2, repository.Reads);
        Assert.Equal([1, 2], await NumbersAsync(db, projectId: 1));
    }

    [Fact]
    public async Task Cards_created_at_the_same_moment_get_consecutive_numbers()
    {
        await using var database = Database();
        await using (var setup = database.NewContext())
        {
            await SeedProjectAsync(setup, numbers: []);
        }

        // One fewer than the attempts allowed: a request is only refused when another one won,
        // so the unluckiest of four is refused three times.
        const int racers = CardRepository.MaxNumberingAttempts - 1;
        await Task.WhenAll(Enumerable.Range(0, racers).Select(async _ =>
        {
            await using var db = database.NewContext();
            await new CardRepository(db).AddNumberedAsync(1, [NewCard(projectId: 1)]);
        }));

        await using var check = database.NewContext();
        Assert.Equal(Enumerable.Range(1, racers), await NumbersAsync(check, projectId: 1));
    }

    /// <summary>
    /// Only a taken number is retried. Any other refusal would be refused again, and retrying it
    /// would only delay the error and hide which save caused it.
    /// </summary>
    [Fact]
    public async Task A_refusal_for_any_other_reason_is_not_retried()
    {
        await using var database = Database();
        await using var db = database.NewContext();
        await SeedProjectAsync(db, numbers: [1]);
        var repository = new Counting(db);
        var card = NewCard(projectId: 1);
        card.CardTypeId = 987_654; // no such type, which the foreign key refuses

        await Assert.ThrowsAsync<DbUpdateException>(() => repository.AddNumberedAsync(1, [card]));

        Assert.Equal(1, repository.Reads);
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
        await db.SaveChangesAsync(Cancel);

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
    /// The repository, counting how often it reads a project's highest number, and able to read
    /// it one too low the first time: what a request sees when another's card is not committed
    /// yet.
    /// </summary>
    private sealed class Counting(ApplicationDbContext db) : CardRepository(db)
    {
        public bool FirstReadIsStale { get; init; }

        public int Reads { get; private set; }

        public override async Task<int> GetMaxNumberAsync(long projectId)
        {
            var highest = await base.GetMaxNumberAsync(projectId);
            return ++Reads == 1 && FirstReadIsStale ? highest - 1 : highest;
        }
    }
}
