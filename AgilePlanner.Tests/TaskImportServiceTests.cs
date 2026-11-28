using AgilePlanner.ApiService.Errors;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.Dtos.Planner;

namespace AgilePlanner.Tests;

/// <summary>
/// What an import does to the project it lands in (Specs/ImportExport.md).
/// </summary>
/// <remarks>
/// Most of these are about what an import does NOT do. It does not invent sprints, states or users
/// to make a file fit; it does not merge two tasks because they are called the same thing; and it
/// does not blank a field the file never carried. An import is a bulk write by one person, and
/// every one of those would be a way for one click to reshape a project quietly.
/// </remarks>
public class TaskImportServiceTests : IDisposable
{
    private readonly TaskTransferFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    private static readonly ImportDecisionsDto NoDecisions = new();

    /// <summary>A notice's argument as text, or null when it has none by that name.</summary>
    private static string? Arg(ImportNoticeDto notice, string name) =>
        notice.MessageCoded.Args.GetValueOrDefault(name) as string;

    private static TaskExportDocument File(params TaskExportItemDto[] items) => new()
    {
        Schema = 1,
        ExportedAt = DateTime.UtcNow,
        Mode = "full",
        Items = [.. items],
    };

    private static TaskExportItemDto Item(
        string reference,
        string title,
        string type = "Task",
        string? state = null,
        string? sprint = null,
        string? assignee = null,
        string? epic = null,
        int? points = null,
        string? body = null) => new()
        {
            Ref = reference,
            Title = title,
            Type = type,
            State = state,
            Sprint = sprint,
            Assignee = assignee,
            Epic = epic,
            StoryPoints = points,
            Body = body,
        };

    // ---- the preview ----

    [Fact]
    public async Task A_preview_writes_nothing()
    {
        // The whole safety story: an import is a bulk write, and the only defence against a file
        // that resolves badly is seeing what it resolves to first.
        var document = File(Item("X-1", "New work"), Item("X-2", "More work"));

        var preview = await _fixture.Import().PreviewAsync(_fixture.Project.Id, document, NoDecisions);

        Assert.Equal(2, preview.CreateCount);
        Assert.Equal("AGP-1", preview.FirstNewRef);
        Assert.Equal("AGP-2", preview.LastNewRef);
        Assert.Empty(_fixture.Db.Cards);
    }

    [Fact]
    public async Task An_import_tells_open_pages_once_not_once_per_card()
    {
        var (notices, listener) = await TestNotices.ListenAsync(_fixture.Project.Id);
        var document = File(Item("X-1", "New work"), Item("X-2", "More work"), Item("X-3", "And more"));

        await TaskTransferFixture.ImportOn(_fixture.Db, notices: notices)
            .ImportAsync(_fixture.Project.Id, document, NoDecisions, "importer");

        Assert.Equal(["card::imported"], await listener.HeardAsync());
    }

    [Fact]
    public async Task A_file_that_cannot_be_imported_says_so_before_anything_is_decided()
    {
        var future = new TaskExportDocument { Schema = 99, Items = [Item("X-1", "New work")] };

        var preview = await _fixture.Import().PreviewAsync(_fixture.Project.Id, future, NoDecisions);

        Assert.Equal("import.newerFormat", Assert.Single(preview.BlockersCoded).Code);
        Assert.Equal(preview.BlockersCoded.Select(b => b.Detail), preview.Blockers);
        var refused = await Assert.ThrowsAsync<ApiErrorException>(
            () => _fixture.Import().ImportAsync(_fixture.Project.Id, future, NoDecisions, "importer"));
        Assert.Equal("import.newerFormat", refused.Error.Code);
    }

    [Fact]
    public async Task Two_items_sharing_a_ref_are_refused()
    {
        // Refs are how parents and links point at each other; a duplicate would silently reattach
        // half the file to the wrong item.
        var document = File(Item("X-1", "One"), Item("X-1", "Two"));

        var preview = await _fixture.Import().PreviewAsync(_fixture.Project.Id, document, NoDecisions);

        Assert.Contains(preview.BlockersCoded, b => b.Code == "import.duplicateRef" && Equals(b.Args["ref"], "X-1"));
    }

    // ---- creating ----

    [Fact]
    public async Task Items_are_renumbered_and_their_internal_references_remapped()
    {
        // A ref is identity INSIDE the file and nowhere else: it is not a claim on this project's
        // numbering.
        _fixture.AddCard("Something already here");
        var document = File(
            Item("OTHER-7", "Checkout rewrite", type: "Epic"),
            Item("OTHER-9", "Inside the epic", epic: "OTHER-7"));
        document.Items[1].Links = [new ExportLinkDto { Type = "blocks", To = "OTHER-7" }];

        var result = await _fixture.Import().ImportAsync(_fixture.Project.Id, document, NoDecisions, "importer");

        Assert.Equal(2, result.Created);
        Assert.Equal("AGP-2", result.FirstRef);
        Assert.Equal("AGP-3", result.LastRef);

        var epic = _fixture.Db.Cards.Single(c => c.Title == "Checkout rewrite");
        var inside = _fixture.Db.Cards.Single(c => c.Title == "Inside the epic");
        Assert.Equal(epic.Id, inside.EpicId);
        var link = _fixture.Db.CardLinks.Single();
        Assert.Equal(inside.Id, link.SourceCardId);
        Assert.Equal(epic.Id, link.TargetCardId);
    }

    [Fact]
    public async Task The_original_author_is_kept_as_text_and_the_importer_creates_the_item()
    {
        var document = File(Item("X-1", "New work"));
        document.Items[0].CreatedByName = "Someone Else";

        await _fixture.Import().ImportAsync(_fixture.Project.Id, document, NoDecisions, "importer");

        // The record says what actually happened here without pretending someone else did it: the
        // item carries the original author, and the audit trail carries the importer.
        Assert.Equal("Someone Else", _fixture.Db.Cards.Single().CreatedByName);
    }

    [Fact]
    public async Task Comments_arrive_with_their_author_and_are_appended()
    {
        var document = File(Item("X-1", "New work"));
        document.Items[0].Comments =
        [
            new ExportCommentDto { Author = "Joe", Body = "Reproduced on 17.4" },
        ];

        await _fixture.Import().ImportAsync(_fixture.Project.Id, document, NoDecisions, "importer");

        var comment = _fixture.Db.CardComments.Single();
        Assert.Equal("Joe", comment.CreatedByName);
        Assert.Equal("Reproduced on 17.4", comment.Body);
    }

    // ---- what does not resolve ----

    [Fact]
    public async Task A_sprint_that_does_not_exist_here_imports_unassigned_and_is_reported()
    {
        // Creating it would invent a schedule and a commitment - the project reshaping itself to
        // fit an import rather than the other way round.
        var document = File(Item("X-1", "New work", sprint: "Sprint 14", points: 5));

        var preview = await _fixture.Import().PreviewAsync(_fixture.Project.Id, document, NoDecisions);
        await _fixture.Import().ImportAsync(_fixture.Project.Id, document, NoDecisions, "importer");

        Assert.Equal("unassigned", preview.Sprints.Single().Action);
        Assert.Contains(preview.Attention, n => n.Kind == "sprint");
        Assert.Null(_fixture.Db.Cards.Single().SprintId);
        Assert.Empty(_fixture.Db.Sprints);
    }

    [Fact]
    public async Task A_sprint_is_created_only_when_somebody_asks_for_it()
    {
        var document = File(Item("X-1", "New work", sprint: "Sprint 14"));
        document.Definitions.Sprints = [new ExportSprintDto { Name = "Sprint 14" }];
        var decisions = new ImportDecisionsDto { CreateSprints = ["Sprint 14"] };

        await _fixture.Import().ImportAsync(_fixture.Project.Id, document, decisions, "importer");

        var sprint = Assert.Single(_fixture.Db.Sprints);
        Assert.Equal("Sprint 14", sprint.Name);
        Assert.Equal(sprint.Id, _fixture.Db.Cards.Single().SprintId);
    }

    [Fact]
    public async Task Joining_a_sprint_is_stated_as_arithmetic()
    {
        // 20 points committed becoming 34 is a different sprint, and the lead should see that
        // before agreeing rather than discover it afterwards.
        var sprint = _fixture.AddSprint("Sprint 14", active: true);
        _fixture.AddCard("Already committed", sprintId: sprint.Id, storyPoints: 20);
        var document = File(
            Item("X-1", "Imported work", sprint: "Sprint 14", points: 8),
            Item("X-2", "More imported work", sprint: "Sprint 14", points: 6));

        var preview = await _fixture.Import().PreviewAsync(_fixture.Project.Id, document, NoDecisions);
        await _fixture.Import().ImportAsync(_fixture.Project.Id, document, NoDecisions, "importer");

        var plan = preview.Sprints.Single();
        Assert.Equal("join", plan.Action);
        Assert.Equal(20, plan.CurrentPoints);
        Assert.Equal(14, plan.AddedPoints);

        // And the sprint's history does not have a gap where the import happened.
        Assert.Equal(2, _fixture.Db.SprintScopeEvents.Count(e => e.SprintId == sprint.Id && e.Added));
    }

    [Fact]
    public async Task An_assignee_who_is_not_a_member_imports_unassigned_and_is_named()
    {
        var document = File(Item("X-1", "New work", assignee: "sam@example.com"));

        var preview = await _fixture.Import().PreviewAsync(_fixture.Project.Id, document, NoDecisions);
        await _fixture.Import().ImportAsync(_fixture.Project.Id, document, NoDecisions, "importer");

        Assert.Contains(preview.Attention, n => n.Kind == "assignee" && Arg(n, "email") == "sam@example.com");
        Assert.Null(_fixture.Db.Cards.Single().AssignedUserId);
    }

    [Fact]
    public async Task An_assignee_who_is_a_member_is_resolved_by_email()
    {
        var joe = _fixture.AddMember("joe@example.com");
        var document = File(Item("X-1", "New work", assignee: "joe@example.com"));

        await _fixture.Import().ImportAsync(_fixture.Project.Id, document, NoDecisions, "importer");

        Assert.Equal(joe, _fixture.Db.Cards.Single().AssignedUserId);
    }

    [Fact]
    public async Task An_unknown_state_lands_in_the_same_category()
    {
        // One team's "Awaiting QA" is another's "In Progress". Landing in the right column beats
        // landing in the first one.
        _fixture.Db.WorkflowStates.AddRange(
            new DataAccess.PlannerContext.Entities.Planner.WorkflowState
            {
                ProjectId = _fixture.Project.Id,
                CardTypeId = TaskTransferFixture.TaskType,
                Name = "New",
                Position = 0,
                IsFixed = true,
            },
            new DataAccess.PlannerContext.Entities.Planner.WorkflowState
            {
                ProjectId = _fixture.Project.Id,
                CardTypeId = TaskTransferFixture.TaskType,
                Name = "In Progress",
                Position = 1,
            });
        _fixture.Db.SaveChanges();

        var document = File(Item("X-1", "New work", state: "Awaiting QA"));
        document.Definitions.WorkflowStates =
        [
            new ExportWorkflowStateDto { Name = "Awaiting QA", Category = "InProgress" },
        ];

        var preview = await _fixture.Import().PreviewAsync(_fixture.Project.Id, document, NoDecisions);
        await _fixture.Import().ImportAsync(_fixture.Project.Id, document, NoDecisions, "importer");

        Assert.Contains(preview.Attention, n => n.Kind == "state" && Arg(n, "state") == "Awaiting QA");
        Assert.Equal("In Progress", _fixture.Db.Cards.Single().State);
    }

    [Fact]
    public async Task An_unknown_type_falls_back_to_the_lowest_level_schedulable_type()
    {
        // The one reference that cannot be dropped: an item without a type cannot be created.
        //
        // Not a configured per-project default (Specs/QuickAdd.md D5): the fallback is derived
        // from capabilities, as ordinary work at the lowest level.
        //
        // Task is the right answer here and Subtask is the trap. Subtask sits at level 5, BELOW
        // Task's 10, so ordering by level alone picks it - and a Subtask is not schedulable, so
        // every unmatched row would land somewhere off the backlog and off the board, which is
        // exactly the kind of silent wrongness the import path cannot afford.
        var document = File(Item("X-1", "New work", type: "Incident"));

        var preview = await _fixture.Import().PreviewAsync(_fixture.Project.Id, document, NoDecisions);
        await _fixture.Import().ImportAsync(_fixture.Project.Id, document, NoDecisions, "importer");

        Assert.Contains(preview.Attention, n => n.Kind == "type" && Arg(n, "type") == "Incident");
        Assert.Equal(TaskTransferFixture.TaskType, _fixture.Db.Cards.Single().CardTypeId);
    }

    /// <summary>
    /// The fallback is reported, not silent. An import is a bulk write nobody reviews row by row,
    /// so a type that did not match has to show up in the preview or it never shows up at all.
    /// </summary>
    [Fact]
    public async Task A_type_that_did_not_match_is_reported_before_anything_is_written()
    {
        var document = File(Item("X-1", "One", type: "Incident"), Item("X-2", "Two", type: "Bug"));

        var preview = await _fixture.Import().PreviewAsync(_fixture.Project.Id, document, NoDecisions);

        Assert.Contains(preview.Attention, n => n.Kind == "type" && Arg(n, "type") == "Incident");
        Assert.DoesNotContain(preview.Attention, n => n.Kind == "type" && Arg(n, "type") == "Bug");
        Assert.Empty(_fixture.Db.Cards);
    }

    [Fact]
    public async Task A_link_whose_type_is_unknown_here_keeps_the_link_and_loses_the_label()
    {
        var document = File(Item("X-1", "One"), Item("X-2", "Two"));
        document.Items[0].Links = [new ExportLinkDto { Type = "duplicates", To = "X-2" }];

        var preview = await _fixture.Import().PreviewAsync(_fixture.Project.Id, document, NoDecisions);
        await _fixture.Import().ImportAsync(_fixture.Project.Id, document, NoDecisions, "importer");

        // Reported by the PREVIEW, not discovered while writing: the two must give one answer.
        Assert.Contains(preview.Attention, n => n.Kind == "linkType" && Arg(n, "type") == "duplicates");
        var link = _fixture.Db.CardLinks.Single();
        Assert.Equal(_fixture.Db.LinkTypes.Single(t => t.ForwardLabel == "relates to").Id, link.LinkTypeId);
    }

    [Fact]
    public async Task A_link_pointing_outside_the_file_is_dropped_and_counted()
    {
        var document = File(Item("X-1", "New work"));
        document.Items[0].Links = [new ExportLinkDto { Type = "blocks", To = "X-99" }];

        var preview = await _fixture.Import().PreviewAsync(_fixture.Project.Id, document, NoDecisions);
        await _fixture.Import().ImportAsync(_fixture.Project.Id, document, NoDecisions, "importer");

        Assert.Contains(preview.Attention, n => n.Kind == "link" && n.Count == 1);
        Assert.Empty(_fixture.Db.CardLinks);
    }

    // ---- collisions ----

    [Fact]
    public async Task A_task_with_the_same_title_is_shown_and_still_created()
    {
        // Titles collide honestly, and merging two unrelated items is the one mistake here that
        // deleting something cannot undo.
        _fixture.AddCard("Update documentation");
        var document = File(Item("OTHER-3", "Update documentation"));

        var preview = await _fixture.Import().PreviewAsync(_fixture.Project.Id, document, NoDecisions);
        await _fixture.Import().ImportAsync(_fixture.Project.Id, document, NoDecisions, "importer");

        var match = Assert.Single(preview.TitleMatches);
        Assert.Equal("create", match.Action);
        Assert.Equal(2, _fixture.Db.Cards.Count(c => c.Title == "Update documentation"));
    }

    [Fact]
    public async Task An_epic_of_the_same_name_is_joined_rather_than_duplicated()
    {
        // A container is named by a person to mean something, and two of them in one project is a
        // mistake rather than a coincidence.
        var existing = _fixture.AddCard("Checkout rewrite", TaskTransferFixture.EpicType);
        var document = File(
            Item("OTHER-7", "Checkout rewrite", type: "Epic"),
            Item("OTHER-9", "Inside the epic", epic: "OTHER-7"));

        var preview = await _fixture.Import().PreviewAsync(_fixture.Project.Id, document, NoDecisions);
        var result = await _fixture.Import().ImportAsync(_fixture.Project.Id, document, NoDecisions, "importer");

        Assert.Equal("join", preview.Containers.Single().Action);
        Assert.Equal(1, result.Joined);
        Assert.Equal(1, _fixture.Db.Cards.Count(c => c.Title == "Checkout rewrite"));
        // And its imported children point at the epic that was already here.
        Assert.Equal(existing.Id, _fixture.Db.Cards.Single(c => c.Title == "Inside the epic").EpicId);
    }

    [Fact]
    public async Task An_item_reimported_into_its_own_project_offers_replace_and_still_defaults_to_creating()
    {
        var existing = _fixture.AddCard("Login fails", storyPoints: 5);
        var document = File(Item("AGP-1", "Login fails, on Safari"));
        document.ExportedFrom = new ExportOriginDto { ProjectKey = "AGP", ProjectName = "AgilePlanner" };

        var preview = await _fixture.Import().PreviewAsync(_fixture.Project.Id, document, NoDecisions);

        var match = Assert.Single(preview.SameItems);
        Assert.Equal(existing.Id, match.ExistingCardId);
        // Pre-selected in the UI, never assumed by the server: an import is additive unless
        // somebody said otherwise, and the client posts back what it agreed to.
        Assert.Equal("create", match.Action);

        var decisions = new ImportDecisionsDto { Replace = new() { ["AGP-1"] = existing.Id } };
        var result = await _fixture.Import().ImportAsync(_fixture.Project.Id, document, decisions, "importer");

        Assert.Equal(1, result.Replaced);
        Assert.Equal("Login fails, on Safari", _fixture.Db.Cards.Single().Title);
    }

    [Fact]
    public async Task Replace_overwrites_what_the_file_carried_and_leaves_the_rest_alone()
    {
        // Export, edit, re-import is a supported round trip: a minimal file used to bulk-edit
        // titles must not blank the sprint, assignee and points it never mentioned.
        var sprint = _fixture.AddSprint("Sprint 14");
        var joe = _fixture.AddMember("joe@example.com");
        var existing = _fixture.AddCard("Login fails", sprintId: sprint.Id, assignedUserId: joe, storyPoints: 5);

        var document = File(Item("AGP-1", "Login fails on Safari", body: "Edited offline"));
        document.Mode = "minimal";
        document.ExportedFrom = new ExportOriginDto { ProjectKey = "AGP", ProjectName = "AgilePlanner" };
        var decisions = new ImportDecisionsDto { Replace = new() { ["AGP-1"] = existing.Id } };

        await _fixture.Import().ImportAsync(_fixture.Project.Id, document, decisions, "importer");

        var card = _fixture.Db.Cards.Single();
        Assert.Equal("Login fails on Safari", card.Title);
        Assert.Equal("Edited offline", card.Description);
        Assert.Equal(sprint.Id, card.SprintId);
        Assert.Equal(joe, card.AssignedUserId);
        Assert.Equal(5, card.StoryPoints);
    }

    // ---- plugin data ----

    [Fact]
    public async Task Data_for_an_absent_plugin_is_dropped_by_default_and_the_plugin_is_named()
    {
        var document = File(Item("X-1", "New work"));
        document.Items[0].PluginState = new() { ["jenkins"] = new() { ["build"] = "42" } };
        document.Plugins = [new ExportPluginDto { Key = "jenkins", Name = "Jenkins", Version = "2.0.0", HasData = true }];

        var preview = await _fixture.Import().PreviewAsync(_fixture.Project.Id, document, NoDecisions);
        await _fixture.Import().ImportAsync(_fixture.Project.Id, document, NoDecisions, "importer");

        var plugin = Assert.Single(preview.Plugins);
        Assert.False(plugin.Installed);
        Assert.Equal("drop", plugin.Action);
        // Named AND versioned, so "install this and import again" is available rather than a dead end.
        Assert.Contains(preview.Attention, n => n.Kind == "plugin" && Arg(n, "plugin")?.Contains("2.0.0") == true);
        Assert.Null(_fixture.Db.Cards.Single().PluginState);
    }

    [Fact]
    public async Task Data_for_an_absent_plugin_can_be_kept_when_somebody_chooses_to()
    {
        var document = File(Item("X-1", "New work"));
        document.Items[0].PluginState = new() { ["jenkins"] = new() { ["build"] = "42" } };

        await _fixture.Import().ImportAsync(
            _fixture.Project.Id, document, new ImportDecisionsDto { KeepPluginData = ["jenkins"] }, "importer");

        Assert.Contains("42", _fixture.Db.Cards.Single().PluginState!.RootElement.GetRawText());
    }

    [Fact]
    public async Task An_installed_plugin_only_gets_the_fields_it_declared()
    {
        // An import is a client-supplied payload; it must not be a way around the rule that a
        // plugin can only store the fields it advertised.
        _fixture.AddContributor("triage", "severity");
        var document = File(Item("X-1", "New work"));
        document.Items[0].PluginState = new()
        {
            ["triage"] = new() { ["severity"] = "High", ["smuggled"] = "anything" },
        };

        var preview = await _fixture.Import().PreviewAsync(_fixture.Project.Id, document, NoDecisions);
        await _fixture.Import().ImportAsync(_fixture.Project.Id, document, NoDecisions, "importer");

        Assert.Equal("import", preview.Plugins.Single().Action);
        var stored = _fixture.Db.Cards.Single().PluginState!.RootElement.GetRawText();
        Assert.Contains("High", stored);
        Assert.DoesNotContain("smuggled", stored);
    }

    // ---- the round trip ----

    [Fact]
    public async Task A_full_export_moves_into_a_different_project()
    {
        // The point of the whole format: an export from one project is importable into another,
        // because everything in it is a natural key rather than an id.
        var sprint = _fixture.AddSprint("Sprint 14");
        var joe = _fixture.AddMember("joe@example.com");
        var epic = _fixture.AddCard("Checkout rewrite", TaskTransferFixture.EpicType);
        var card = _fixture.AddCard("Login fails", TaskTransferFixture.BugType, state: "New",
            sprintId: sprint.Id, epicId: epic.Id, assignedUserId: joe, storyPoints: 3);
        _fixture.AddComment(card.Id, "Reproduced on 17.4", "Joe");

        var document = await _fixture.Export().ExportAsync(
            new TaskExportScope { ProjectId = _fixture.Project.Id, Kind = TaskExportScopeKind.Project },
            new TaskExportOptionsDto());

        var target = _fixture.AddProject("NEW", "Somewhere else");
        _fixture.AddSprint("Sprint 14", projectId: target.Id);
        _fixture.AddMember("joe@example.com", projectId: target.Id);

        var result = await _fixture.Import().ImportAsync(target.Id, document, NoDecisions, "importer");

        Assert.Equal(2, result.Created);
        var moved = _fixture.Db.Cards.Single(c => c.ProjectId == target.Id && c.Title == "Login fails");
        Assert.Equal("NEW-2", $"{target.Key}-{moved.Number}");
        Assert.Equal(3, moved.StoryPoints);
        Assert.Equal(joe, moved.AssignedUserId);
        Assert.NotNull(moved.SprintId);
        Assert.Equal(
            _fixture.Db.Cards.Single(c => c.ProjectId == target.Id && c.Title == "Checkout rewrite").Id,
            moved.EpicId);
        Assert.Equal(2, _fixture.Db.CardComments.Count());
    }
}
