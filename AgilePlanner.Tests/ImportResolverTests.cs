using AgilePlanner.ApiService.Services;
using AgilePlanner.Dtos.Planner;

namespace AgilePlanner.Tests;

/// <summary>
/// What an exported reference means in the project it lands in (Specs/ImportExport.md).
/// </summary>
/// <remarks>
/// These pin the decisions the spec argued about, and the one worth defending is negative: a task
/// with the same title as an existing one is NOT the same task. Merging two unrelated items is the
/// only mistake in this feature that deleting something cannot undo.
/// </remarks>
public class ImportResolverTests
{
    private static readonly IReadOnlyList<(string, string)> TargetStates =
    [
        ("New", "New"), ("In Progress", "InProgress"), ("Done", "Done"),
    ];

    private static readonly Dictionary<string, string> ByName = new(StringComparer.OrdinalIgnoreCase)
    {
        ["New"] = "New",
        ["In Progress"] = "In Progress",
        ["Done"] = "Done",
    };

    private static TaskExportItemDto Item(string reference, string title, string? sprint = null, int? points = null)
        => new() { Ref = reference, Title = title, Sprint = sprint, StoryPoints = points };

    [Fact]
    public void AStateThatExistsMatchesByName()
    {
        var result = ImportResolver.State("In Progress", "InProgress", ByName, TargetStates);

        Assert.Equal(ImportResolver.Resolution.Matched, result.Outcome);
        Assert.Equal("In Progress", result.Value);
    }

    [Fact]
    public void AnUnknownStateFallsBackToOneInTheSameCategory()
    {
        // One team's "Awaiting QA" is another's "In Progress". Landing in the right column beats
        // landing in the first one.
        var result = ImportResolver.State("Awaiting QA", "InProgress", ByName, TargetStates);

        Assert.Equal(ImportResolver.Resolution.Substituted, result.Outcome);
        Assert.Equal("In Progress", result.Value);
        Assert.Equal("import.stateMissing", result.Note?.Code);
        Assert.Equal("Awaiting QA", result.Note!.Args["state"]);
    }

    [Fact]
    public void AnUnknownTypeFallsBackToTheProjectDefaultRatherThanBeingDropped()
    {
        // The one reference that cannot degrade to nothing: an item with no type cannot be created
        // at all, so this always answers, and says when it had to.
        var result = ImportResolver.CardType("Incident", new HashSet<string> { "Task", "Bug" }, "Task");

        Assert.Equal(ImportResolver.Resolution.Substituted, result.Outcome);
        Assert.Equal("Task", result.Value);
        Assert.Equal("import.typeMissing", result.Note?.Code);
        Assert.Equal("Incident", result.Note!.Args["type"]);
    }

    [Fact]
    public void AnUnknownLinkTypeKeepsTheLinkAndLosesOnlyItsLabel()
    {
        // Losing the label is a far smaller loss than losing the relationship.
        var result = ImportResolver.LinkType("duplicates", new HashSet<string> { "blocks", "relates to" }, "relates to");

        Assert.Equal(ImportResolver.Resolution.Substituted, result.Outcome);
        Assert.Equal("relates to", result.Value);
    }

    [Fact]
    public void AContainerOfTheSameNameIsJoinedRatherThanDuplicated()
    {
        // The deliberate exception to "titles are not identities": "Checkout rewrite" is a decision
        // somebody made, not a description, and two of them in one project is a mistake.
        var existing = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase)
        {
            ["Checkout rewrite"] = 42,
        };

        Assert.Equal(42, ImportResolver.MatchContainer("Checkout rewrite", existing));
        Assert.Null(ImportResolver.MatchContainer("Something else", existing));
    }

    [Fact]
    public void AMissingSprintImportsUnassignedRatherThanBeingCreated()
    {
        // Creating it would invent a schedule and a commitment - the project reshaping itself to
        // fit an import.
        var result = ImportResolver.Sprint("Sprint 13", new HashSet<string> { "Sprint 14" });

        Assert.Equal(ImportResolver.Resolution.Dropped, result.Outcome);
        Assert.Null(result.Value);
        Assert.Equal("import.sprintMissing", result.Note?.Code);
        Assert.Equal("Sprint 13", result.Note!.Args["sprint"]);
    }

    [Fact]
    public void AnAssigneeWhoIsNotAMemberImportsUnassignedAndIsNamed()
    {
        var result = ImportResolver.Assignee("sam@example.com", new HashSet<string> { "joe@example.com" });

        Assert.Equal(ImportResolver.Resolution.Dropped, result.Outcome);
        Assert.Equal("import.notAMember", result.Note?.Code);
        Assert.Equal("sam@example.com", result.Note!.Args["email"]);
    }

    [Fact]
    public void ALinkOnlySurvivesWhenBothEndsAreInTheFile()
    {
        var refs = new HashSet<string> { "AGP-1", "AGP-2" };

        Assert.True(ImportResolver.LinkSurvives(new() { Type = "blocks", To = "AGP-2" }, refs));
        // The far end has no identity here, so the link cannot be recreated.
        Assert.False(ImportResolver.LinkSurvives(new() { Type = "blocks", To = "AGP-99" }, refs));
    }

    [Fact]
    public void ATaskWithTheSameTitleIsNotTreatedAsTheSameTask()
    {
        // The heart of it. "Update documentation" recurs for years across unrelated work, and
        // merging two of them cannot be undone by deleting anything.
        var collision = ImportResolver.Classify(
            Item("OTHER-3", "Update documentation"),
            exportedFromProjectKey: "OTHER",
            targetProjectKey: "AGP",
            existingRefs: new HashSet<string>(),
            existingTitles: new HashSet<string> { "Update documentation" });

        Assert.Equal(ImportResolver.Collision.SameTitle, collision);
        Assert.NotEqual(ImportResolver.Collision.SameItem, collision);
    }

    [Fact]
    public void AnItemReimportedIntoItsOwnProjectIsRecognisedByRef()
    {
        // Here the ref is a real identity rather than a coincidence of wording, so replace is safe
        // to offer.
        var collision = ImportResolver.Classify(
            Item("AGP-42", "Login fails on Safari"),
            exportedFromProjectKey: "AGP",
            targetProjectKey: "AGP",
            existingRefs: new HashSet<string> { "AGP-42" },
            existingTitles: new HashSet<string>());

        Assert.Equal(ImportResolver.Collision.SameItem, collision);
    }

    [Fact]
    public void ARefFromADifferentProjectIsNotAnIdentity()
    {
        // AGP-42 in another deployment's export has nothing to do with AGP-42 here.
        var collision = ImportResolver.Classify(
            Item("AGP-42", "Something else entirely"),
            exportedFromProjectKey: "OTHER",
            targetProjectKey: "AGP",
            existingRefs: new HashSet<string> { "AGP-42" },
            existingTitles: new HashSet<string>());

        Assert.Equal(ImportResolver.Collision.New, collision);
    }

    [Fact]
    public void SprintScopeChangeIsReportedAsPointsPerSprint()
    {
        var change = ImportResolver.SprintScopeChange(
            [Item("A", "a", "Sprint 14", 8), Item("B", "b", "Sprint 14", 6), Item("C", "c", "Sprint 99", 5)],
            new HashSet<string> { "Sprint 14" });

        // 20 points becoming 34 is a different sprint, and the lead should see it before agreeing.
        Assert.Equal(14, change["Sprint 14"]);
        // An unresolved sprint imports unassigned, so it changes nothing here.
        Assert.False(change.ContainsKey("Sprint 99"));
    }
}
