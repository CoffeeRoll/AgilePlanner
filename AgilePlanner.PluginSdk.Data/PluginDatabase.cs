using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System;
using System.Data.Common;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.PluginSdk;

/// <summary>
/// Whether a plugin's schema finished migrating. Its controllers should 503 until <see cref="Ready"/>,
/// and a failed migration is surfaced via <see cref="Error"/> - so a broken plugin disables only
/// itself, never the host. Generic on the context type so several data plugins each get their own.
/// </summary>
public sealed class PluginReadiness<TContext> where TContext : DbContext
{
    private volatile bool _ready;
    /// <summary>
    /// Set once by the migrator, read by request threads, so the backing field is volatile: the
    /// write happens on a hosted-service thread and the reads do not.
    /// </summary>
    public bool Ready { get => _ready; set => _ready = value; }
    public string? Error { get; set; }
}

/// <summary>
/// Gives a plugin its OWN PostgreSQL schema with self-run migrations, in one call - no central
/// migrator, no schema string, no core edits. See Specs/PluginArchitecture.md (section A/section D).
/// </summary>
public static class PluginDatabase
{
    /// <summary>
    /// Registers <typeparamref name="TContext"/> against an <b>auto-derived, per-plugin schema</b>
    /// (see <see cref="PluginSchema"/>) with an isolated migrations-history table, plus a startup
    /// service that migrates it under a Postgres advisory lock (with N API instances exactly one
    /// migrates and the rest no-op), flips <see cref="PluginReadiness{TContext}"/>, and - on failure -
    /// disables just this plugin. The connection is read from configuration by name (Aspire's
    /// <c>postgresdb</c> by default), so the plugin never handles the connection string itself.
    /// </summary>
    public static IServiceCollection AddPluginDbContext<TContext>(
        this IServiceCollection services, string connectionName = "postgresdb")
        where TContext : DbContext
    {
        var schema = PluginSchema.For(typeof(TContext));
        services.AddSingleton<PluginReadiness<TContext>>();
        services.AddDbContext<TContext>((sp, options) =>
        {
            var conn = sp.GetRequiredService<IConfiguration>().GetConnectionString(connectionName);
            options.UseNpgsql(conn, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", schema));
        });
        services.AddHostedService(sp => new PluginSchemaMigrator<TContext>(
            sp,
            schema,
            sp.GetRequiredService<PluginReadiness<TContext>>(),
            sp.GetRequiredService<ILogger<PluginSchemaMigrator<TContext>>>()));
        return services;
    }

    /// <summary>
    /// Stable 63-bit FNV-1a for the advisory-lock key. Deliberately NOT
    /// <see cref="string.GetHashCode()"/> - that is randomized per process, so replicas would derive
    /// different keys and never serialize against each other.
    /// </summary>
    internal static long AdvisoryKey(string s)
    {
        ulong h = 1469598103934665603UL;
        foreach (var b in Encoding.UTF8.GetBytes(s))
        {
            h ^= b;
            h *= 1099511628211UL;
        }
        return (long)(h & 0x7FFFFFFFFFFFFFFFUL);
    }
}

/// <summary>
/// Runs <typeparamref name="TContext"/>'s migrations once at startup, serialized across
/// instances by a Postgres advisory lock, and marks the plugin ready - or, on failure, disabled
/// (host and other plugins keep running). See the "first-run log noise" note in the spec: the very
/// first migration logs a benign history-table probe error that EF catches and recovers from.
/// </summary>
public sealed class PluginSchemaMigrator<TContext>(
    IServiceProvider _sp,
    string _schema,
    PluginReadiness<TContext> _readiness,
    ILogger<PluginSchemaMigrator<TContext>> _logger) : IHostedService
    where TContext : DbContext
{
    /// <summary>
    /// Migrates the plugin schema at startup, recording the outcome on
    /// <see cref="PluginReadiness{TContext}"/> rather than throwing.
    /// </summary>
    /// <remarks>
    /// A failure here must not stop the host: an exception from a hosted service would take the
    /// whole API down over one broken plugin. It is captured as <c>Error</c> instead, leaving that
    /// plugin unready and everything else running.
    /// </remarks>
    public async Task StartAsync(CancellationToken ct)
    {
        try
        {
            using var scope = _sp.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<TContext>();
            var key = PluginDatabase.AdvisoryKey(_schema);

            // Hold the advisory lock on this session across the migration so only one instance
            // applies it; the others block here, then find migrations already applied (no-op).
            var conn = db.Database.GetDbConnection();
            await conn.OpenAsync(ct);
            try
            {
                await ExecAsync(conn, "SELECT pg_advisory_lock(@k)", key, ct);
                await db.Database.MigrateAsync(ct);
            }
            finally
            {
                await ExecAsync(conn, "SELECT pg_advisory_unlock(@k)", key, ct);
            }

            _readiness.Ready = true;
            _logger.LogInformation("Plugin schema '{Schema}' migrated; plugin ready.", _schema);
        }
        catch (Exception ex)
        {
            // Fail-safe: disable THIS plugin, keep the host and every other plugin running.
            _readiness.Error = ex.Message;
            _logger.LogError(ex, "Plugin schema '{Schema}' migration failed; plugin disabled (host unaffected).", _schema);
        }
    }

    /// <summary>
    /// Nothing to unwind: migration is a one-shot at startup and holds nothing open.
    /// </summary>
    public Task StopAsync(CancellationToken ct) => Task.CompletedTask;

    private static async Task ExecAsync(DbConnection conn, string sql, long key, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        var p = cmd.CreateParameter();
        p.ParameterName = "k";
        p.Value = key;
        cmd.Parameters.Add(p);
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
