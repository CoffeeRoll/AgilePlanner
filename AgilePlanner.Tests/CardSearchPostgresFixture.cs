using AgilePlanner.DataAccess.PlannerContext.Data;
using Microsoft.EntityFrameworkCore;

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
    private PostgresTestDatabase? _database;

    /// <summary>
    /// The seeded database, or null when AGP_TEST_POSTGRES is not set.
    /// </summary>
    public ApplicationDbContext? Db { get; private set; }

    public async ValueTask InitializeAsync()
    {
        if (!PostgresTestDatabase.Available)
        {
            return;
        }
        _database = PostgresTestDatabase.Create("agp_search");
        Db = _database.NewContext();
        await Db.Database.MigrateAsync();
        CardSearchWorld.Seed(Db);
    }

    public async ValueTask DisposeAsync()
    {
        if (Db is not null)
        {
            await Db.DisposeAsync();
        }
        if (_database is not null)
        {
            await _database.DisposeAsync();
        }
    }
}
