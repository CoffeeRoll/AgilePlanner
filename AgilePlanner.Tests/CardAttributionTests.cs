using AgilePlanner.ApiService.Services;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using System.Reflection;

namespace AgilePlanner.Tests;

/// <summary>
/// Who raised a work item, and the fact that nothing can change it afterwards.
/// </summary>
/// <remarks>
/// It used to be editable: <c>UpdateCardDto</c> carried a creator name and the card editor rendered
/// it as a picker of project members. That is worse than having no record at all. A field labelled
/// "Created by" reads as provenance - the thing you consult when you want to know who asked for
/// something - and one that anybody with edit rights can reassign cannot answer that question while
/// still looking like it does.
///
/// The change is a removal, and removals are the easy thing to undo by accident: re-adding the
/// property to the DTO is a one-line edit that would silently restore the old behaviour, because
/// <c>UpdateAsync</c> maps what it is given. So this pins both halves - the behaviour, and the
/// absence of the field that used to drive it.
/// </remarks>
public class CardAttributionTests : IDisposable
{
    private const long ProjectId = 1;

    private readonly ApplicationDbContext _db = InMemoryDb.NewContext(Guid.NewGuid().ToString());

    public void Dispose() => _db.Dispose();

    private CardService NewService() => CardServiceHarness.Build(_db);

    public CardAttributionTests()
    {
        _db.Projects.Add(new Project
        {
            Id = ProjectId,
            Name = "Planner",
            Key = "AGP",
            CreatedByName = "tester",
        });
        _db.SaveChanges();
    }

    private async Task<CardDto> AddCardAsync(string createdBy) =>
        await NewService().AddAsync(
            new CreateCardDto { ProjectId = ProjectId, Title = "Login fails", Type = (int)CardType.Bug },
            createdBy);

    /// <summary>
    /// A full update of every other field, to prove the creator survives an ordinary edit rather
    /// than one that happens to touch nothing.
    /// </summary>
    private static UpdateCardDto Rewrite(CardDto card) => new()
    {
        Title = "Login fails on Safari",
        Description = "Rewritten",
        Type = (int)card.Type,
        State = "New",
        Priority = 1,
        StoryPoints = 5,
        Tags = ["regression"],
        Color = "#ff0000",
    };

    [Fact]
    public async Task A_new_card_records_the_person_who_created_it()
    {
        var card = await AddCardAsync("alice");

        Assert.Equal("alice", card.CreatedByName);
    }

    /// <summary>
    /// The rule. Editing a card is not a way to change who raised it.
    /// </summary>
    [Fact]
    public async Task Editing_a_card_leaves_the_creator_alone()
    {
        var card = await AddCardAsync("alice");

        var updated = await NewService().UpdateAsync(card.Id, Rewrite(card));

        Assert.NotNull(updated);
        Assert.Equal("Login fails on Safari", updated.Title);
        Assert.Equal("alice", updated.CreatedByName);
        Assert.Equal("alice", _db.Cards.Single().CreatedByName);
    }

    /// <summary>
    /// The structural half. <c>UpdateAsync</c> applies what the DTO carries, so the property's
    /// absence IS the enforcement: adding it back would restore the old behaviour with no other
    /// change and nothing else would fail.
    /// </summary>
    [Fact]
    public void The_update_contract_has_no_way_to_express_a_creator()
    {
        var offending = typeof(UpdateCardDto)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.Name.Contains("CreatedBy", StringComparison.OrdinalIgnoreCase)
                        || p.Name.Contains("Reporter", StringComparison.OrdinalIgnoreCase))
            .Select(p => p.Name)
            .ToList();

        Assert.True(
            offending.Count == 0,
            "UpdateCardDto must not let a caller set the creator, but it exposes: "
                + string.Join(", ", offending));
    }

    /// <summary>
    /// Creation still takes a creator, which is the half that must keep working: making the field
    /// immutable is worthless if it is immutably empty.
    /// </summary>
    [Fact]
    public async Task Two_cards_from_different_people_keep_their_own_creators()
    {
        var first = await AddCardAsync("alice");
        var second = await AddCardAsync("bob");

        await NewService().UpdateAsync(first.Id, Rewrite(first));

        Assert.Equal("alice", (await NewService().GetDtoAsync(first.Id))!.CreatedByName);
        Assert.Equal("bob", (await NewService().GetDtoAsync(second.Id))!.CreatedByName);
    }
}

