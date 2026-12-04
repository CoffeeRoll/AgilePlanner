using AgilePlanner.ApiService.Repositories;
using AgilePlanner.ApiService.Services;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using Microsoft.Extensions.Logging.Abstractions;

namespace AgilePlanner.Tests;

/// <summary>
/// Card-to-card links, which are the one relation in the product that deliberately crosses a
/// project boundary.
/// </summary>
/// <remarks>
/// That is what makes them worth pinning. Every other read is scoped to a project the caller was
/// already checked against, so the controller's gate is the whole answer. A link is not: it names
/// a card at each end, and the ends can live in different projects, so a caller entitled to one
/// end is not thereby entitled to see the other. The filtering that handles this lives in the
/// SERVICE rather than the controller, reached through a delegate so that the web identity never
/// enters the service layer - and a delegate that goes unused fails silently, returning
/// everything.
///
/// The validation around creating a link matters for a duller reason: each rejection is the only
/// thing standing between the graph and a shape the UI cannot draw.
/// </remarks>
public class CardLinkTests : IDisposable
{
    private const long Mine = 1, Theirs = 2;

    private readonly ApplicationDbContext _db = InMemoryDb.NewContext(Guid.NewGuid().ToString());

    public void Dispose() => _db.Dispose();

    private CardLinkService NewService() => new(
        new CardLinkRepository(_db),
        new CardRepository(_db),
        new ProjectRepository(_db),
        new LinkTypeService(
            new LinkTypeRepository(_db), NullLogger<LinkTypeService>.Instance, TestMapper.Instance),
        TestMapper.Instance,
        NullLogger<CardLinkService>.Instance);

    public CardLinkTests()
    {
        _db.Projects.AddRange(
            new Project { Id = Mine, Name = "Mine", Key = "MINE", CreatedByName = "tester" },
            new Project { Id = Theirs, Name = "Theirs", Key = "THEM", CreatedByName = "tester" });
        _db.Set<LinkType>().Add(new LinkType
        {
            Id = 1,
            ForwardLabel = "Blocks",
            ReverseLabel = "Is blocked by",
            IsBuiltIn = true,
        });
        _db.SaveChanges();
    }

    private Card AddCard(long projectId, int number, string title = "Card")
    {
        var card = new Card
        {
            ProjectId = projectId,
            Number = number,
            Title = title,
            CreatedByName = "tester",
        };
        _db.Cards.Add(card);
        _db.SaveChanges();
        return card;
    }

    private async Task<CardLinkDto?> Link(Card source, Card target, long linkTypeId = 1) =>
        await NewService().AddAsync(new CreateCardLinkDto
        {
            SourceCardId = source.Id,
            TargetCardId = target.Id,
            LinkTypeId = linkTypeId,
        });

    /// <summary>
    /// The delegate the controller supplies: the caller can see <paramref name="projectIds"/> and
    /// nothing else. Passing null instead means internal use with no filtering.
    /// </summary>
    private static Func<long, Task<bool>> CanSee(params long[] projectIds) =>
        id => Task.FromResult(projectIds.Contains(id));

    // ---- creating ----------------------------------------------------------------------------

    [Fact]
    public async Task A_link_records_both_ends_with_their_project_qualified_refs()
    {
        var source = AddCard(Mine, 42, "Source");
        var target = AddCard(Mine, 43, "Target");

        var link = await Link(source, target);

        Assert.NotNull(link);
        Assert.Equal("MINE-42", link.SourceRef);
        Assert.Equal("MINE-43", link.TargetRef);
        Assert.Equal("Source", link.SourceTitle);
        Assert.Equal("Target", link.TargetTitle);
    }

    /// <summary>
    /// The point of the feature: a link may name a card in another project, and the ref says which.
    /// </summary>
    [Fact]
    public async Task A_link_may_cross_projects()
    {
        var link = await Link(AddCard(Mine, 1), AddCard(Theirs, 9));

        Assert.NotNull(link);
        Assert.Equal("MINE-1", link.SourceRef);
        Assert.Equal("THEM-9", link.TargetRef);
    }

    [Fact]
    public async Task A_card_cannot_be_linked_to_itself()
    {
        var card = AddCard(Mine, 1);

        Assert.Null(await Link(card, card));
    }

    [Fact]
    public async Task A_link_to_a_card_that_does_not_exist_is_refused()
    {
        var card = AddCard(Mine, 1);

        var link = await NewService().AddAsync(new CreateCardLinkDto
        {
            SourceCardId = card.Id,
            TargetCardId = 9999,
            LinkTypeId = 1,
        });

        Assert.Null(link);
    }

    /// <summary>
    /// The type carries the labels the UI reads the link by, so a link with no type is a link that
    /// cannot be described.
    /// </summary>
    [Fact]
    public async Task A_link_of_an_unknown_type_is_refused()
        => Assert.Null(await Link(AddCard(Mine, 1), AddCard(Mine, 2), linkTypeId: 404));

    [Fact]
    public async Task The_same_pair_cannot_be_linked_twice()
    {
        var source = AddCard(Mine, 1);
        var target = AddCard(Mine, 2);
        await Link(source, target);

        Assert.Null(await Link(source, target));
    }

    /// <summary>
    /// A link is one relation, not two: "A blocks B" and "B is blocked by A" are the same edge read
    /// from either end. Allowing the reverse would draw both on each card.
    /// </summary>
    [Fact]
    public async Task Linking_the_same_pair_backwards_is_still_a_duplicate()
    {
        var source = AddCard(Mine, 1);
        var target = AddCard(Mine, 2);
        await Link(source, target);

        Assert.Null(await Link(target, source));
    }

    // ---- reading -----------------------------------------------------------------------------

    [Fact]
    public async Task A_cards_links_are_found_from_either_end()
    {
        var source = AddCard(Mine, 1);
        var target = AddCard(Mine, 2);
        await Link(source, target);
        var svc = NewService();

        Assert.Single(await svc.GetForCardAsync(source.Id, CanSee(Mine)));
        Assert.Single(await svc.GetForCardAsync(target.Id, CanSee(Mine)));
    }

    /// <summary>
    /// The rule this file exists for. Being able to see one end of a link is not permission to see
    /// the other, so a link whose far end sits in a project the caller has no access to is not
    /// shown at all - not shown redacted, which would still disclose that the card exists.
    /// </summary>
    [Fact]
    public async Task A_link_into_a_project_the_caller_cannot_see_is_hidden()
    {
        var mine = AddCard(Mine, 1);
        await Link(mine, AddCard(Theirs, 9, "Their secret"));

        var visible = await NewService().GetForCardAsync(mine.Id, CanSee(Mine));

        Assert.Empty(visible);
    }

    [Fact]
    public async Task The_same_link_is_shown_to_a_caller_who_can_see_both_projects()
    {
        var mine = AddCard(Mine, 1);
        await Link(mine, AddCard(Theirs, 9));

        var visible = await NewService().GetForCardAsync(mine.Id, CanSee(Mine, Theirs));

        Assert.Single(visible);
    }

    /// <summary>
    /// Filtering is per link, so one hidden neighbour must not take the visible ones with it.
    /// </summary>
    [Fact]
    public async Task Hiding_one_link_leaves_the_others_visible()
    {
        var mine = AddCard(Mine, 1);
        await Link(mine, AddCard(Mine, 2));
        await Link(mine, AddCard(Theirs, 9));

        var visible = await NewService().GetForCardAsync(mine.Id, CanSee(Mine));

        Assert.Equal("MINE-2", Assert.Single(visible).TargetRef);
    }

    /// <summary>
    /// Null means an internal caller with no principal to check, which must not be read as
    /// "nobody can see anything".
    /// </summary>
    [Fact]
    public async Task No_filter_means_no_filtering_rather_than_everything_hidden()
    {
        var mine = AddCard(Mine, 1);
        await Link(mine, AddCard(Theirs, 9));

        Assert.Single(await NewService().GetForCardAsync(mine.Id, canAccessProject: null));
    }

    /// <summary>
    /// Cards are archived rather than deleted, so the link row outlives the card at its far end.
    /// It is dropped rather than rendered against a card that is no longer there.
    /// </summary>
    [Fact]
    public async Task A_link_to_an_archived_card_is_dropped()
    {
        var mine = AddCard(Mine, 1);
        var gone = AddCard(Mine, 2);
        await Link(mine, gone);

        gone.IsDeleted = true;
        _db.SaveChanges();

        Assert.Empty(await NewService().GetForCardAsync(mine.Id, CanSee(Mine)));
    }

    [Fact]
    public async Task A_card_with_no_links_returns_an_empty_list()
        => Assert.Empty(await NewService().GetForCardAsync(AddCard(Mine, 1).Id, CanSee(Mine)));

    // ---- resolving the owning project ---------------------------------------------------------

    /// <summary>
    /// How the controller finds the project to check before deleting a link. A cross-project link
    /// has two, and both are reported so neither end can be unlinked by someone entitled to
    /// neither.
    /// </summary>
    [Fact]
    public async Task A_cross_project_link_reports_both_of_its_projects()
    {
        var link = await Link(AddCard(Mine, 1), AddCard(Theirs, 9));

        var projects = await NewService().GetProjectIdsForLinkAsync(link!.Id);

        Assert.Equal([Mine, Theirs], projects.Order());
    }

    [Fact]
    public async Task A_link_inside_one_project_reports_it_once()
    {
        var link = await Link(AddCard(Mine, 1), AddCard(Mine, 2));

        Assert.Equal([Mine], await NewService().GetProjectIdsForLinkAsync(link!.Id));
    }

    [Fact]
    public async Task A_link_that_does_not_exist_reports_no_projects()
        => Assert.Empty(await NewService().GetProjectIdsForLinkAsync(9999));

    [Fact]
    public async Task A_link_can_be_deleted()
    {
        var link = await Link(AddCard(Mine, 1), AddCard(Mine, 2));
        var svc = NewService();

        Assert.True(await svc.DeleteAsync(link!.Id));
        Assert.False(await svc.DeleteAsync(link.Id));
    }

    [Fact]
    public async Task A_link_is_reversed_and_retyped_in_place()
    {
        _db.Set<LinkType>().Add(new LinkType { Id = 2, ForwardLabel = "Enables", ReverseLabel = "Is enabled by", IsBuiltIn = true });
        _db.SaveChanges();
        var first = AddCard(Mine, 1, "First");
        var second = AddCard(Mine, 2, "Second");
        var link = await Link(first, second);

        var changed = await NewService().UpdateAsync(link!.Id, new UpdateCardLinkDto { LinkTypeId = 2, Reverse = true });

        Assert.Equal((link.Id, second.Id, first.Id, 2L), (changed!.Id, changed.SourceCardId, changed.TargetCardId, changed.LinkTypeId));
        Assert.Equal(("MINE-2", "MINE-1"), (changed.SourceRef, changed.TargetRef));
        Assert.Equal((second.Id, first.Id), await NewService().GetEndsAsync(link.Id));
    }

    [Fact]
    public async Task A_link_is_not_changed_to_a_type_that_does_not_exist()
    {
        var link = await Link(AddCard(Mine, 1), AddCard(Mine, 2));

        Assert.Null(await NewService().UpdateAsync(link!.Id, new UpdateCardLinkDto { LinkTypeId = 404 }));
        Assert.Null(await NewService().UpdateAsync(9999, new UpdateCardLinkDto { LinkTypeId = 1 }));
        Assert.Null(await NewService().GetEndsAsync(9999));
    }
}
