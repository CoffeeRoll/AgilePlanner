using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AgilePlanner.Tests;

/// <summary>
/// The migration that adds the dependency graph's feature switch leaves it on for every regular
/// project, which had the page before, and off for programs, which never showed it.
/// </summary>
public class ProjectEnableDependenciesPostgresTests
{
    /// <summary>
    /// The migration before the one that adds the switch.
    /// </summary>
    private const string BeforeSwitch = "20261130025807_LinkTypeSetsOrder";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Regular_projects_keep_the_page_and_programs_do_not_get_it()
    {
        Assert.SkipUnless(PostgresTestDatabase.Available, "AGP_TEST_POSTGRES is not set.");
        await using var database = PostgresTestDatabase.Create("agp_depswitch");
        await using var db = database.NewContext();
        var migrator = db.GetInfrastructure().GetRequiredService<IMigrator>();
        await migrator.MigrateAsync(BeforeSwitch, Cancel);

        db.Projects.AddRange(
            new Project { Id = 1, Name = "Checkout", Key = "CHK", Type = ProjectType.Scrum, CreatedByName = "admin" },
            new Project { Id = 2, Name = "Program", Key = "PRG", Type = ProjectType.Program, CreatedByName = "admin" });
        await PostgresTestDatabase.SaveIntoOlderTablesAsync(db, Cancel);

        await migrator.MigrateAsync(cancellationToken: Cancel);

        await using var after = database.NewContext();
        var projects = await after.Projects.IgnoreQueryFilters().OrderBy(p => p.Id).ToListAsync(Cancel);
        Assert.Equal([(1L, true), (2L, false)], projects.Select(p => (p.Id, p.EnableDependencies)));
    }
}
