using AgilePlanner.DataAccess.PlannerContext.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace AgilePlanner.Tests;

/// <summary>
/// A PostgreSQL database of a test's own, on the server AGP_TEST_POSTGRES names, dropped when
/// disposed.
/// </summary>
/// <remarks>
/// For what the in-memory provider cannot show: whether PostgreSQL can run a query, and anything
/// a constraint or a migration does. AGP_TEST_POSTGRES is a connection string to a server where
/// the role may create databases; locally that can be any throwaway container
/// (<c>docker run -e POSTGRES_PASSWORD=pw -p 5433:5432 postgres</c>, then
/// <c>Host=localhost;Port=5433;Username=postgres;Password=pw</c>). A test that needs it skips
/// when it is not set, so a run without a database is visibly not checking this. CI sets it.
/// </remarks>
internal sealed class PostgresTestDatabase : IAsyncDisposable
{
    private static readonly string? Server = Environment.GetEnvironmentVariable("AGP_TEST_POSTGRES");

    private readonly string _connection;

    private PostgresTestDatabase(string connection)
    {
        _connection = connection;
    }

    /// <summary>
    /// Whether a server is configured. A test that needs one skips otherwise.
    /// </summary>
    public static bool Available => !string.IsNullOrWhiteSpace(Server);

    /// <summary>
    /// Names a database nothing else uses. It does not exist until a context migrates it.
    /// </summary>
    public static PostgresTestDatabase Create(string prefix) => new(
        new NpgsqlConnectionStringBuilder(Server) { Database = $"{prefix}_{Guid.NewGuid():N}" }.ConnectionString);

    /// <summary>
    /// A context of its own on the database, with its own connection, as each request has.
    /// </summary>
    public ApplicationDbContext NewContext() => new(
        new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(_connection).Options);

    /// <summary>
    /// A context set up as the deployed API's is: a statement that fails for a passing reason is
    /// tried again. That setting changes how a transaction has to be started, so anything that
    /// starts one is tested through this.
    /// </summary>
    public ApplicationDbContext NewRetryingContext() => new(
        new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(_connection, npgsql => npgsql.EnableRetryOnFailure())
            .Options);

    /// <summary>
    /// Waits until some session on the database is held up by a lock another one holds, or until
    /// <paramref name="request"/> ends, whichever comes first.
    /// </summary>
    /// <remarks>
    /// Whether anything is waiting is asked of PostgreSQL, not judged from how long a request has
    /// taken: opening a connection can itself take seconds.
    /// </remarks>
    /// <returns>Whether a session came to wait. False if the request ended first, or after 30 seconds.</returns>
    public async Task<bool> WaitUntilBlockedAsync(Task request, CancellationToken cancel)
    {
        for (var waited = 0; waited < 300 && !request.IsCompleted; waited++)
        {
            await Task.Delay(100, cancel);
            await using var probe = NewContext();
            var waiting = await probe.Database
                .SqlQueryRaw<int>(
                    "SELECT count(*)::int AS \"Value\" FROM pg_stat_activity "
                    + "WHERE datname = current_database() AND wait_event_type = 'Lock'")
                .SingleAsync(cancel);
            if (waiting > 0)
            {
                return true;
            }
        }
        return false;
    }

    public async ValueTask DisposeAsync()
    {
        await using var db = NewContext();
        await db.Database.EnsureDeletedAsync();
    }
}
