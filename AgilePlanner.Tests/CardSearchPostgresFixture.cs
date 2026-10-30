using AgilePlanner.DataAccess.PlannerContext.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace AgilePlanner.Tests;

/// <summary>
/// One migrated, seeded PostgreSQL database for every case in <see cref="CardSearchPostgresTests"/>,
/// created at the start of the class and dropped at the end.
/// </summary>
/// <remarks>
/// Migrating from empty takes most of a run, so it is done once rather than per case. The cases
/// only read, so sharing the database cannot let one case affect another.
/// </remarks>
public sealed class CardSearchPostgresFixture : IAsyncLifetime
{
    /// <summary>
    /// A connection string to a server where the role may create databases.
    /// </summary>
    public static readonly string? Server = Environment.GetEnvironmentVariable("AGP_TEST_POSTGRES");

    /// <summary>
    /// The seeded database, or null when AGP_TEST_POSTGRES is not set.
    /// </summary>
    public ApplicationDbContext? Db { get; private set; }

    public async ValueTask InitializeAsync()
    {
        if (string.IsNullOrWhiteSpace(Server))
        {
            return;
        }
        var connection = new NpgsqlConnectionStringBuilder(Server) { Database = "agp_search_" + Guid.NewGuid().ToString("N") };
        Db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(connection.ConnectionString)
            .Options);
        await Db.Database.MigrateAsync();
        CardSearchWorld.Seed(Db);
    }

    public async ValueTask DisposeAsync()
    {
        if (Db is not null)
        {
            await Db.Database.EnsureDeletedAsync();
            await Db.DisposeAsync();
        }
    }
}
