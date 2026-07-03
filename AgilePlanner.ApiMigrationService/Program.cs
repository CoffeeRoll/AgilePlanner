using AgilePlanner.DataAccess.PlannerContext.Data;

namespace AgilePlanner.ApiMigrationService;

public class Program
{
    public static void Main(string[] args)
    {
        var builder = Host.CreateApplicationBuilder(args);
        builder.Services.AddHostedService<Worker>();

        builder.AddNpgsqlDbContext<ApplicationDbContext>("postgresdb");

        var host = builder.Build();
        host.Run();
    }
}
