using AgilePlanner.ApiService.Errors;
using AgilePlanner.ApiService.Repositories.Search;
using AgilePlanner.ApiService.Services;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.Dtos.Planner;

namespace AgilePlanner.Tests;

/// <summary>
/// What an export puts in the file, and what it deliberately leaves out (Specs/ImportExport.md).
/// </summary>
/// <remarks>
/// The rule these defend is one sentence: NOTHING in an export refers to a database id. It is easy
/// to state and easy to break - a sprint id, a user id or a card id is what every one of these
/// values is in the row it came from, and each one that leaks makes the file unimportable anywhere
/// but the deployment it came from.
/// </remarks>
public class TaskExportServiceTests : IDisposable
{
    private readonly TaskTransferFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    private TaskExportScope Whole => new()
    {
        ProjectId = _fixture.Project.Id,
        Kind = TaskExportScopeKind.Project,
    };

    private static TaskExportOptionsDto Full => new();

    private static TaskExportOptionsDto Minimal => new() { Mode = "minimal" };

    [Fact]
    public async Task Every_reference_travels_as_a_natural_key()
    {
        var sprint = _fixture.AddSprint("Sprint 14");
        var joe = _fixture.AddMember("joe@example.com");
        var epic = _fixture.AddCard("Checkout rewrite", TaskTransferFixture.EpicType);
        _fixture.AddCard("Login fails on Safari", TaskTransferFixture.BugType,
            state: "In Progress", sprintId: sprint.Id, epicId: epic.Id, assignedUserId: joe, storyPoints: 3);

        var document = await _fixture.Export().ExportAsync(Whole, Full);
        var item = document.Items.Single(i => i.Title == "Login fails on Safari");

        Assert.Equal("AGP-2", item.Ref);
        Assert.Equal("Bug", item.Type);              // the type's NAME, not its id
        Assert.Equal("In Progress", item.State);
        Assert.Equal("Sprint 14", item.Sprint);      // the sprint's NAME
        Assert.Equal("joe@example.com", item.Assignee); // the one user key that survives a move
        Assert.Equal("AGP-1", item.Epic);            // a ref INTO this file
        Assert.Equal(3, item.StoryPoints);
        Assert.Equal("AGP", document.ExportedFrom?.ProjectKey);
    }

    [Fact]
    public async Task The_vocabulary_the_items_use_is_declared()
    {
        // So an importer can MAP rather than guess: a state it does not have still says which
        // category it belonged to, and a type it does not have still names its built-in family.
        _fixture.AddSprint("Sprint 14");
        _fixture.AddCard("A bug", TaskTransferFixture.BugType, state: "Closed");

        var definitions = (await _fixture.Export().ExportAsync(Whole, Full)).Definitions;

        Assert.Equal("Bug", definitions.CardTypes.Single().Name);
        Assert.Equal("Bug", definitions.CardTypes.Single().Kind);
        var state = definitions.WorkflowStates.Single();
        Assert.Equal("Closed", state.Name);
        Assert.Equal("Done", state.Category);
    }

    [Fact]
    public async Task A_link_only_travels_when_both_ends_do()
    {
        var epic = _fixture.AddCard("Epic", TaskTransferFixture.EpicType);
        var inside = _fixture.AddCard("Inside the epic", epicId: epic.Id);
        var outside = _fixture.AddCard("Somewhere else");
        _fixture.AddLink(inside.Id, outside.Id);

        var epicOnly = await _fixture.Export().ExportAsync(
            new TaskExportScope
            {
                ProjectId = _fixture.Project.Id,
                Kind = TaskExportScopeKind.Epic,
                EpicId = epic.Id,
            },
            Full);

        // The far end has no identity in this file, so the link cannot be written down at all.
        Assert.Equal(["Epic", "Inside the epic"], epicOnly.Items.Select(i => i.Title));
        Assert.Empty(epicOnly.Items.SelectMany(i => i.Links));

        // Export both and it survives, as a ref.
        var whole = await _fixture.Export().ExportAsync(Whole, Full);
        var link = whole.Items.Single(i => i.Title == "Inside the epic").Links.Single();
        Assert.Equal("blocks", link.Type);
        Assert.Equal("AGP-3", link.To);
        Assert.Equal("blocks", whole.Definitions.LinkTypes.Single().Forward);
    }

    [Fact]
    public async Task A_bucket_exports_its_own_items_and_drops_what_points_outside_it()
    {
        // The backlog is cards with no sprint. Everything else in the project - the sprint's work,
        // and the epic those cards belong to - stays out, and the references reaching for it go
        // with it: a ref to something not in the file would resolve to nothing on the way in.
        var sprint = _fixture.AddSprint("Sprint 14");
        var epic = _fixture.AddCard("Checkout rewrite", TaskTransferFixture.EpicType);
        _fixture.AddCard("In the sprint", sprintId: sprint.Id);
        _fixture.AddCard("On the backlog", epicId: epic.Id);

        var backlog = await _fixture.Export().ExportAsync(
            new TaskExportScope { ProjectId = _fixture.Project.Id, Kind = TaskExportScopeKind.Backlog },
            Full);

        var item = Assert.Single(backlog.Items);
        Assert.Equal("On the backlog", item.Title);
        Assert.Null(item.Epic);
    }

    [Fact]
    public async Task An_epic_export_carries_the_epic_itself()
    {
        // Otherwise every item's epic ref points outside the file and is dropped on the way in,
        // which turns "export this epic" into "export a pile of tasks that used to belong to one".
        var epic = _fixture.AddCard("Checkout rewrite", TaskTransferFixture.EpicType);
        _fixture.AddCard("Inside", epicId: epic.Id);

        var document = await _fixture.Export().ExportAsync(
            new TaskExportScope
            {
                ProjectId = _fixture.Project.Id,
                Kind = TaskExportScopeKind.Epic,
                EpicId = epic.Id,
            },
            Full);

        Assert.Contains(document.Items, i => i.Title == "Checkout rewrite");
        Assert.Equal("AGP-1", document.Items.Single(i => i.Title == "Inside").Epic);
    }

    [Fact]
    public async Task Minimal_carries_type_title_and_description_and_nothing_to_decide()
    {
        var sprint = _fixture.AddSprint("Sprint 14");
        var joe = _fixture.AddMember("joe@example.com");
        var card = _fixture.AddCard("Login fails", TaskTransferFixture.BugType, state: "In Progress",
            sprintId: sprint.Id, assignedUserId: joe, storyPoints: 3, description: "Steps to reproduce");
        _fixture.AddComment(card.Id, "Reproduced on 17.4", "Joe");

        var document = await _fixture.Export().ExportAsync(Whole, Minimal);
        var item = document.Items.Single();

        Assert.Equal("minimal", document.Mode);
        Assert.Equal("Bug", item.Type);
        Assert.Equal("Login fails", item.Title);
        Assert.Equal("Steps to reproduce", item.Body);
        // Everything that would ask the importer a question is absent.
        Assert.Null(item.State);
        Assert.Null(item.Sprint);
        Assert.Null(item.Assignee);
        Assert.Null(item.StoryPoints);
        Assert.Null(item.CreatedByName);
        Assert.Empty(item.Comments);
        Assert.Empty(document.Definitions.Sprints);
        Assert.Empty(document.Definitions.WorkflowStates);
    }

    [Fact]
    public async Task Comments_carry_their_author_as_text()
    {
        // Attribution, not a user reference: the person who wrote it is a fact about the source
        // deployment, and the target may have no such account.
        var card = _fixture.AddCard("Login fails");
        _fixture.AddComment(card.Id, "Reproduced on 17.4", "Joe");

        var comment = (await _fixture.Export().ExportAsync(Whole, Full)).Items.Single().Comments.Single();

        Assert.Equal("Joe", comment.Author);
        Assert.Equal("Reproduced on 17.4", comment.Body);
    }

    [Fact]
    public async Task External_resources_travel_and_internal_nodes_do_not()
    {
        var card = _fixture.AddCard("Login fails");
        _fixture.AddResource(card, "gitea", "branch", "gitea://team/app/branch/fix", "https://gitea/team/app");
        // A card node is a database id wearing a URI. The whole premise of the file is that it
        // holds none, so this one stays behind.
        _fixture.AddResource(card, "card", "card", TaskTransferFixture.CardUri(999));

        var resources = (await _fixture.Export().ExportAsync(Whole, Full)).Items.Single().Resources;

        var kept = Assert.Single(resources);
        Assert.Equal("gitea", kept.Provider);
        Assert.Equal("gitea://team/app/branch/fix", kept.Uri);
    }

    [Fact]
    public async Task Plugin_data_travels_with_a_manifest_saying_what_produced_it()
    {
        // Without it the file knows what it lost and cannot say what would recover it.
        _fixture.AddContributor("triage", "severity", "outcome");
        _fixture.AddCard("Login fails", pluginState: """{"triage":{"severity":"High"}}""");

        var document = await _fixture.Export().ExportAsync(Whole, Full);

        Assert.Equal("High", document.Items.Single().PluginState["triage"]["severity"]);
        var plugin = document.Plugins.Single();
        Assert.Equal("triage", plugin.Key);
        Assert.True(plugin.HasData);
    }

    [Fact]
    public async Task A_search_exports_every_match_whatever_page_it_was_on()
    {
        // The search page is paged; the file must not depend on how far someone scrolled.
        _fixture.AddCard("Login fails", TaskTransferFixture.BugType);
        _fixture.AddCard("Write docs", TaskTransferFixture.TaskType);
        _fixture.AddCard("Crash on save", TaskTransferFixture.BugType);
        var scope = new TaskExportScope
        {
            ProjectId = _fixture.Project.Id,
            Kind = TaskExportScopeKind.Query,
            Search = new CardSearch
            {
                ProjectIds = [_fixture.Project.Id],
                Where = new FieldCondition(CardSearchField.Type, SearchOperator.In, [TaskTransferFixture.BugType]),
                Offset = 1,
                Limit = 1,
            },
        };

        var document = await _fixture.Export().ExportAsync(scope, Full);

        Assert.Equal(2, (await _fixture.Export().CountAsync(scope)).Count);
        Assert.Equal(["Crash on save", "Login fails"], document.Items.Select(i => i.Title).Order());
    }

    [Fact]
    public async Task An_export_larger_than_an_import_would_accept_is_refused()
    {
        // A cap that only bound on the way back in would let the product produce files it refuses.
        var scope = Whole;
        var export = new OversizedExport(_fixture, TaskTransferLimits.MaxItems + 1);

        var refused = await Assert.ThrowsAsync<ApiErrorException>(
            () => export.Service.ExportAsync(scope, Full));

        Assert.Equal("transfer.tooManyToExport", refused.Error.Code);
        Assert.Equal(TaskTransferLimits.MaxItems, refused.Error.Args["max"]);
        Assert.False((await export.Service.CountAsync(scope)).WithinLimit);
    }

    /// <summary>
    /// Cards straight into the context: a thousand and one of them through the seeding
    /// helper would save a row at a time and dominate the suite's runtime.
    /// </summary>
    private sealed class OversizedExport
    {
        internal TaskExportService Service { get; }

        internal OversizedExport(TaskTransferFixture fixture, int count)
        {
            for (var i = 1; i <= count; i++)
            {
                fixture.Db.Cards.Add(new DataAccess.PlannerContext.Entities.Planner.Card
                {
                    ProjectId = fixture.Project.Id,
                    Number = i,
                    Title = $"Item {i}",
                    CardTypeId = TaskTransferFixture.TaskType,
                    State = "New",
                    CreatedByName = "tester",
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow,
                });
            }
            fixture.Db.SaveChanges();
            Service = fixture.Export();
        }
    }
}
