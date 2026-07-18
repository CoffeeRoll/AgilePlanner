using AgilePlanner.DataAccess.PlannerContext.Data;
using Microsoft.EntityFrameworkCore;

namespace AgilePlanner.ApiMigrationService;

public sealed class Worker(IServiceProvider _serviceProvider, ILogger<Worker> _logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            _logger.LogInformation("Starting database migration");

            using var scope = _serviceProvider.CreateScope();

            var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            await WaitForDatabaseAsync(dbContext, _logger, stoppingToken);

            await dbContext.Database.MigrateAsync(stoppingToken);

            await HealOrphanedProjectsAsync(dbContext, stoppingToken);

            _logger.LogInformation("Database migration completed");

            Environment.Exit(0);
        }
        catch (Exception e)
        {
            // A faulted BackgroundService stops the host with EXIT CODE 0, which would let
            // WaitForCompletion dependents (the API) start against a stale schema and 500 on
            // every query. Fail loudly so the dependency chain actually blocks.
            _logger.LogCritical(e, "Database migration failed");
            Environment.Exit(1);
        }
    }

    /// <summary>
    /// Idempotent self-heal: any project that has no members gets its creator (matched by
    /// username) attached as an admin. Covers projects created before memberships existed, or
    /// during the window where the creator couldn't be resolved.
    /// </summary>
    private async Task HealOrphanedProjectsAsync(ApplicationDbContext dbContext, CancellationToken ct)
    {
        var healed = await dbContext.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO "ProjectMember" ("ProjectId", "UserId", "Role")
            SELECT p."Id", u."Id", 1
            FROM "Projects" p
            JOIN "Users" u ON u."Username" = p."CreatedByName"
            WHERE p."IsDeleted" = false
              AND NOT EXISTS (SELECT 1 FROM "ProjectMember" m WHERE m."ProjectId" = p."Id");
            """,
            ct);

        if (healed > 0)
        {
            _logger.LogInformation("Attached creators as admins for {Count} project(s) without members.", healed);
        }
    }

    private static async Task WaitForDatabaseAsync(
        ApplicationDbContext dbContext,
        ILogger<Worker> logger,
        CancellationToken cancellationToken)
    {
        const int maxRetries = 10;

        for (var retry = 0; retry < maxRetries; retry++)
        {
            try
            {
                if (await dbContext.Database.CanConnectAsync(cancellationToken))
                {
                    return;
                }
            }
            catch (Exception e)
            {
                logger.LogError(e, "Error connecting to database. Retrying...");
            }

            await Task.Delay(TimeSpan.FromSeconds(5), cancellationToken);
        }

        throw new Exception("Unable to connect to database.");
    }
}
