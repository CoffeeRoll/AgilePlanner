using AgilePlanner.ApiService.Errors;
using AgilePlanner.ApiService.Repositories;
using AgilePlanner.ApiService.Services;
using AgilePlanner.ApiService.Services.Dependencies;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.Extensions.Logging.Abstractions;

namespace AgilePlanner.Tests;

/// <summary>
/// What each scope of the dependency graph holds, and what a caller who cannot see a project is
/// shown of it (Specs/DependencyGraph.md, "What a scope holds" and "The graph").
/// </summary>
public class DependencyGraphServiceTests : IDisposable
{
    private const long Mine = 1, Theirs = 2, Hidden = 3;
    private const long WorkType = 0, Epic = 3;
    private const long Blocks = 1, RelatesTo = 3;

    private readonly ApplicationDbContext _db = InMemoryDb.NewContext(Guid.NewGuid().ToString());
    private int _number;

    public void Dispose() => _db.Dispose();

    public DependencyGraphServiceTests()
    {
        _db.HierarchyLevels.AddRange(BuiltInHierarchyLevels.All.Select(l => new HierarchyLevel
        {
            Id = l.Id, Name = l.Name, NameKey = l.NameKey, Rank = l.Rank,
        }));
        _db.CardTypeDefinitions.AddRange(BuiltInCardTypes.Rows.Select(t => new CardTypeDefinition
        {
            Id = t.Id, Name = t.Name, NameKey = t.NameKey, Color = t.Color, IsBuiltIn = true, LevelId = t.LevelId,
            TimelineMarker = t.TimelineMarker, Scope = t.Scope, Plannable = t.Plannable, RollUpCompletion = t.RollUpCompletion,
            ChildrenWithinDates = t.ChildrenWithinDates, IsRetired = t.IsRetired, SortOrder = t.SortOrder,
        }));
        _db.Projects.AddRange(
            new Project { Id = Mine, Name = "Checkout", Key = "CHK", CreatedByName = "tester" },
            new Project { Id = Theirs, Name = "Payments", Key = "PAY", CreatedByName = "tester" },
            new Project { Id = Hidden, Name = "Secret", Key = "SEC", CreatedByName = "tester" });
        _db.Set<LinkType>().AddRange(
            new LinkType { Id = Blocks, ForwardLabel = "Blocks", ReverseLabel = "Is blocked by", IsBuiltIn = true, SetsOrder = true },
            new LinkType { Id = RelatesTo, ForwardLabel = "Relates to", ReverseLabel = "Relates to", IsBuiltIn = true });
        _db.SaveChanges();
    }

    private DependencyGraphService NewService()
    {
        var projects = new ProjectRepository(_db);
        var cards = new CardRepository(_db);
        return new DependencyGraphService(
            cards,
            new CardLinkRepository(_db),
            new SprintRepository(_db),
            projects,
            new UserRepository(_db),
            new CardTypeCatalog(new CardTypeDefinitionRepository(_db), cards, new ProjectGraphCache(projects), TestMapper.Instance),
            new LinkTypeService(new LinkTypeRepository(_db), NullLogger<LinkTypeService>.Instance, TestMapper.Instance),
            TestMapper.Instance);
    }

    private static Task<bool> NotHidden(long projectId) => Task.FromResult(projectId != Hidden);

    private Sprint Sprint(string name, int week, long projectId = Mine, SprintStatus status = SprintStatus.Planned)
    {
        var sprint = new Sprint
        {
            ProjectId = projectId,
            Name = name,
            Status = status,
            StartDate = new DateTime(2026, 12, 7).AddDays(7 * week),
            EndDate = new DateTime(2026, 12, 7).AddDays(7 * week + 6),
            CreatedByName = "tester",
        };
        _db.Sprints.Add(sprint);
        _db.SaveChanges();
        return sprint;
    }

    private Card Card(string title, long projectId = Mine, Sprint? sprint = null, long type = WorkType, Card? parent = null, bool done = false)
    {
        var card = new Card
        {
            ProjectId = projectId,
            Number = ++_number,
            Title = title,
            CardTypeId = type,
            SprintId = sprint?.Id,
            ParentId = parent?.Id,
            CompletedAt = done ? DateTime.UtcNow : null,
            CreatedByName = "tester",
        };
        _db.Cards.Add(card);
        _db.SaveChanges();
        return card;
    }

    private CardLink Link(Card from, Card to, long type = Blocks)
    {
        var link = new CardLink { SourceCardId = from.Id, TargetCardId = to.Id, LinkTypeId = type, CreatedAt = DateTime.UtcNow };
        _db.CardLinks.Add(link);
        _db.SaveChanges();
        return link;
    }

    [Fact]
    public async Task A_sprint_shows_its_linked_cards_lists_the_rest_and_brings_in_the_other_ends()
    {
        var now = Sprint("Sprint 15", week: 0, status: SprintStatus.Active);
        var next = Sprint("Sprint 16", week: 1);
        var cart = Card("Cart totals", sprint: now);
        var tax = Card("Tax rules", sprint: now);
        var page = Card("Checkout page", sprint: now);
        var promo = Card("Promo codes", sprint: now);
        var fraud = Card("Fraud check", sprint: next);
        Link(tax, cart);
        Link(cart, page);
        var late = Link(fraud, page);

        var graph = await NewService().GetAsync(Mine, "sprint", now.Id, null, NotHidden);

        Assert.Equal(("sprint", "Sprint 15"), (graph.Scope.Kind, graph.Scope.Title));
        var byTitle = graph.Cards.ToDictionary(c => c.Title);
        Assert.Equal(["Cart totals", "Checkout page", "Fraud check", "Promo codes", "Tax rules"], byTitle.Keys.Order());
        Assert.True(byTitle["Promo codes"].Listed);
        Assert.False(byTitle["Fraud check"].InScope);
        Assert.Equal("CHK-5", byTitle["Fraud check"].Ref);
        Assert.Equal(3, graph.Links.Count);
        Assert.Equal((3, 1, false), (graph.LinkedTotal, graph.ListedTotal, graph.Truncated));
        Assert.Equal(["Sprint 15", "Sprint 16"], graph.Sprints.OrderBy(s => s.Ordinal).Select(s => s.Name));

        // Two pairs inside the sprint, one prerequisite in the next sprint, and a chain of three.
        Assert.Equal(
            [(DependencyChecks.SameSprint, tax.Id), (DependencyChecks.SameSprint, cart.Id), (DependencyChecks.OutOfOrder, fraud.Id)],
            graph.Problems.Select(p => (p.Kind, p.CardIds[0])).OrderBy(p => p.Item1 == DependencyChecks.OutOfOrder).ToList());
        Assert.Equal([late.Id], graph.Problems.Single(p => p.Kind == DependencyChecks.OutOfOrder).LinkIds);
        Assert.Equal(3, graph.LongestChain);
    }

    [Fact]
    public async Task A_container_holds_everything_under_it_but_not_itself()
    {
        var epic = Card("Checkout", type: Epic);
        var feature = Card("Tax", type: Epic, parent: epic);
        var story = Card("Rates", parent: feature);
        var direct = Card("Basket", parent: epic);
        var elsewhere = Card("Elsewhere");
        Link(story, direct);
        Link(elsewhere, epic);

        var graph = await NewService().GetAsync(Mine, "container", epic.Id, null, NotHidden);

        Assert.Equal(["Basket", "Rates", "Tax"], graph.Cards.Select(c => c.Title).Order());
        Assert.True(graph.Cards.Single(c => c.Title == "Tax").Listed);
        Assert.Single(graph.Links);
    }

    [Fact]
    public async Task The_backlog_is_the_open_work_in_no_sprint()
    {
        var sprint = Sprint("Sprint 15", week: 0);
        Card("Open");
        Card("Done", done: true);
        Card("Planned", sprint: sprint);
        Card("An epic", type: Epic);

        var graph = await NewService().GetAsync(Mine, "backlog", 99, null, NotHidden);

        Assert.Equal(["Open"], graph.Cards.Select(c => c.Title));
        Assert.Null(graph.Scope.Id);
        Assert.Null(graph.LongestChain);
    }

    [Fact]
    public async Task All_is_the_backlog_and_every_sprint_not_completed()
    {
        var old = Sprint("Sprint 14", week: -1, status: SprintStatus.Completed);
        var now = Sprint("Sprint 15", week: 0, status: SprintStatus.Active);
        var next = Sprint("Sprint 16", week: 1);
        var shipped = Card("Shipped", sprint: old, done: true);
        var cart = Card("Cart totals", sprint: now);
        Card("Receipt", sprint: next, done: true);
        Card("Open");
        Card("Done", done: true);
        Card("An epic", type: Epic);
        Link(shipped, cart);

        var graph = await NewService().GetAsync(Mine, "all", null, null, NotHidden);

        Assert.Equal(("all", (long?)null), (graph.Scope.Kind, graph.Scope.Id));
        // A completed sprint's card comes in only as the other end of a link.
        Assert.Equal(["Cart totals", "Open", "Receipt", "Shipped"], graph.Cards.Select(c => c.Title).Order());
        Assert.False(graph.Cards.Single(c => c.Title == "Shipped").InScope);
        Assert.Null(graph.LongestChain);
    }

    [Fact]
    public async Task Every_open_sprint_of_the_project_comes_back_even_an_empty_one()
    {
        Sprint("Sprint 14", week: -1, status: SprintStatus.Completed);
        var now = Sprint("Sprint 15", week: 0, status: SprintStatus.Active);
        Sprint("Sprint 16", week: 1);
        Sprint("Sprint 17", week: 2);
        Sprint("Theirs", week: 1, projectId: Theirs);
        Card("Cart totals", sprint: now);

        var graph = await NewService().GetAsync(Mine, "backlog", null, null, NotHidden);

        Assert.Equal(
            [("Sprint 15", 1), ("Sprint 16", 2), ("Sprint 17", 3)],
            graph.Sprints.OrderBy(s => s.Ordinal).Select(s => (s.Name, s.Ordinal)).ToList());
    }

    [Fact]
    public async Task A_card_reaches_as_far_as_its_depth_and_counts_what_lies_past_it()
    {
        var a = Card("A");
        var b = Card("B");
        var c = Card("C");
        var d = Card("D");
        Link(a, b);
        Link(b, c, RelatesTo);
        Link(d, c);

        var one = await NewService().GetAsync(Mine, "card", a.Id, 1, NotHidden);
        Assert.Equal(["A", "B"], one.Cards.Select(x => x.Title).Order());
        Assert.Equal(1, one.Cards.Single(x => x.Title == "B").HiddenLinks);
        Assert.All(one.Cards, x => Assert.True(x.InScope));

        var three = await NewService().GetAsync(Mine, "card", a.Id, 3, NotHidden);
        Assert.Equal(["A", "B", "C", "D"], three.Cards.Select(x => x.Title).Order());
        Assert.Equal(3, three.Links.Count);
        Assert.Equal(3, three.Scope.Depth);

        // Depth is held to 1..3.
        Assert.Equal(3, (await NewService().GetAsync(Mine, "card", a.Id, 9, NotHidden)).Scope.Depth);
    }

    [Fact]
    public async Task A_link_into_a_project_the_caller_cannot_see_is_left_out_with_its_card()
    {
        var sprint = Sprint("Sprint 15", week: 0);
        var mine = Card("Mine", sprint: sprint);
        var theirs = Card("Theirs", projectId: Theirs);
        var secret = Card("Secret", projectId: Hidden);
        Link(theirs, mine);
        Link(secret, mine);

        var graph = await NewService().GetAsync(Mine, "sprint", sprint.Id, null, NotHidden);

        Assert.Equal(["Mine", "Theirs"], graph.Cards.Select(c => c.Title).Order());
        Assert.Equal("PAY-2", graph.Cards.Single(c => c.Title == "Theirs").Ref);
        Assert.Single(graph.Links);
    }

    [Fact]
    public async Task A_link_to_an_archived_card_is_left_out()
    {
        var sprint = Sprint("Sprint 15", week: 0);
        var mine = Card("Mine", sprint: sprint);
        var gone = Card("Gone");
        gone.IsDeleted = true;
        _db.SaveChanges();
        Link(gone, mine);

        var graph = await NewService().GetAsync(Mine, "sprint", sprint.Id, null, NotHidden);

        Assert.True(Assert.Single(graph.Cards).Listed);
        Assert.Empty(graph.Links);
    }

    [Theory]
    [InlineData(null, 400)]
    [InlineData("program", 400)]
    [InlineData("sprint", 404)]
    [InlineData("card", 404)]
    public async Task An_unknown_scope_or_one_outside_the_project_is_refused(string? scope, int status)
    {
        var theirSprint = Sprint("Theirs", week: 0, projectId: Theirs);
        var theirCard = Card("Theirs", projectId: Theirs);
        var id = scope == "sprint" ? theirSprint.Id : theirCard.Id;

        var refused = await Assert.ThrowsAsync<ApiErrorException>(() => NewService().GetAsync(Mine, scope, id, null, NotHidden));

        Assert.Equal(status, refused.Status);
    }

    [Fact]
    public async Task A_long_list_is_cut_at_its_limit_and_says_so()
    {
        for (var i = 0; i < DependencyGraphService.ListLimit + 3; i++)
        {
            _db.Cards.Add(new Card { ProjectId = Mine, Number = ++_number, Title = $"Card {i}", CreatedByName = "tester" });
        }
        _db.SaveChanges();

        var graph = await NewService().GetAsync(Mine, "backlog", null, null, NotHidden);

        Assert.Equal(DependencyGraphService.ListLimit, graph.Cards.Count);
        Assert.Equal((DependencyGraphService.ListLimit + 3, true), (graph.ListedTotal, graph.Truncated));
    }

    [Fact]
    public async Task A_graph_past_its_limit_keeps_the_most_linked_cards()
    {
        var hub = Card("Hub");
        for (var i = 0; i < DependencyGraphService.GraphLimit + 1; i++)
        {
            var spoke = new Card { ProjectId = Mine, Number = ++_number, Title = $"Spoke {i}", CreatedByName = "tester" };
            _db.Cards.Add(spoke);
            _db.SaveChanges();
            _db.CardLinks.Add(new CardLink { SourceCardId = hub.Id, TargetCardId = spoke.Id, LinkTypeId = RelatesTo });
        }
        _db.SaveChanges();

        var graph = await NewService().GetAsync(Mine, "backlog", null, null, NotHidden);

        Assert.True(graph.Truncated);
        Assert.Equal(DependencyGraphService.GraphLimit + 2, graph.LinkedTotal);
        Assert.Contains(graph.Cards, c => c.Title == "Hub");
        // Every link touches the hub, which is kept, so every spoke is still drawn at its end.
        Assert.Equal(DependencyGraphService.GraphLimit + 1, graph.Links.Count);
    }

    [Fact]
    public async Task Problem_counts_land_on_every_open_sprint_a_problem_touches()
    {
        var done = Sprint("Sprint 14", week: -1, status: SprintStatus.Completed);
        var now = Sprint("Sprint 15", week: 0, status: SprintStatus.Active);
        var next = Sprint("Sprint 16", week: 1);
        var quiet = Sprint("Sprint 17", week: 2);
        var a = Card("A", sprint: now);
        var b = Card("B", sprint: now);
        var c = Card("C", sprint: next);
        var old = Card("Old", sprint: done, done: true);
        Card("Alone", sprint: quiet);
        Link(a, b);
        Link(c, a);
        Link(old, c);

        var counts = await NewService().GetProblemCountsAsync(Mine, NotHidden);

        Assert.Equal(
            [(now.Id, 1, 1), (next.Id, 1, 0)],
            counts.OrderBy(x => x.SprintId).Select(x => (x.SprintId, x.Errors, x.Warnings)).ToList());
    }
}
