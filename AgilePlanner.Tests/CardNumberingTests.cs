using AgilePlanner.ApiService.Repositories;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

namespace AgilePlanner.Tests;

/// <summary>
/// How new cards are numbered. What happens when two are numbered at once needs a real database,
/// and is in <see cref="CardNumberingPostgresTests"/>.
/// </summary>
public class CardNumberingTests : IDisposable
{
    private readonly ApplicationDbContext _db = InMemoryDb.NewContext(Guid.NewGuid().ToString());

    public void Dispose() => _db.Dispose();

    /// <summary>
    /// A deleted card's number is never given out again: a ref somebody kept must not start
    /// opening a different card.
    /// </summary>
    [Fact]
    public async Task New_cards_follow_the_highest_number_the_project_ever_had()
    {
        _db.Cards.AddRange(
            Card(projectId: 1, number: 1),
            Card(projectId: 1, number: 2),
            Card(projectId: 1, number: 3, deleted: true),
            Card(projectId: 2, number: 40));
        await _db.SaveChangesAsync(TestContext.Current.CancellationToken);
        var first = Card(projectId: 1, number: 0);
        var second = Card(projectId: 1, number: 0);

        await new CardRepository(_db).AddNumberedAsync(1, [first, second]);

        Assert.Equal((4, 5), (first.Number, second.Number));
    }

    [Fact]
    public async Task A_project_with_no_cards_starts_at_one()
    {
        var card = Card(projectId: 7, number: 0);

        await new CardRepository(_db).AddNumberedAsync(7, [card]);

        Assert.Equal(1, card.Number);
    }

    private static Card Card(long projectId, int number, bool deleted = false) => new()
    {
        ProjectId = projectId,
        Number = number,
        CardTypeId = (long)CardType.Task,
        Title = "A card",
        State = "New",
        CreatedByName = "admin",
        IsDeleted = deleted,
    };
}
