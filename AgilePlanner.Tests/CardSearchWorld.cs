using AgilePlanner.ApiService.Repositories;
using AgilePlanner.ApiService.Repositories.Search;
using AgilePlanner.ApiService.Services;
using AgilePlanner.ApiService.Services.Search;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Account;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

namespace AgilePlanner.Tests;

/// <summary>
/// The cards the search tests run against, shared with the PostgreSQL tests so both prove things
/// about the same data.
/// </summary>
internal static class CardSearchWorld
{
    public static readonly Guid Alice = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    public static readonly Guid Bob = Guid.Parse("00000000-0000-0000-0000-0000000000b0");

    /// <summary>
    /// Noon UTC on 30 October 2026: "today" in every case below.
    /// </summary>
    public static readonly DateTime Now = new(2026, 10, 30, 12, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// AGP and APOL. SEC exists, and must never be reachable.
    /// </summary>
    public static readonly long[] Readable = [1, 2];

    /// <summary>
    /// Each search and the cards it must find, in any order: every field, then groups.
    /// </summary>
    public static TheoryData<string, string[]> Cases => new()
    {
        { "", ["AGP-1", "AGP-2", "AGP-3", "AGP-4", "APOL-1"] },
        { "type:bug", ["AGP-2", "APOL-1"] },
        { "type:bug,story", ["AGP-2", "AGP-3", "APOL-1"] },
        { "-type:bug", ["AGP-1", "AGP-3", "AGP-4"] },
        { "project:APOL", ["APOL-1"] },
        { "project:agp type:epic", ["AGP-1"] },
        { "state:\"in progress\"", ["AGP-2"] },
        { "assignee:me", ["AGP-2", "APOL-1"] },
        { "assignee:bob", ["AGP-3"] },
        { "assignee:bob@example.test", ["AGP-3"] },
        { "assignee:none", ["AGP-1", "AGP-4"] },
        { "assignee:me,none", ["AGP-1", "AGP-2", "AGP-4", "APOL-1"] },
        { "has:assignee", ["AGP-2", "AGP-3", "APOL-1"] },
        { "creator:me", ["AGP-2", "AGP-4"] },
        { "creator:bob", ["AGP-3", "APOL-1"] },
        { "priority:high", ["AGP-2"] },
        { "priority:>=high", ["AGP-2", "APOL-1"] },
        { "priority:<3", ["AGP-3"] },
        { "priority:2..4", ["AGP-2", "AGP-3"] },
        { "-has:priority", ["AGP-1", "AGP-4"] },
        { "points:>=5", ["AGP-3", "APOL-1"] },
        { "estimate:1.5", ["AGP-4"] },
        { "spent:<1", ["AGP-4"] },
        { "sprint:current", ["AGP-2"] },
        { "sprint:\"Sprint 13\"", ["AGP-3"] },
        { "sprint:none", ["AGP-1", "AGP-4", "APOL-1"] },
        { "epic:AGP-1", ["AGP-2"] },
        { "parent:AGP-2", ["AGP-4"] },
        { "ref:AGP-2,APOL-1", ["AGP-2", "APOL-1"] },
        { "tag:regression", ["AGP-2", "AGP-4"] },
        { "tag:regression -tag:wontfix", ["AGP-2"] },
        { "has:tag", ["AGP-2", "AGP-3", "AGP-4"] },
        { "due:<today", ["AGP-2"] },
        { "due:>today", ["AGP-3"] },
        { "due:2026-11-05", ["AGP-3"] },
        { "has:due", ["AGP-2", "AGP-3"] },
        { "created:>=-7d", ["AGP-2", "AGP-4", "APOL-1"] },
        { "created:today", ["AGP-4", "APOL-1"] },
        { "created:2026-10-01..2026-10-10", ["AGP-1", "AGP-3"] },
        // Boundaries on days that have cards: "after today" starts tomorrow, "on or before" a
        // day includes the whole of it.
        { "created:>today", [] },
        { "created:>=today", ["AGP-4", "APOL-1"] },
        { "due:<=2026-10-20", ["AGP-2"] },
        { "due:<2026-10-20", [] },
        { "created:<2026-10-10", ["AGP-1"] },
        { "created:2026-10-10..today", ["AGP-2", "AGP-3", "AGP-4", "APOL-1"] },
        { "completed:2026-10-28", ["AGP-3"] },
        { "title:login", ["AGP-2"] },
        { "description:timeout", ["AGP-2"] },
        { "has:description", ["AGP-2"] },
        { "blockedReason:legal", ["AGP-4"] },
        { "comment:timeout", ["AGP-3"] },
        { "has:comment", ["AGP-3"] },
        { "linked:AGP-3", ["AGP-2"] },
        { "linked:AGP-2", ["AGP-3"] },
        { "has:linked", ["AGP-2", "AGP-3"] },
        { "is:open", ["AGP-1", "AGP-2", "AGP-4", "APOL-1"] },
        { "is:closed", ["AGP-3"] },
        { "is:overdue", ["AGP-2"] },
        { "is:unestimated", ["AGP-1", "AGP-4"] },
        { "is:blocked", ["AGP-4"] },
        { "is:flagged", ["AGP-3"] },
        { "is:blocked,flagged", ["AGP-3", "AGP-4"] },
        { "login", ["AGP-2"] },
        { "AGP-2", ["AGP-2"] },
        { "\"profile page\"", ["AGP-3"] },
        { "-login type:bug", ["APOL-1"] },
        { "type:story OR priority:5", ["AGP-3", "APOL-1"] },
        { "is:open (assignee:me OR creator:bob)", ["AGP-2", "APOL-1"] },
        { "type:bug assignee:me OR type:story", ["AGP-2", "AGP-3", "APOL-1"] },
    };

    /// <summary>
    /// Each sorted search and the cards it must find, in exactly this order.
    /// </summary>
    public static TheoryData<string, string[]> SortCases => new()
    {
        { "sort:-priority", ["APOL-1", "AGP-2", "AGP-3", "AGP-1", "AGP-4"] },
        { "sort:due", ["AGP-2", "AGP-3", "AGP-1", "AGP-4", "APOL-1"] },
        { "sort:-due", ["AGP-3", "AGP-2", "AGP-1", "AGP-4", "APOL-1"] },
        { "sort:ref", ["AGP-1", "AGP-2", "AGP-3", "AGP-4", "APOL-1"] },
        { "sort:-points,title", ["AGP-3", "APOL-1", "AGP-2", "AGP-1", "AGP-4"] },
        { "sort:assignee", ["AGP-2", "APOL-1", "AGP-3", "AGP-1", "AGP-4"] },
    };

    /// <summary>
    /// A search as the service runs it - parsed, resolved for Alice reading AGP and APOL, then
    /// queried - as the refs it finds.
    /// </summary>
    public static async Task<string[]> SearchAsync(ApplicationDbContext db, string text, TimeZoneInfo? zone = null)
    {
        var parsed = SearchQueryParser.Parse(text);
        var resolved = await Resolver(db).ResolveAsync(parsed.Filter, parsed.Spans, Scope(zone));
        var (_, items) = await new CardRepository(db).QueryAsync(new CardSearch
        {
            ProjectIds = Readable,
            Where = resolved.Where,
            Sort = resolved.Sort,
            Limit = 100,
        });
        return [.. items.Select(Ref)];
    }

    public static SearchFilterResolver Resolver(ApplicationDbContext db) => new(
        new ProjectRepository(db),
        new UserRepository(db),
        new SprintRepository(db),
        new CardTypeDefinitionRepository(db),
        new CardRepository(db));

    public static SearchValueSuggester Suggester(ApplicationDbContext db)
    {
        var projects = new ProjectRepository(db);
        var cards = new CardRepository(db);
        return new(
            projects,
            new UserRepository(db),
            new SprintRepository(db),
            new CardTypeCatalog(new CardTypeDefinitionRepository(db), cards, new ProjectGraphCache(projects), TestMapper.Instance),
            cards);
    }

    public static SearchScope Scope(TimeZoneInfo? zone = null) => new(Alice, Readable, zone ?? TimeZoneInfo.Utc, Now);

    private static readonly Dictionary<long, string> Keys = new() { [1] = "AGP", [2] = "APOL", [3] = "SEC" };

    public static string Ref(Card card) => $"{Keys[card.ProjectId]}-{card.Number}";

    public static void Seed(ApplicationDbContext db)
    {
        db.Projects.AddRange(
            new Project { Id = 1, Name = "Planner", Key = "AGP", CreatedByName = "admin" },
            new Project { Id = 2, Name = "Apollo", Key = "APOL", CreatedByName = "admin" },
            new Project { Id = 3, Name = "Secret", Key = "SEC", CreatedByName = "admin" });
        db.Users.AddRange(
            new User { Id = Alice, IdentityProviderId = "a", Email = "alice@example.test", Username = "alice", FirstName = "Alice" },
            new User { Id = Bob, IdentityProviderId = "b", Email = "bob@example.test", Username = "bob", FirstName = "Bob" });
        db.Sprints.AddRange(
            new Sprint { Id = 13, ProjectId = 1, Name = "Sprint 13", IsActive = false, CreatedByName = "admin" },
            new Sprint { Id = 14, ProjectId = 1, Name = "Sprint 14", IsActive = true, CreatedByName = "admin" });

        db.Cards.AddRange(
            Card(1, 1, 1, CardType.Epic, "Checkout rewrite", "admin", Day(10, 1)),
            Card(2, 1, 2, CardType.Bug, "Login fails on Safari", "alice", Day(10, 25), c =>
            {
                c.AssignedUserId = Alice;
                c.Priority = 4;
                c.StoryPoints = 3;
                c.Tags = ["regression"];
                c.SprintId = 14;
                c.EpicId = 1;
                c.DueDate = Day(10, 20);
                c.State = "In progress";
                c.Description = "Timeout after checkout";
            }),
            Card(3, 1, 3, CardType.Story, "Profile page", "bob", Day(10, 10), c =>
            {
                c.AssignedUserId = Bob;
                c.Priority = 2;
                c.StoryPoints = 8;
                c.Tags = ["UX"];
                c.SprintId = 13;
                c.DueDate = Day(11, 5);
                c.CompletedAt = Day(10, 28).AddHours(15);
                c.State = "Closed";
                c.IsFlagged = true;
            }),
            Card(4, 1, 4, CardType.Task, "Write docs", "alice", Day(10, 30).AddHours(3), c =>
            {
                c.Tags = ["wontfix", "Regression"];
                c.IsBlocked = true;
                c.BlockedReason = "Waiting on legal";
                c.AllocatedMinutes = 90;
                c.SpentMinutes = 30;
                c.ParentId = 2;
            }),
            Card(5, 2, 1, CardType.Bug, "Telemetry dropped", "bob", Day(10, 30).AddHours(10), c =>
            {
                c.AssignedUserId = Alice;
                c.Priority = 5;
                c.StoryPoints = 5;
            }),
            Card(6, 3, 1, CardType.Bug, "Secret bug", "alice", Day(10, 30), c =>
            {
                c.AssignedUserId = Alice;
                c.Priority = 5;
            }),
            Card(7, 1, 5, CardType.Task, "Deleted thing", "alice", Day(10, 30), c => c.IsDeleted = true));

        db.Set<CardComment>().AddRange(
            new CardComment { Id = 1, CardId = 3, Body = "Checkout timeout reproduced", CreatedByName = "bob" },
            new CardComment { Id = 2, CardId = 4, Body = "secret deleted note", CreatedByName = "bob", IsDeleted = true });
        // Its own link type, because no migration seeds one and PostgreSQL holds the link to it.
        db.Set<LinkType>().Add(new LinkType { Id = 900, ForwardLabel = "relates to", ReverseLabel = "relates to" });
        db.Set<CardLink>().Add(new CardLink { Id = 1, SourceCardId = 2, TargetCardId = 3, LinkTypeId = 900, CreatedAt = Day(10, 26) });
        db.SaveChanges();
    }

    private static DateTime Day(int month, int day) => new(2026, month, day, 0, 0, 0, DateTimeKind.Utc);

    private static Card Card(
        long id, long projectId, int number, CardType type, string title, string creator, DateTime created,
        Action<Card>? set = null)
    {
        var card = new Card
        {
            Id = id,
            ProjectId = projectId,
            Number = number,
            CardTypeId = (long)type,
            Title = title,
            State = "New",
            CreatedByName = creator,
            CreatedAt = created,
            UpdatedAt = created,
        };
        set?.Invoke(card);
        return card;
    }
}
