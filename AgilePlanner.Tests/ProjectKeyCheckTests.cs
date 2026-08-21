using AgilePlanner.ApiService.Repositories;
using AgilePlanner.ApiService.Services;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using Microsoft.Extensions.Logging.Abstractions;

namespace AgilePlanner.Tests;

/// <summary>
/// What the create dialog is told a project's key will be.
/// </summary>
/// <remarks>
/// The rules themselves are pinned in <see cref="ProjectKeysTests"/>; what is pinned here is the
/// distinction the dialog renders from - whether the caller ASKED for this key. A key derived from
/// the name is free by construction, so reporting it as unavailable would warn somebody about a
/// decision they never made.
/// </remarks>
public class ProjectKeyCheckTests : IDisposable
{
    private readonly ApplicationDbContext _db = InMemoryDb.NewContext(Guid.NewGuid().ToString());

    public void Dispose() => _db.Dispose();

    private void AddProject(string name, string key)
    {
        _db.Projects.Add(new Project { Name = name, Key = key, CreatedByName = "tester" });
        _db.SaveChanges();
    }

    private ProjectService Service() => ProjectServiceHarness.Build(_db);

    [Fact]
    public async Task AFreeKeyIsReportedAsAvailable()
    {
        AddProject("Something else", "OTH");

        var result = await Service().CheckKeyAsync("AGP", "Agile Planner");

        Assert.True(result.Available);
        Assert.True(result.Requested);
        Assert.Equal("AGP", result.Key);
        Assert.Equal("AGP", result.Suggested);
    }

    [Fact]
    public async Task ATakenKeyReportsWhatWouldBeCreatedInstead()
    {
        // The behaviour that prompted this: asking for AGP when AGP exists silently produced AGP2.
        AddProject("Agile Planner", "AGP");

        var result = await Service().CheckKeyAsync("AGP", "Agile Planner");

        Assert.False(result.Available);
        Assert.True(result.Requested);
        Assert.Equal("AGP", result.Key);
        Assert.Equal("AGP2", result.Suggested);
    }

    [Fact]
    public async Task AKeyDerivedFromTheNameIsNeverReportedAsTaken()
    {
        // "Agile Planner" derives AP, which is taken - so the answer is AP2, and there is nothing
        // to warn about: the user asked for a NAME, and the field simply shows the key it gets.
        AddProject("Alpha Project", "AP");

        var result = await Service().CheckKeyAsync(requested: null, "Agile Planner");

        Assert.False(result.Requested);
        Assert.Equal("AP2", result.Suggested);
    }

    [Fact]
    public async Task AProjectsOwnKeyIsNotACollisionWithItself()
    {
        // Opening settings on AGP and saving would otherwise report AGP as taken and offer AGP2 -
        // the project colliding with itself.
        AddProject("Agile Planner", "AGP");
        var self = _db.Projects.Single(p => p.Key == "AGP");

        var result = await Service().CheckKeyAsync("AGP", "Agile Planner", excludeProjectId: self.Id);

        Assert.True(result.Available);
        Assert.Equal("AGP", result.Suggested);
    }

    [Fact]
    public async Task TheCheckSeesEveryProjectBecauseKeysAreGlobal()
    {
        // Including ones the caller cannot open. A check scoped to what they can see would call a
        // taken key free and then hand back a different one at create time - the exact surprise
        // this removes. The endpoint is gated to people who can create something instead.
        AddProject("Somebody else's private project", "SEC");

        var result = await Service().CheckKeyAsync("SEC", "Whatever");

        Assert.False(result.Available);
        Assert.Equal("SEC2", result.Suggested);
    }
}
