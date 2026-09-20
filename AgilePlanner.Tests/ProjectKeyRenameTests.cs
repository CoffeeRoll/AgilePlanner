using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;

namespace AgilePlanner.Tests;

/// <summary>
/// Changing a project's key, and what has to move with it.
/// </summary>
/// <remarks>
/// A key is not stored on anything it names: a card ref is the project's key and the card's number
/// rendered together. So renaming one is nearly free - EXCEPT where a ref has been written into a
/// cache, which is what the reference graph does with its node titles.
/// </remarks>
public class ProjectKeyRenameTests : IDisposable
{
    private readonly ApplicationDbContext _db = InMemoryDb.NewContext(Guid.NewGuid().ToString());

    public void Dispose() => _db.Dispose();

    private Project AddProject(string name, string key)
    {
        var project = new Project { Name = name, Key = key, CreatedByName = "tester" };
        _db.Projects.Add(project);
        _db.SaveChanges();
        return project;
    }

    private Card AddCard(long projectId, int number, string title)
    {
        var card = new Card
        {
            ProjectId = projectId,
            Number = number,
            Title = title,
            State = "New",
            CreatedByName = "tester",
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        };
        _db.Cards.Add(card);
        _db.SaveChanges();
        return card;
    }

    /// <summary>
    /// A card's node in the graph, as ResourceService creates it the first time that card
    /// references anything.
    /// </summary>
    private ResourceRef AddCardNode(Card card, string projectKey)
    {
        var node = new ResourceRef
        {
            ProjectId = card.ProjectId,
            Provider = "card",
            Kind = "card",
            Uri = $"agileplanner://card/{card.Id}",
            Title = $"{projectKey}-{card.Number} - {card.Title}",
            ExternalId = card.Id.ToString(),
            Status = card.State,
            CreatedByName = "tester",
        };
        _db.ResourceRefs.Add(node);
        _db.SaveChanges();
        return node;
    }

    private static UpdateProjectDto Update(string name, string? key) =>
        new() { Name = name, Key = key, Type = (int)ProjectType.Generic };

    [Fact]
    public async Task AKeyCanBeChangedToAFreeOne()
    {
        var project = AddProject("Agile Planner", "AGP");

        var updated = await ProjectServiceHarness.Build(_db).UpdateAsync(project.Id, Update("Agile Planner", "NEW"));

        Assert.Equal("NEW", updated!.Key);
    }

    [Fact]
    public async Task SavingWithoutChangingTheKeyLeavesItExactlyAsItWas()
    {
        // Every save from the settings page sends the key back, so de-duping it against itself
        // would rename AGP to AGP2 on the first save of anything at all.
        var project = AddProject("Agile Planner", "AGP");

        var updated = await ProjectServiceHarness.Build(_db).UpdateAsync(project.Id, Update("Renamed", "AGP"));

        Assert.Equal("AGP", updated!.Key);
        Assert.Equal("Renamed", updated.Name);
    }

    [Fact]
    public async Task AnOmittedKeyLeavesItAlone()
    {
        // Most callers of this endpoint - the feature toggles, the visibility switch - send
        // everything they are not changing and know nothing about keys.
        var project = AddProject("Agile Planner", "AGP");

        var updated = await ProjectServiceHarness.Build(_db).UpdateAsync(project.Id, Update("Agile Planner", key: null));

        Assert.Equal("AGP", updated!.Key);
    }

    [Fact]
    public async Task ChangingToATakenKeyDeDupesRatherThanFailing()
    {
        // Consistent with create, and for the same reason: two people renaming at once must not
        // produce an error, and the dialog has already said what will happen.
        AddProject("Agile Planner", "AGP");
        var other = AddProject("Other", "OTH");

        var updated = await ProjectServiceHarness.Build(_db).UpdateAsync(other.Id, Update("Other", "AGP"));

        Assert.Equal("AGP2", updated!.Key);
    }

    [Fact]
    public async Task RenamingRebuildsTheCardNodeTitlesThatQuotedTheOldKey()
    {
        var project = AddProject("Agile Planner", "AGP");
        var card = AddCard(project.Id, 42, "Login fails on Safari");
        var node = AddCardNode(card, "AGP");
        Assert.Equal("AGP-42 - Login fails on Safari", node.Title);

        await ProjectServiceHarness.Build(_db).UpdateAsync(project.Id, Update("Agile Planner", "NEW"));

        var retitled = _db.ResourceRefs.Single(r => r.Id == node.Id);
        Assert.Equal("NEW-42 - Login fails on Safari", retitled.Title);
    }

    [Fact]
    public async Task ANodeInAnotherProjectIsLeftAlone()
    {
        // The refresh is scoped to the project that was renamed. A node belonging to somebody
        // else's project quotes THEIR key and has nothing to do with this.
        var renamed = AddProject("Agile Planner", "AGP");
        var untouched = AddProject("Other", "OTH");
        var theirCard = AddCard(untouched.Id, 7, "Their work");
        var theirNode = AddCardNode(theirCard, "OTH");

        await ProjectServiceHarness.Build(_db).UpdateAsync(renamed.Id, Update("Agile Planner", "NEW"));

        Assert.Equal("OTH-7 - Their work", _db.ResourceRefs.Single(r => r.Id == theirNode.Id).Title);
    }

    [Fact]
    public async Task SavingSomethingElseDoesNotTouchTheGraph()
    {
        // The re-title runs on a key CHANGE, not on every save - otherwise every toggle in project
        // settings would walk the whole graph.
        var project = AddProject("Agile Planner", "AGP");
        var card = AddCard(project.Id, 42, "Login fails");
        var node = AddCardNode(card, "AGP");
        var before = _db.ResourceRefs.Single(r => r.Id == node.Id).UpdatedAt;

        await ProjectServiceHarness.Build(_db).UpdateAsync(project.Id, Update("Renamed", "AGP"));

        Assert.Equal(before, _db.ResourceRefs.Single(r => r.Id == node.Id).UpdatedAt);
    }
}
