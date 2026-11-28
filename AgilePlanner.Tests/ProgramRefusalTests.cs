using AgilePlanner.ApiService.Errors;
using AgilePlanner.ApiService.Repositories;
using AgilePlanner.ApiService.Services;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.Extensions.Logging.Abstractions;

namespace AgilePlanner.Tests;

/// <summary>
/// The program rules a user can break when adding a project to a program, refused with codes.
/// </summary>
/// <remarks>
/// Like the card rules (CardRefusalTests), these reach the client only as an ApiErrorException,
/// since ProgramsController catches nothing.
/// </remarks>
public class ProgramRefusalTests : IDisposable
{
    private readonly ApplicationDbContext _db = InMemoryDb.NewContext(Guid.NewGuid().ToString());

    public void Dispose() => _db.Dispose();

    private ProgramService NewService()
    {
        var projects = new ProjectRepository(_db);
        return new ProgramService(
            projects,
            new CardRepository(_db),
            new ProjectGraphCache(projects),
            new CardTypeCatalog(new CardTypeDefinitionRepository(_db), new CardRepository(_db), new ProjectGraphCache(projects), TestMapper.Instance),
            TestMapper.Instance,
            NullLogger<ProgramService>.Instance);
    }

    private long Seed(string key, ProjectType type, long? parent = null)
    {
        var project = new Project { Name = key, Key = key, Type = type, ParentProjectId = parent, CreatedByName = "tester" };
        _db.Projects.Add(project);
        _db.SaveChanges();
        return project.Id;
    }

    [Fact]
    public async Task Only_a_program_takes_children()
    {
        var team = Seed("TEAM", ProjectType.Kanban);
        var other = Seed("OTHER", ProjectType.Kanban);

        var refused = await Assert.ThrowsAsync<ApiErrorException>(() => NewService().AttachChildAsync(team, other));

        Assert.Equal("programs.notAProgram", refused.Error.Code);
    }

    [Fact]
    public async Task A_project_already_in_the_program_is_not_added_twice()
    {
        var program = Seed("PRG", ProjectType.Program);
        var team = Seed("TEAM", ProjectType.Kanban, parent: program);

        var refused = await Assert.ThrowsAsync<ApiErrorException>(() => NewService().AttachChildAsync(program, team));

        Assert.Equal("programs.alreadyChild", refused.Error.Code);
    }
}
