using AgilePlanner.ApiService.Services;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;

namespace AgilePlanner.Tests;

/// <summary>
/// The server is the one source of a card's color (AP-27).
/// </summary>
/// <remarks>
/// Each page of the web client used to pick its own color for a card that had none: an epic was the
/// theme's blue on the planning page and purple on the timeline, and blue also read as the Feature
/// type. Now every card carries its type's color, the client shows the card's own color or else
/// that one, and these pin what it is sent.
/// </remarks>
public class CardColorTests : IDisposable
{
    private const long ProjectId = 1;

    private readonly ApplicationDbContext _db = InMemoryDb.NewContext(Guid.NewGuid().ToString());

    public void Dispose() => _db.Dispose();

    private CardService NewService() => CardServiceHarness.Build(_db);

    public CardColorTests()
    {
        _db.Projects.Add(new Project { Id = ProjectId, Name = "Planner", Key = "AGP", CreatedByName = "tester" });
        _db.SaveChanges();
    }

    [Fact]
    public void Epics_are_purple_and_program_epics_a_deeper_purple()
    {
        Assert.Equal("#7E57C2", BuiltInCardTypes.For(CardType.Epic).Color);
        Assert.Equal("#5E35B1", BuiltInCardTypes.For(CardType.ProgramEpic).Color);
    }

    /// <summary>
    /// Two types sharing a color read as one on every page, which is how epics came to look like
    /// features.
    /// </summary>
    [Fact]
    public void No_two_built_in_types_share_a_color()
    {
        var colors = BuiltInCardTypes.All.Select(t => t.Color.ToUpperInvariant()).ToList();
        Assert.Equal(colors.Count, colors.Distinct().Count());
    }

    private async Task<CardDto> AddAsync(CardType type, long? epicId = null, string? color = null) =>
        await NewService().AddAsync(
            new CreateCardDto { ProjectId = ProjectId, Title = type.ToString(), Type = (int)type, EpicId = epicId, Color = color },
            "tester");

    /// <summary>
    /// The tag on a card under an epic is colored by the epic. An epic with no color of its own
    /// sends its type's, so the tag needs no default on the client.
    /// </summary>
    [Fact]
    public async Task A_card_under_an_epic_with_no_color_is_tagged_in_the_epic_type_color()
    {
        var epic = await AddAsync(CardType.Epic);
        var task = await AddAsync(CardType.Task, epic.Id);

        var read = await NewService().GetDtoAsync(task.Id);

        Assert.Null(epic.Color);
        Assert.Equal("#7E57C2", read!.EpicColor);
    }

    [Fact]
    public async Task A_card_under_an_epic_with_a_color_is_tagged_in_that_color()
    {
        var epic = await AddAsync(CardType.Epic, color: "#C62828");
        var task = await AddAsync(CardType.Task, epic.Id);

        var read = await NewService().GetDtoAsync(task.Id);

        Assert.Equal("#C62828", read!.EpicColor);
    }

    [Fact]
    public async Task A_card_with_no_epic_has_no_epic_color()
    {
        var task = await AddAsync(CardType.Task);

        var read = await NewService().GetDtoAsync(task.Id);

        Assert.Null(read!.EpicColor);
    }

    [Fact]
    public async Task Every_card_carries_its_type_color()
    {
        var bug = await AddAsync(CardType.Bug);

        var read = await NewService().GetDtoAsync(bug.Id);

        Assert.Equal(BuiltInCardTypes.For(CardType.Bug).Color, read!.TypeColor);
    }
}
