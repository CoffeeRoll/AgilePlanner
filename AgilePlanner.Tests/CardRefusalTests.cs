using AgilePlanner.ApiService.Errors;
using AgilePlanner.ApiService.Services;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;

namespace AgilePlanner.Tests;

/// <summary>
/// The card rules a user can break, refused with a code the web client writes in their language.
/// </summary>
/// <remarks>
/// These were InvalidOperationExceptions that each controller caught and passed on as
/// <c>Invalid(ex.Message)</c>. The catch blocks are gone, so a rule now reaches the client only as an
/// ApiErrorException, and one thrown as anything else would be a 500. That is what these pin, for a
/// rule from each place the service checks them: program planning, and the subtask hierarchy.
/// </remarks>
public class CardRefusalTests : IDisposable
{
    private const long ProjectId = 1;

    private readonly ApplicationDbContext _db = InMemoryDb.NewContext(Guid.NewGuid().ToString());

    public void Dispose() => _db.Dispose();

    private CardService NewService() => CardServiceHarness.Build(_db);

    public CardRefusalTests()
    {
        _db.Projects.Add(new Project { Id = ProjectId, Name = "Planner", Key = "AGP", CreatedByName = "tester" });
        _db.SaveChanges();
    }

    private Task<CardDto> AddAsync(CardType type) =>
        NewService().AddAsync(new CreateCardDto { ProjectId = ProjectId, Title = "Item", Type = (int)type }, "tester");

    /// <summary>
    /// The program epic's scope is programs: the rule is the type's setting, and names it.
    /// </summary>
    [Fact]
    public async Task A_program_scoped_type_outside_a_program_is_refused()
    {
        var refused = await Assert.ThrowsAsync<ApiErrorException>(() => AddAsync(CardType.ProgramEpic));

        Assert.Equal("cards.typeOnlyInPrograms", refused.Error.Code);
        Assert.Equal("Program Epic", refused.Error.Args["type"]);
    }

    [Fact]
    public async Task A_card_cannot_be_its_own_parent()
    {
        var card = await AddAsync(CardType.Task);

        var refused = await Assert.ThrowsAsync<ApiErrorException>(
            () => NewService().AssignToParentAsync(card.Id, card.Id));

        Assert.Equal("cards.ownParent", refused.Error.Code);
    }

    /// <summary>
    /// The type names travel as arguments, so the client can write the sentence in any language.
    /// </summary>
    [Fact]
    public async Task A_pairing_the_hierarchy_forbids_names_both_types()
    {
        var epic = await AddAsync(CardType.Epic);
        var task = await AddAsync(CardType.Task);

        var refused = await Assert.ThrowsAsync<ApiErrorException>(
            () => NewService().AssignToParentAsync(epic.Id, task.Id));

        Assert.Equal("cards.cannotParent", refused.Error.Code);
        Assert.Equal("Epic", refused.Error.Args["child"]);
        Assert.Equal("Task", refused.Error.Args["parent"]);
    }
}
