using AgilePlanner.ApiService.Repositories;
using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.ApiService.Resources;
using AgilePlanner.ApiService.Services;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Account;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.PluginSdk;
using Microsoft.Extensions.Logging.Abstractions;

namespace AgilePlanner.Tests;

/// <summary>
/// A project, the real repositories over an in-memory database, and the import and export services
/// wired to them (Specs/ImportExport.md).
/// </summary>
/// <remarks>
/// The services are built from the REAL repositories rather than fakes on purpose. What these tests
/// are about is resolution against a target project - which sprint names exist, who is a member,
/// which titles collide - so a fake that answers those questions the way the test expects would be
/// testing the test.
/// </remarks>
internal sealed class TaskTransferFixture : IDisposable
{
    internal const long TaskType = (long)CardType.Task;
    internal const long BugType = (long)CardType.Bug;
    internal const long EpicType = (long)CardType.Epic;

    internal ApplicationDbContext Db { get; }
    internal Project Project { get; }

    private readonly List<ICardFieldContributor> _contributors = [];
    private readonly Dictionary<string, Guid> _users = new(StringComparer.OrdinalIgnoreCase);

    internal TaskTransferFixture(string key = "AGP", string name = "AgilePlanner")
    {
        Db = InMemoryDb.NewContext(Guid.NewGuid().ToString());
        Project = new Project { Name = name, Key = key, CreatedByName = "tester" };
        Db.Projects.Add(Project);
        Db.LinkTypes.AddRange(
            new LinkType { ForwardLabel = "blocks", ReverseLabel = "blocked by", IsBuiltIn = true },
            new LinkType { ForwardLabel = "relates to", ReverseLabel = "relates to", IsBuiltIn = true });

        // The built-ins as ROWS, mirroring the migration seed. Several repository queries filter on
        // the definition table rather than on the enum ("is this type schedulable / work"), so
        // without these the backlog and epic scopes come back empty and nothing says why.
        Db.CardTypeDefinitions.AddRange(BuiltInCardTypes.Rows.Select(t => new CardTypeDefinition
        {
            Id = t.Id,
            Name = t.Name,
            NameKey = t.NameKey,
            Color = t.Color,
            IsBuiltIn = true,
            LevelId = t.LevelId,
            TimelineMarker = t.TimelineMarker,
            Scope = t.Scope,
            Plannable = t.Plannable,
            RollUpCompletion = t.RollUpCompletion,
            ChildrenWithinDates = t.ChildrenWithinDates,
            IsRetired = t.IsRetired,
            SortOrder = t.SortOrder,
        }));
        Db.SaveChanges();
    }

    /// <summary>
    /// A second project in the SAME database, so a move between projects can be tested the
    /// way it actually happens: one export, a different target.
    /// </summary>
    internal Project AddProject(string key, string name)
    {
        var project = new Project { Name = name, Key = key, CreatedByName = "tester" };
        Db.Projects.Add(project);
        Db.SaveChanges();
        return project;
    }

    public void Dispose() => Db.Dispose();

    // ---- seeding ----

    internal Sprint AddSprint(string name, bool active = false, long? projectId = null)
    {
        var sprint = new Sprint
        {
            ProjectId = projectId ?? Project.Id,
            Name = name,
            IsActive = active,
            Status = active ? SprintStatus.Active : SprintStatus.Planned,
            CreatedByName = "tester",
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        };
        Db.Sprints.Add(sprint);
        Db.SaveChanges();
        return sprint;
    }

    internal Guid AddMember(string email, long? projectId = null)
    {
        if (!_users.TryGetValue(email, out var userId))
        {
            userId = Guid.NewGuid();
            Db.Users.Add(new User
            {
                Id = userId,
                Username = email,
                Email = email,
                IdentityProviderId = userId.ToString(),
            });
            _users[email] = userId;
        }
        Db.Add(new ProjectMember { ProjectId = projectId ?? Project.Id, UserId = userId, Role = ProjectRole.Member });
        Db.SaveChanges();
        return userId;
    }

    internal Card AddCard(
        string title,
        long typeId = TaskType,
        string state = "New",
        long? sprintId = null,
        long? epicId = null,
        long? parentId = null,
        Guid? assignedUserId = null,
        int? storyPoints = null,
        string? description = null,
        long? projectId = null,
        string? pluginState = null)
    {
        var project = projectId ?? Project.Id;
        var number = Db.Cards.Where(c => c.ProjectId == project).Select(c => c.Number).ToList();
        var card = new Card
        {
            ProjectId = project,
            Number = (number.Count == 0 ? 0 : number.Max()) + 1,
            Title = title,
            Description = description,
            CardTypeId = typeId,
            State = state,
            SprintId = sprintId,
            EpicId = epicId,
            ParentId = parentId,
            AssignedUserId = assignedUserId,
            StoryPoints = storyPoints,
            CreatedByName = "Original Author",
            CreatedAt = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc),
            UpdatedAt = DateTime.UtcNow,
            PluginState = pluginState is null ? null : System.Text.Json.JsonDocument.Parse(pluginState),
        };
        Db.Cards.Add(card);
        Db.SaveChanges();
        return card;
    }

    internal void AddComment(long cardId, string body, string author)
    {
        Db.CardComments.Add(new CardComment
        {
            CardId = cardId,
            Body = body,
            CreatedByName = author,
            CreatedAt = new DateTime(2026, 2, 2, 0, 0, 0, DateTimeKind.Utc),
            UpdatedAt = DateTime.UtcNow,
        });
        Db.SaveChanges();
    }

    internal void AddLink(long sourceCardId, long targetCardId, string forwardLabel = "blocks")
    {
        var type = Db.LinkTypes.First(t => t.ForwardLabel == forwardLabel);
        Db.CardLinks.Add(new CardLink
        {
            SourceCardId = sourceCardId,
            TargetCardId = targetCardId,
            LinkTypeId = type.Id,
            CreatedAt = DateTime.UtcNow,
        });
        Db.SaveChanges();
    }

    /// <summary>
    /// Attaches an external resource to a card through the graph, the way the resource
    /// service does: a node for the card, a node for the resource, and an edge between them.
    /// </summary>
    internal void AddResource(Card card, string provider, string kind, string uri, string? url = null)
    {
        var subject = Db.ResourceRefs.FirstOrDefault(r => r.ProjectId == card.ProjectId && r.Uri == CardUri(card.Id));
        if (subject is null)
        {
            subject = new ResourceRef
            {
                ProjectId = card.ProjectId,
                Provider = "card",
                Kind = "card",
                Uri = CardUri(card.Id),
                Title = card.Title,
                CreatedByName = "tester",
            };
            Db.ResourceRefs.Add(subject);
        }
        var target = new ResourceRef
        {
            ProjectId = card.ProjectId,
            Provider = provider,
            Kind = kind,
            Uri = uri,
            Url = url,
            Title = kind,
            CreatedByName = "tester",
        };
        Db.ResourceRefs.Add(target);
        Db.SaveChanges();

        Db.ResourceLinks.Add(new ResourceLink
        {
            SourceRefId = subject.Id,
            TargetRefId = target.Id,
            Relation = "references",
            CreatedByName = "tester",
        });
        Db.SaveChanges();
    }

    internal static string CardUri(long cardId) => $"agileplanner://card/{cardId}";

    /// <summary>
    /// Declares a plugin's card fields, which is what makes its data storable here.
    /// </summary>
    internal void AddContributor(string key, params string[] fieldKeys) =>
        _contributors.Add(new FakeContributor(key, fieldKeys));

    // ---- the services under test ----

    internal TaskExportService Export() => new(
        new CardRepository(Db),
        new ProjectRepository(Db),
        new SprintRepository(Db),
        new CommentRepository(Db),
        new ChecklistRepository(Db),
        new CardLinkRepository(Db),
        new LinkTypeRepository(Db),
        new UserRepository(Db),
        new ResourceRepository(Db),
        Catalog(),
        PluginState(),
        TestMapper.Instance);

    internal TaskImportService Import() => ImportOn(Db, _contributors);

    /// <summary>
    /// The import service over any database, for a test that needs a real one.
    /// </summary>
    /// <param name="db">The database to import into.</param>
    /// <param name="contributors">The plugins whose card fields are installed there.</param>
    /// <param name="scopeEvents">Where sprint scope changes are recorded, for a test that needs that to fail.</param>
    internal static TaskImportService ImportOn(
        ApplicationDbContext db,
        IReadOnlyList<ICardFieldContributor>? contributors = null,
        ISprintScopeEventRepository? scopeEvents = null) => new(
        new CardRepository(db),
        new ProjectRepository(db),
        new SprintRepository(db),
        CardServiceHarness.Changes(db, scopeEvents: scopeEvents),
        new PlannerTransaction(db),
        new CommentRepository(db),
        new ChecklistRepository(db),
        new CardLinkRepository(db),
        new LinkTypeRepository(db),
        new WorkflowStateRepository(db),
        new MembershipRepository(db),
        new UserRepository(db),
        new ResourceRepository(db),
        new CardTypeCatalog(
            new CardTypeDefinitionRepository(db),
            new CardRepository(db),
            new ProjectGraphCache(new ProjectRepository(db)),
            TestMapper.Instance),
        new PluginStateCatalog(contributors ?? [], new PluginGate(db)),
        TestMapper.Instance,
        NullLogger<TaskImportService>.Instance);

    private CardTypeCatalog Catalog() => new(
        new CardTypeDefinitionRepository(Db),
        new CardRepository(Db),
        new ProjectGraphCache(new ProjectRepository(Db)),
        TestMapper.Instance);

    private PluginStateCatalog PluginState() => new(_contributors, new PluginGate(Db));

    private sealed class FakeContributor(string key, IReadOnlyList<string> fields) : ICardFieldContributor
    {
        public string Key { get; } = key;
        public string DisplayName { get; } = key;
        public IReadOnlyList<CardFieldDefinition> Fields { get; } =
            fields.Select(f => new CardFieldDefinition { Key = f, Label = f }).ToList();
    }
}
